using ProbablyOverhaul.Items;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Players;

/// <summary>Per-player base values and derived effects. Reads use prebound keys and cached effective values.</summary>
public sealed class PlayerProperties : IHostStateComponent
{
    string IHostStateComponent.StateKey => "properties";
    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = Save();
        return data.HasValues ? data : null;
    }
    void IHostStateComponent.RestoreState(JObject state, IItemFactory factory) => Restore(state);

    private readonly Player owner;
    private readonly PlayerPropertyRegistry registry;
    private readonly PropertyValue[] values;
    private JObject unknown;

    internal PlayerProperties(Player owner, PlayerPropertyRegistry registry)
    {
        this.owner = owner;
        this.registry = registry;
        values = new PropertyValue[registry.Count];
    }
    public bool TryGet<T>(PlayerPropertyKey<T> key, out T value)
    {
        if (registry.Find(key, out int slot))
        {
            value = values[slot] is PropertyValue<T> cell ? cell.Effective : ((PropertyDefinition<T>)registry[slot]).Default;
            return true;
        }
        value = default;
        return false;
    }
    /// <summary>Read an optional content provider's property, using the type default if it is unregistered.</summary>
    public T GetOrDefault<T>(PlayerPropertyKey<T> key) => TryGet(key, out T value) ? value : default;
    public T Get<T>(PlayerPropertyKey<T> key) => TryGet(key, out T value) ? value : throw new KeyNotFoundException(key.Id.FullId);
    public void Set<T>(PlayerPropertyKey<T> key, T baseValue) => Cell(key).Set(baseValue);
    /// <summary>One contribution per source instance and property on this player. Updating it retains its position.</summary>
    public void SetModifier<T>(PlayerPropertyKey<T> key, object source, T value) => Cell(key).Modify(source, value, false);
    public void RemoveModifier<T>(PlayerPropertyKey<T> key, object source)
    {
        owner.RequireAccess();
        if (!registry.Find(key, out int slot)) throw new KeyNotFoundException(key.Id.FullId);
        ((PropertyValue<T>)values[slot])?.Modify(source, default, true);
    }
    internal void VisitContributions<T>(PlayerPropertyKey<T> key, Action<object,T> read)
    {
        if (!registry.Find(key, out int slot)) return;
        if (values[slot] is PropertyValue<T> value) value.VisitContributions(read);
        else read(null, ((PropertyDefinition<T>)registry[slot]).Default);
    }
    private PropertyValue<T> Cell<T>(PlayerPropertyKey<T> key)
    {
        owner.RequireAccess();
        if (!registry.Find(key, out int slot)) throw new KeyNotFoundException(key.Id.FullId);
        var definition = (PropertyDefinition<T>)registry[slot];
        return (PropertyValue<T>)(values[slot] ??= new PropertyValue<T>(definition, definition.Default));
    }
    internal JObject Save()
    {
        var result = unknown == null ? new JObject() : (JObject)unknown.DeepClone();
        for (int i = 0; i < values.Length; i++)
            if (values[i]?.SaveBase() is JToken stored) result[registry[i].Id.FullId] = stored;
        return result;
    }
    internal void Restore(JToken data)
    {
        if (data == null) return;
        if (data is not JObject entries) throw new FormatException("Expected player properties to be an object.");
        foreach (var property in entries.Properties())
        {
            if (registry.Find(ResourceId.Parse(property.Name), out int slot))
                values[slot] = registry[slot].Read(property.Value);
            else (unknown ??= new JObject())[property.Name] = property.Value.DeepClone();
        }
    }
}

internal abstract class PropertyValue
{
    public abstract JToken SaveBase();
}

internal sealed class PropertyValue<T> : PropertyValue
{
    private readonly PropertyDefinition<T> definition;
    private T baseValue;
    private List<(object Source, T Value)> modifiers;
    internal T Effective { get; private set; }
    internal PropertyValue(PropertyDefinition<T> definition, T initial)
    { this.definition = definition; baseValue = Effective = initial; }

    internal void VisitContributions(Action<object,T> read)
    {
        read(null, baseValue);
        if (modifiers != null) foreach (var modifier in modifiers) read(modifier.Source, modifier.Value);
    }
    internal void Set(T value)
    {
        definition.Validate(value);
        var effective = Fold(value, modifiers);
        baseValue = value;
        Effective = effective;
    }
    internal void Modify(object source, T value, bool remove)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        int index = modifiers?.FindIndex(m => ReferenceEquals(m.Source, source)) ?? -1;
        if (remove && index < 0) return;
        if (!remove) definition.Validate(value);
        if (definition.Combine == null) throw new InvalidOperationException("Property has no modifier rule: " + definition.Id);
        // Stage this rare write. A failing external reducer must leave the previous effective value and sources intact.
        var next = modifiers == null ? new List<(object Source,T Value)>() : new List<(object Source,T Value)>(modifiers);
        if (remove) next.RemoveAt(index);
        else if (index >= 0) next[index] = (source,value);
        else next.Add((source,value));
        var effective = Fold(baseValue, next);
        modifiers = next;
        Effective = effective;
    }
    private T Fold(T initial, List<(object Source,T Value)> contributions)
    {
        var value = initial;
        if (contributions != null)
            foreach (var entry in contributions) value = definition.Combine(value, entry.Value);
        definition.Validate(value);
        return value;
    }
    public override JToken SaveBase() => EqualityComparer<T>.Default.Equals(baseValue, definition.Default)
        ? null : definition.Codec.Write(baseValue);
}
