using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Relative weights and item construction are bound when content registers.</summary>
public sealed class WeightedItemLootTable : IContextualItemLootTable
{
    public delegate IGameItem Spawn(IItemFactory factory, Random random);
    public ResourceId Id { get; }
    public delegate IGameItem ContextSpawn(ItemLootContext context);
    private readonly ContextSpawn roll;

    public WeightedItemLootTable(ResourceId id, params (double Weight, Spawn Create)[] entries)
        : this(id, Adapt(entries)) { }

    public WeightedItemLootTable(ResourceId id, (double Weight, ContextSpawn Create)[] entries)
    {
        if (id.Kind != "loot_table") throw new ArgumentException("Expected a loot table ID.", nameof(id));
        Id = id;
        roll = ContextPool(entries);
    }

    public IGameItem Roll(IItemFactory factory, Random random) => roll(new ItemLootContext(factory, random));
    public IGameItem Roll(ItemLootContext context) => roll(context);

    public static Spawn Pool(params (double Weight, Spawn Create)[] entries)
    {
        var selected = ContextPool(Adapt(entries));
        return (factory,random) => selected(new ItemLootContext(factory,random));
    }

    private static (double Weight, ContextSpawn Create)[] Adapt((double Weight, Spawn Create)[] entries) =>
        Array.ConvertAll(entries ?? throw new ArgumentNullException(nameof(entries)), entry =>
        {
            if (entry.Create == null) throw new ArgumentException("Missing loot entry callback.");
            return (entry.Weight, (ContextSpawn)(context => entry.Create(context.Factory,context.Random)));
        });

    public static ContextSpawn ContextPool(params (double Weight, ContextSpawn Create)[] entries)
    {
        if (entries == null || entries.Length == 0) throw new ArgumentException("A loot pool needs at least one entry.");
        var choices = ((double Weight, ContextSpawn Create)[])entries.Clone();
        double total = 0;
        foreach (var choice in choices)
        {
            if (!(choice.Weight > 0) || choice.Create == null) throw new ArgumentException("Invalid loot entry.");
            total += choice.Weight;
        }
        if (double.IsInfinity(total)) throw new ArgumentOutOfRangeException(nameof(entries));
        return context =>
        {
            double ticket = context.Random.NextDouble() * total;
            for (int i = 0; i < choices.Length - 1; i++)
                if ((ticket -= choices[i].Weight) < 0) return choices[i].Create(context);
            return choices[choices.Length - 1].Create(context);
        };
    }

    public static Spawn Item(ItemDefinition definition, Action<IGameItem, IItemFactory, Random> initialize = null)
    {
        var create = ContextItem(definition, initialize == null ? null :
            (item,context) => initialize(item,context.Factory,context.Random));
        return (factory,random) => create(new ItemLootContext(factory,random));
    }

    public static ContextSpawn ContextItem(ItemDefinition definition, Action<IGameItem, ItemLootContext> initialize = null)
    {
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        return context =>
        {
            var item = context.Factory.Create(definition);
            try { initialize?.Invoke(item,context); return item; }
            catch { item.Destroy(); throw; }
        };
    }
}
