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

internal interface IFreezableLootTable
{
    void Freeze();
}

public static class ShopLoot
{
    public static readonly ContentFlow<DefinitionWriter<IItemLootTable>, IReadOnlyDictionary<ResourceId, IItemLootTable>> Tables =
        new(ResourceId.Parse("ps::flow/item_loot_tables"));

    public static readonly ResourceId DumpingGround = ResourceId.Parse("ps::loot_table/dumping_ground");
    public static readonly ResourceId DumpingGroundNonJunk = ResourceId.Parse("ps::loot_table/dumping_ground_non_junk");
    public static readonly ResourceId Junk = ResourceId.Parse("ps::loot_table/junk");
    public static readonly ResourceId Material = ResourceId.Parse("ps::loot_table/material");
    public static readonly ResourceId T1Module = ResourceId.Parse("ps::loot_table/t1_module");
    public static readonly ResourceId T2Module = ResourceId.Parse("ps::loot_table/t2_module");
    public static readonly ResourceId Tool = ResourceId.Parse("ps::loot_table/tool");
    public static readonly ResourceId Household = ResourceId.Parse("ps::loot_table/household");
    public static readonly ResourceId MakeshiftWeapon = ResourceId.Parse("ps::loot_table/makeshift_weapon");
    public static readonly ResourceId PackedFood = ResourceId.Parse("ps::loot_table/packed_food");
    public static readonly ResourceId MedicalSupplies = ResourceId.Parse("ps::loot_table/medical_supplies");
    public static readonly ResourceId CrateEvidence = ResourceId.Parse("ps::loot_table/loot_crate_evidence");
    public static readonly ResourceId CrateMedical = ResourceId.Parse("ps::loot_table/loot_crate_medical");
    public static readonly ResourceId CrateSecurity = ResourceId.Parse("ps::loot_table/loot_crate_security");
    public static readonly ResourceId CrateService = ResourceId.Parse("ps::loot_table/loot_crate_service");
    public static readonly ResourceId CrateEngineering = ResourceId.Parse("ps::loot_table/loot_crate_engineering");

    public static void Edit<T>(this DefinitionWriter<IItemLootTable> writer, ResourceId id, Action<T> edit)
        where T : class, IItemLootTable
    {
        if (writer == null) throw new ArgumentNullException(nameof(writer));
        writer.RequireActive();
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        var table = writer.Get(id);
        if (table is not T typed)
            throw new InvalidOperationException($"Loot table {id} is {table.GetType().Name}, expected {typeof(T).Name}.");
        edit(typed);
    }

    internal static void Define(RegistrationPlan plan)
    {
        plan.Define(Tables, static () => new Handler()).After(BuiltInFlows.Items).Before(BuiltInFlows.OutsideDestinations);
    }

    private sealed class Handler : IContentFlowHandler<DefinitionWriter<IItemLootTable>, IReadOnlyDictionary<ResourceId, IItemLootTable>>
    {
        private readonly Dictionary<ResourceId, IItemLootTable> tables = new();
        public DefinitionWriter<IItemLootTable> OpenWriter(ContentContext context)
        {
            return new(context, table =>
            {
                if (table.Id.Kind != "loot_table") throw new ArgumentException("Expected a loot table ID.");
                tables[table.Id] = table;
            }, null);
        }
        public IReadOnlyDictionary<ResourceId, IItemLootTable> Complete()
        {
            foreach (var table in tables.Values)
                if (table is IFreezableLootTable freezable) freezable.Freeze();
            return new ReadOnlyDictionary<ResourceId, IItemLootTable>(tables);
        }
    }

}
