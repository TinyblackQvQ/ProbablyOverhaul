using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public readonly struct WeightedLootEntry
{
    public double Weight { get; }
    public WeightedItemLootTable.ContextSpawn Create { get; }

    public WeightedLootEntry(double weight, WeightedItemLootTable.ContextSpawn create)
    {
        if (!double.IsFinite(weight) || !(weight > 0)) throw new ArgumentException("Invalid loot entry weight.", nameof(weight));
        Weight = weight;
        Create = create ?? throw new ArgumentNullException(nameof(create));
    }

    public WeightedLootEntry(double weight, WeightedItemLootTable.Spawn create)
        : this(weight, WeightedItemLootTable.Adapt(create)) { }
}

/// <summary>Weighted loot table editable during ShopLoot.Tables registration before publication.</summary>
public sealed class WeightedItemLootTable : IContextualItemLootTable, IFreezableLootTable
{
    public delegate IGameItem Spawn(IItemFactory factory, Random random);
    public ResourceId Id { get; }
    public delegate IGameItem ContextSpawn(ItemLootContext context);

    private readonly List<WeightedLootEntry> entries = new();
    private double total;
    private volatile bool frozen;

    public IReadOnlyList<WeightedLootEntry> Entries { get; }
    public double TotalWeight => total;

    public WeightedItemLootTable(ResourceId id, params (double Weight, Spawn Create)[] entries)
        : this(id, Adapt(entries)) { }

    public WeightedItemLootTable(ResourceId id, (double Weight, ContextSpawn Create)[] entries)
    {
        if (id.Kind != "loot_table") throw new ArgumentException("Expected a loot table ID.", nameof(id));
        if (entries == null || entries.Length == 0) throw new ArgumentException("A loot pool needs at least one entry.", nameof(entries));
        Id = id;
        Entries = this.entries.AsReadOnly();
        foreach (var entry in entries)
            this.entries.Add(new WeightedLootEntry(entry.Weight, entry.Create));
        total = SumWeights(this.entries);
    }

    private void RequireEditable()
    {
        if (frozen) throw new InvalidOperationException("Loot table has been published: " + Id);
    }

    void IFreezableLootTable.Freeze()
    {
        if (entries.Count == 0) throw new InvalidOperationException("A loot pool needs at least one entry: " + Id);
        frozen = true;
    }

    public void Add(double weight, ContextSpawn create)
    {
        RequireEditable();
        var next = new WeightedLootEntry(weight, create);
        entries.Add(next);
        try { total = SumWeights(entries); }
        catch { entries.RemoveAt(entries.Count - 1); throw; }
    }

    public void Add(double weight, Spawn create) => Add(weight, Adapt(create));

    /// <summary>Append an entry weighted as a ratio of the table's current total weight.</summary>
    public void AddRelative(double shareOfCurrentTotal, ContextSpawn create)
    {
        RequireEditable();
        if (entries.Count == 0) throw new InvalidOperationException("Cannot scale weight against an empty loot table: " + Id);
        if (!double.IsFinite(shareOfCurrentTotal) || !(shareOfCurrentTotal > 0))
            throw new ArgumentOutOfRangeException(nameof(shareOfCurrentTotal));
        Add(total * shareOfCurrentTotal, create);
    }

    public void AddRelative(double shareOfCurrentTotal, Spawn create) => AddRelative(shareOfCurrentTotal, Adapt(create));

    public void Replace(int index, double weight, ContextSpawn create)
    {
        RequireEditable();
        var previous = entries[index];
        entries[index] = new WeightedLootEntry(weight, create);
        try { total = SumWeights(entries); }
        catch { entries[index] = previous; throw; }
    }

    public void Replace(int index, double weight, Spawn create) => Replace(index, weight, Adapt(create));

    public void SetWeight(int index, double weight)
    {
        RequireEditable();
        Replace(index, weight, entries[index].Create);
    }

    public void RemoveAt(int index)
    {
        RequireEditable();
        entries.RemoveAt(index);
        total = entries.Count == 0 ? 0 : SumWeights(entries);
    }

    public IGameItem Roll(IItemFactory factory, Random random) => Roll(new ItemLootContext(factory, random));

    public IGameItem Roll(ItemLootContext context)
    {
        if (entries.Count == 0) throw new InvalidOperationException("A loot pool needs at least one entry: " + Id);
        return RollFrom(entries, total, context);
    }

    public static Spawn Pool(params (double Weight, Spawn Create)[] entries)
    {
        var selected = ContextPool(Adapt(entries));
        return (factory, random) => selected(new ItemLootContext(factory, random));
    }

    internal static ContextSpawn Adapt(Spawn create)
    {
        if (create == null) throw new ArgumentNullException(nameof(create));
        return context => create(context.Factory, context.Random);
    }

    private static (double Weight, ContextSpawn Create)[] Adapt((double Weight, Spawn Create)[] entries) =>
        Array.ConvertAll(entries ?? throw new ArgumentNullException(nameof(entries)), entry =>
            (entry.Weight, Adapt(entry.Create)));

    private static double SumWeights(IReadOnlyList<WeightedLootEntry> choices)
    {
        double sum = 0;
        for (int i = 0; i < choices.Count; i++) sum += choices[i].Weight;
        if (!double.IsFinite(sum)) throw new ArgumentOutOfRangeException(nameof(choices));
        return sum;
    }

    private static IGameItem RollFrom(IReadOnlyList<WeightedLootEntry> choices, double total, ItemLootContext context)
    {
        double ticket = context.Random.NextDouble() * total;
        for (int i = 0; i < choices.Count - 1; i++)
            if ((ticket -= choices[i].Weight) < 0) return choices[i].Create(context);
        return choices[choices.Count - 1].Create(context);
    }

    public static ContextSpawn ContextPool(params (double Weight, ContextSpawn Create)[] entries)
    {
        if (entries == null || entries.Length == 0) throw new ArgumentException("A loot pool needs at least one entry.");
        var choices = new WeightedLootEntry[entries.Length];
        for (int i = 0; i < entries.Length; i++) choices[i] = new WeightedLootEntry(entries[i].Weight, entries[i].Create);
        double total = SumWeights(choices);
        return context => RollFrom(choices, total, context);
    }

    public static Spawn Item(ItemDefinition definition, Action<IGameItem, IItemFactory, Random> initialize = null)
    {
        var create = ContextItem(definition, initialize == null ? null :
            (item, context) => initialize(item, context.Factory, context.Random));
        return (factory, random) => create(new ItemLootContext(factory, random));
    }

    public static ContextSpawn ContextItem(ItemDefinition definition, Action<IGameItem, ItemLootContext> initialize = null)
    {
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        return context =>
        {
            var item = context.Factory.Create(definition);
            try { initialize?.Invoke(item, context); return item; }
            catch { item.Destroy(); throw; }
        };
    }
}
