using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Components;

/// <summary>State of a permanent binding, stored by key in the host components object.</summary>
public interface IHostStateComponent : IComponent
{
    string StateKey { get; }
    JObject SaveState(IItemFactory factory);
    void RestoreState(JObject state, IItemFactory factory);
}

/// <summary>Called once after this instance loses its last binding to this host, including on host disposal.</summary>
public interface IHostComponentLifetime : IComponent
{
    void OnRemoved();
}

/// <summary>Permanent components are persisted. Temporary layers belong to their installing effects.</summary>
public class StatefulComponentHost : ComponentHost, IDisposable
{
    private sealed class Layer : IDisposable
    {
        internal StatefulComponentHost Host;
        internal Type Contract;
        internal IComponent Component;
        internal Layer Previous;
        public void Dispose() => Host?.Release(this);
        internal void Clear() { Host = null; Previous = null; Component = null; }
    }
    private Dictionary<Type, Layer> layers;
    private JObject unknownState;
    private bool released;

    protected virtual void RequireComponentChange()
    {
        if (released) throw new ObjectDisposedException(GetType().Name);
    }

    public override void Set<T>(T component)
    {
        RequireComponentChange();
        base.TryGet<T>(out var previous);
        base.Set(component);
        if (!ReferenceEquals(previous, component)) NotifyIfRemoved(previous);
    }

    /// <summary>Withdraw the named permanent binding only if it still holds this instance.</summary>
    public bool Remove<T>(T expected) where T : class, IComponent
    {
        RequireComponentChange();
        if (!RemoveBinding(expected)) return false;
        NotifyIfRemoved(expected);
        return true;
    }

    /// <summary>Layer an effect over a contract. Handles may be released in any order.</summary>
    public IDisposable Override<T>(T component) where T : class, IComponent
    {
        RequireComponentChange();
        if (component == null) throw new ArgumentNullException(nameof(component));
        layers ??= new();
        layers.TryGetValue(typeof(T), out var previous);
        var layer = new Layer { Host = this, Contract = typeof(T), Component = component, Previous = previous };
        layers[typeof(T)] = layer;
        return layer;
    }

    public override bool TryGet<T>(out T component)
    {
        if (layers != null && layers.TryGetValue(typeof(T), out var layer))
        {
            component = (T)layer.Component;
            return true;
        }
        return base.TryGet(out component);
    }

    internal override IEnumerable<KeyValuePair<Type, IComponent>> Contracts
    {
        get
        {
            foreach (var pair in base.Contracts)
                if (layers == null || !layers.ContainsKey(pair.Key)) yield return pair;
            if (layers != null)
                foreach (var pair in layers) yield return new(pair.Key, pair.Value.Component);
        }
    }

    private void Release(Layer layer)
    {
        RequireComponentChange();
        var top = layers[layer.Contract];
        if (ReferenceEquals(top, layer))
        {
            if (layer.Previous == null)
            {
                layers.Remove(layer.Contract);
                if (layers.Count == 0) layers = null;
            }
            else layers[layer.Contract] = layer.Previous;
        }
        else
        {
            while (!ReferenceEquals(top.Previous, layer)) top = top.Previous;
            top.Previous = layer.Previous;
        }
        var component = layer.Component;
        layer.Clear();
        NotifyIfRemoved(component);
    }

    private void NotifyIfRemoved(IComponent component)
    {
        if (component is not IHostComponentLifetime lifetime) return;
        foreach (var pair in base.Contracts)
            if (ReferenceEquals(pair.Value, component)) return;
        if (layers != null)
            foreach (var top in layers.Values)
                for (var layer = top; layer != null; layer = layer.Previous)
                    if (ReferenceEquals(layer.Component, component)) return;
        lifetime.OnRemoved();
    }

    private Dictionary<string, IHostStateComponent> StateComponents()
    {
        Dictionary<string, IHostStateComponent> states = null;
        foreach (var pair in base.Contracts)
        {
            if (pair.Value is not IHostStateComponent state) continue;
            string key = state.StateKey;
            if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Missing component state key.");
            states ??= new(StringComparer.Ordinal);
            if (!states.TryAdd(key, state) && !ReferenceEquals(states[key], state))
                throw new InvalidOperationException("Duplicate component state key: " + key);
        }
        return states;
    }

    protected void WriteComponentState(JObject snapshot, IItemFactory factory)
    {
        var states = StateComponents();
        JObject extensions = null;
        if (unknownState != null)
            foreach (var section in unknownState.Properties())
                if (states?.ContainsKey(section.Name) != true)
                    (extensions ??= new JObject()).Add(section.Name, section.Value.DeepClone());
        if (states != null)
        {
            foreach (var pair in states)
            {
                var data = pair.Value.SaveState(factory);
                if (data == null) continue; // Optional sections may omit their default state.
                (extensions ??= new JObject()).Add(pair.Key, data);
            }
        }
        if (extensions != null) snapshot.Add("components", extensions);
    }

    protected void ReadComponentState(JToken sections, IItemFactory factory,
        Dictionary<string, IHostStateComponent> alreadyRead = null)
    {
        if (sections != null && sections is not JObject) throw new ArgumentException("Expected a host components object.");
        unknownState = null;
        if (sections == null) return;
        var states = StateComponents();
        foreach (var section in ((JObject)sections).Properties())
            if (states?.ContainsKey(section.Name) != true)
                (unknownState ??= new JObject()).Add(section.Name, section.Value.DeepClone());
        if (states == null) return;
        foreach (var pair in states)
        {
            if (sections[pair.Key] is not JToken token) continue;
            if (alreadyRead != null && alreadyRead.TryGetValue(pair.Key, out var previous) && ReferenceEquals(pair.Value, previous)) continue;
            if (token is not JObject data) throw new ArgumentException("Invalid host component state: " + pair.Key);
            pair.Value.RestoreState(data, factory);
            if (alreadyRead != null) alreadyRead[pair.Key] = pair.Value;
        }
    }

    public virtual void Dispose()
    {
        if (released) return;
        released = true;
        unknownState = null;
        List<IHostComponentLifetime> cleanup = null;
        void Collect(IComponent component)
        {
            if (component is not IHostComponentLifetime lifetime) return;
            cleanup ??= new();
            foreach (var found in cleanup) if (ReferenceEquals(found, component)) return;
            cleanup.Add(lifetime);
        }
        foreach (var pair in base.Contracts) Collect(pair.Value);
        ClearBindings();
        if (layers != null)
        {
            foreach (var top in layers.Values)
                for (var layer = top; layer != null;)
                {
                    var previous = layer.Previous;
                    Collect(layer.Component);
                    layer.Clear();
                    layer = previous;
                }
            layers = null;
        }
        if (cleanup == null) return;
        List<Exception> errors = null;
        foreach (var lifetime in cleanup)
            try { lifetime.OnRemoved(); } catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors != null) throw new AggregateException("Host component cleanup failed.", errors);
    }
}
