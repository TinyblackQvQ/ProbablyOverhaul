using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Components;

/// <summary>Called once after this instance loses its last binding to this host, including on host disposal.</summary>
public interface IHostComponentLifetime : IComponent
{
    void OnRemoved();
}

/// <summary>Owns permanent component bindings and temporary overrides for one host lifetime.</summary>
public class LayeredComponentHost : ComponentHost, IDisposable
{
    private sealed class Layer : IDisposable
    {
        internal LayeredComponentHost Host;
        internal Type Contract;
        internal IComponent Component;
        internal Layer Previous;
        public void Dispose() => Host?.Release(this);
        internal void Clear() { Host = null; Previous = null; Component = null; }
    }
    private Dictionary<Type, Layer> layers;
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

    public virtual void Dispose()
    {
        if (released) return;
        released = true;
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
