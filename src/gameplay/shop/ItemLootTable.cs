using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public interface IItemLootTable : IContentDefinition
{
    /// <summary>Build the selected drop. The caller owns the detached instance and must place or destroy it.
    /// A table may return null for an empty drop.</summary>
    IGameItem Roll(IItemFactory factory, Random random);
}

/// <summary>Inputs captured at the drop site. Nested pools use the same random stream.</summary>
public readonly struct ItemLootContext
{
    public IItemFactory Factory { get; }
    public Random Random { get; }
    public int Day { get; }
    public bool SkipIntro { get; }
    public int Luck { get; }
    public ShopSession Shop { get; }

    public ItemLootContext(IItemFactory factory, Random random, int day = 1, bool skipIntro = false, int luck = 0, ShopSession shop = null)
    {
        Factory = factory ?? throw new ArgumentNullException(nameof(factory));
        Random = random ?? throw new ArgumentNullException(nameof(random));
        Day = day;
        SkipIntro = skipIntro; Luck = luck; Shop = shop;
    }
}

public interface IContextualItemLootTable : IItemLootTable
{
    IGameItem Roll(ItemLootContext context);
}

public static class ItemLoot
{
    public static IGameItem Roll(this IItemLootTable table, ItemLootContext context) =>
        table is IContextualItemLootTable contextual ? contextual.Roll(context) : table.Roll(context.Factory, context.Random);
}

/// <summary>Emitted once when a loot table cannot bind one or more referenced item definitions.</summary>
public sealed class MissingLootContent
{
    public ResourceId Table { get; }
    public IReadOnlyList<string> Items { get; }
    public MissingLootContent(ResourceId table, IEnumerable<string> items)
    {
        Table = table;
        Items = new List<string>(items).AsReadOnly();
    }
}

public static class ShopLoot
{
    public static readonly ContentFlow<DefinitionWriter<IItemLootTable>, IReadOnlyDictionary<ResourceId, IItemLootTable>> Tables =
        new(ResourceId.Parse("ps::flow/item_loot_tables"));
    internal static readonly ResourceId PackedFood = ResourceId.Parse("ps::loot_table/packed_food");

    internal static void Define(RegistrationPlan plan, ShopCatalog catalog)
    {
        plan.Define(Tables, () => new Handler(catalog)).After(BuiltInFlows.Items).Before(BuiltInFlows.OutsideDestinations);
    }

    private sealed class Handler : IContentFlowHandler<DefinitionWriter<IItemLootTable>, IReadOnlyDictionary<ResourceId, IItemLootTable>>
    {
        private readonly Dictionary<ResourceId, IItemLootTable> tables = new();
        private readonly ShopCatalog catalog;
        internal Handler(ShopCatalog catalog) => this.catalog = catalog;
        public DefinitionWriter<IItemLootTable> OpenWriter(ContentContext context)
        {
            return new(context, table =>
            {
                if (table.Id.Kind != "loot_table") throw new ArgumentException("Expected a loot table ID.");
                tables[table.Id] = table;
            }, null);
        }
        public IReadOnlyDictionary<ResourceId, IItemLootTable> Complete() =>
            catalog.LootTables = new ReadOnlyDictionary<ResourceId, IItemLootTable>(tables);
    }

}
