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
    private static readonly ResourceId SnapshotId = new("ps", "component", "properties");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = Save();
        return data.HasValues ? data : null;
    }
    void IHostStateComponent.RestoreState(JObject state, IItemFactory factory) => Restore(state);

    private readonly Player owner;
    private readonly PlayerPropertyRegistry registry;
    private readonly IPlayerPropertyValue[] values;
    private JObject unknown;

    internal PlayerProperties(Player owner, PlayerPropertyRegistry registry)
    {
        this.owner = owner;
        this.registry = registry;
        values = new IPlayerPropertyValue[registry.Count];
    }
    public bool TryGet<T>(PlayerPropertyKey<T> key, out T value)
    {
        if (registry.Find(key, out int slot))
        {
            value = values[slot] is PropertyValue<T> cell ? cell.Value : ((PropertyDefinition<T>)registry[slot]).Default;
            return true;
        }
        value = default;
        return false;
    }
    /// <summary>Read an optional content provider's property, using the type default if it is unregistered.</summary>
    public T GetOrDefault<T>(PlayerPropertyKey<T> key) => TryGet(key, out T value) ? value : default;
    public T Get<T>(PlayerPropertyKey<T> key) => TryGet(key, out T value) ? value : throw new KeyNotFoundException(key.Id.FullId);
    /// <summary>A stable, per-player property handle. Repeated reads of its Value use the cached result.</summary>
    public IWritableBaseProperty<T> GetProperty<T>(PlayerPropertyKey<T> key) => Cell(key);
    public bool TryGetProperty<T>(PlayerPropertyKey<T> key, out IWritableBaseProperty<T> property)
    {
        owner.RequireAccess();
        if (!registry.Find(key, out int slot)) { property = null; return false; }
        property = Cell<T>(slot);
        return true;
    }
    public void Set<T>(PlayerPropertyKey<T> key, T baseValue) => Cell(key).SetBase(baseValue);
    /// <summary>One contribution per source instance and property on this player. Updating it retains its position.</summary>
    public void SetModifier<T>(PlayerPropertyKey<T> key, object source, T value) => Cell(key).SetModifier(source, value);
    public void RemoveModifier<T>(PlayerPropertyKey<T> key, object source)
    {
        owner.RequireAccess();
        if (!registry.Find(key, out int slot)) throw new KeyNotFoundException(key.Id.FullId);
        ((PropertyValue<T>)values[slot])?.RemoveModifier(source);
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
        return Cell<T>(slot);
    }
    private PropertyValue<T> Cell<T>(int slot)
    {
        var definition = (PropertyDefinition<T>)registry[slot];
        return (PropertyValue<T>)(values[slot] ??= new PropertyValue<T>(owner, definition, definition.Default));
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
                values[slot] = registry[slot].Read(owner, values[slot], property.Value);
            else (unknown ??= new JObject())[property.Name] = property.Value.DeepClone();
        }
    }
}

internal interface IPlayerPropertyValue
{
    JToken SaveBase();
}

internal sealed class PropertyValue<T> : ModifiableProperty<T>, IPlayerPropertyValue
{
    private readonly Player owner;
    private readonly PropertyDefinition<T> definition;
    internal PropertyValue(Player owner, PropertyDefinition<T> definition, T initial)
        : base(initial, definition.Combine, definition.Validate, definition.Validate)
    { this.owner = owner; this.definition = definition; }
    protected override void RequireWrite() => owner.RequireAccess();
    public JToken SaveBase() => EqualityComparer<T>.Default.Equals(BaseValue, definition.Default)
        ? null : definition.Codec.Write(BaseValue);
}
