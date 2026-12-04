using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Components;

/// <summary>State of a permanent binding, stored by key in the host components object.</summary>
public interface IHostStateComponent : IComponent
{
    ResourceId StateId { get; }
    JObject SaveState(IItemFactory factory);
    void RestoreState(JObject state, IItemFactory factory);
}

/// <summary>Persists permanent game components in the caller's item snapshot.</summary>
public class StatefulComponentHost : LayeredComponentHost
{
    private JObject unknownState;

    private Dictionary<string, IHostStateComponent> StateComponents()
    {
        Dictionary<string, IHostStateComponent> states = null;
        foreach (var component in PermanentComponents)
        {
            if (component is not IHostStateComponent state) continue;
            var id = state.StateId;
            if (id.Kind != "component") throw new InvalidOperationException("Expected a component resource ID for host state.");
            string key = id.FullId;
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

    public override void Dispose()
    {
        unknownState = null;
        base.Dispose();
    }
}
