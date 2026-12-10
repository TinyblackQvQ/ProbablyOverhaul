using ProbablyOverhaul.Agriculture;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using static ProbablyOverhaul.Shop.WeightedItemLootTable;

namespace ProbablyOverhaul.Shop;

public interface ICrateManifest : IItemComponent
{
    void Stamp(ResourceId table, int luck);
    /// <summary>Freeze the sealed contents and report their types in inventory order, without granting access to the instances.</summary>
    IReadOnlyList<ItemDefinition> Scan();
    void MarkScanned();
}

internal sealed class CrateManifest : ItemComponent, ICrateManifest, IItemStateComponent
{
    private ResourceId? table;
    private int luck;
    private bool scanned;
    public void Stamp(ResourceId source, int spawnLuck)
    {
        if (Owner.Lifecycle != ItemLifecycle.Constructing) throw new InvalidOperationException("Stamp during crate generation.");
        table = source;
        luck = spawnLuck;
    }
    public IReadOnlyList<ItemDefinition> Scan()
    {
        if (Owner?.Storage is not ILockableStorage { IsLocked: true }) return Array.Empty<ItemDefinition>();
        var contents = new List<ItemDefinition>();
        foreach (var item in Owner.Components.Contents.PhysicalChildren) contents.Add(item.Definition);
        MarkScanned();
        return contents.AsReadOnly();
    }
    public void MarkScanned()
    {
        if (scanned) return;
        scanned = true;
        MarkDataChanged();
    }
    internal void OnOpened(IGameItem box)
    {
        if (scanned || table == null) return;
        var shop = (box.Components.Possession?.Owner as Player)?.Inventory?.Session;
        if (shop != null && shop.Catalog.Results.Get(ShopLoot.Tables).TryGetValue(table.Value, out var entry) && entry is ICrateLootTable loot)
        {
            var ctx = CrateLoot.Context(shop);
            if (ctx.Luck > luck)
            {
                loot.Fill(box.Storage, ctx, replace: true);
                luck = ctx.Luck;
            }
        }
        MarkScanned();
    }
    public string StateKey => "ps::component/crate_manifest";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["table"] = table?.FullId, ["luck"] = luck, ["scanned"] = scanned };
    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid crate manifest.");
        table = (string)data["table"] is string id ? ResourceId.Parse(id) : null;
        luck = data.Value<int>("luck");
        scanned = data.Value<bool>("scanned");
    }
}

public interface ICrateLootTable : IContextualItemLootTable
{
    void Fill(IItemStorageAccess storage, ItemLootContext context, bool replace);
}

public readonly struct CrateLootEntry
{
    public ResourceId? Key { get; }
    /// <summary>Base percentage chance modified by Luck; values &lt; 0 are guaranteed.</summary>
    public double Chance { get; }
    public int Count { get; }
    public ContextSpawn Spawn { get; }

    public CrateLootEntry(double chance, ContextSpawn spawn, int count = 1, ResourceId? key = null)
    {
        if (!double.IsFinite(chance) || chance == 0) throw new ArgumentException("Invalid crate loot chance.", nameof(chance));
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        Chance = chance;
        Spawn = spawn ?? throw new ArgumentNullException(nameof(spawn));
        Count = count;
        Key = key;
    }

    public CrateLootEntry(double chance, WeightedItemLootTable.Spawn spawn, int count = 1, ResourceId? key = null)
        : this(chance, WeightedItemLootTable.Adapt(spawn), count, key) { }

    public static CrateLootEntry Guaranteed(ContextSpawn spawn, int count = 1, ResourceId? key = null) =>
        new(-1, spawn, count, key);

    public static CrateLootEntry Guaranteed(WeightedItemLootTable.Spawn spawn, int count = 1, ResourceId? key = null) =>
        new(-1, spawn, count, key);
}

/// <summary>Ordered crate loot table editable during ShopLoot.Tables registration before publication.</summary>
public sealed class CrateLootTable : ICrateLootTable, IFreezableLootTable
{
    private readonly List<CrateLootEntry> entries = new();
    private volatile bool frozen;

    public ResourceId Id { get; }
    public ItemDefinition Crate { get; }
    public IReadOnlyList<CrateLootEntry> Entries { get; }

    public CrateLootTable(ResourceId id, ItemDefinition crate, params CrateLootEntry[] entries)
    {
        if (id.Kind != "loot_table") throw new ArgumentException("Expected a loot table ID.", nameof(id));
        Id = id;
        Crate = crate ?? throw new ArgumentNullException(nameof(crate));
        Entries = this.entries.AsReadOnly();
        if (entries != null)
            foreach (var entry in entries)
                Add(entry);
    }

    private static CrateLootEntry Validate(CrateLootEntry entry)
    {
        if (entry.Spawn == null || entry.Count <= 0 || !double.IsFinite(entry.Chance) || entry.Chance == 0)
            throw new ArgumentException("Invalid crate loot entry.", nameof(entry));
        return entry;
    }

    private void RequireEditable()
    {
        if (frozen) throw new InvalidOperationException("Loot table has been published: " + Id);
    }

    void IFreezableLootTable.Freeze() => frozen = true;

    public void Add(CrateLootEntry entry)
    {
        RequireEditable();
        entries.Add(Validate(entry));
    }

    public void Insert(int index, CrateLootEntry entry)
    {
        RequireEditable();
        entries.Insert(index, Validate(entry));
    }

    public int FindIndex(ResourceId key) => FindIndex(entry => entry.Key.HasValue && entry.Key.Value.Equals(key));

    public int FindIndex(Predicate<CrateLootEntry> match)
    {
        if (match == null) throw new ArgumentNullException(nameof(match));
        return entries.FindIndex(match);
    }

    public bool InsertBefore(ResourceId key, CrateLootEntry entry) =>
        InsertAtMatch(FindIndex(key), 0, entry);

    public bool InsertAfter(ResourceId key, CrateLootEntry entry) =>
        InsertAtMatch(FindIndex(key), 1, entry);

    public bool InsertBefore(Predicate<CrateLootEntry> match, CrateLootEntry entry) =>
        InsertAtMatch(FindIndex(match), 0, entry);

    public bool InsertAfter(Predicate<CrateLootEntry> match, CrateLootEntry entry) =>
        InsertAtMatch(FindIndex(match), 1, entry);

    private bool InsertAtMatch(int index, int offset, CrateLootEntry entry)
    {
        RequireEditable();
        var valid = Validate(entry);
        if (index < 0) return false;
        entries.Insert(index + offset, valid);
        return true;
    }

    public void Replace(int index, CrateLootEntry entry)
    {
        RequireEditable();
        entries[index] = Validate(entry);
    }

    public void RemoveAt(int index)
    {
        RequireEditable();
        entries.RemoveAt(index);
    }

    public IGameItem Roll(IItemFactory factory, Random random) => Roll(new ItemLootContext(factory, random));

    public IGameItem Roll(ItemLootContext context) => context.Factory.Create(Crate, box =>
    {
        box.Get<ICrateManifest>().Stamp(Id, context.Luck);
        Fill(box.Storage, context, false);
    });

    public void Fill(IItemStorageAccess storage, ItemLootContext context, bool replace)
    {
        if (storage == null) throw new ArgumentNullException(nameof(storage));
        var batch = new List<IGameItem>();
        try
        {
            foreach (var entry in entries)
                for (int i = 0; i < entry.Count; i++)
                    if ((entry.Chance < 0 || context.Random.NextDouble() * 100 < entry.Chance * (1 + context.Luck / 100f)) && entry.Spawn(context) is { } item)
                        batch.Add(item);
            var previous = new List<(int Slot, IGameItem Item, int Rotation)>();
            var inserted = new List<int>();
            try
            {
                if (replace)
                {
                    int slot;
                    while ((slot = storage.NextExport()) >= 0)
                    {
                        var current = storage.GetSlot(slot)?.Item;
                        int origin = current != null && storage is IItemGridStorage grid && grid.TryGetPlacement(current, out var placement) ? placement.OriginIndex : slot;
                        if (!storage.TryExportItem(slot, out var old)) throw new InvalidOperationException("Cannot empty an opened crate.");
                        previous.Add((origin, old, old.Shape.Rotation));
                    }
                }
                foreach (var item in batch)
                {
                    int slot = storage.FindInput(item);
                    if (slot < 0) continue; // Native loot that cannot fit is discarded.
                    if (!storage.TryPutItem(item, slot)) throw new InvalidOperationException("The selected crate slot rejected its item.");
                    int occupied = storage is IItemGridStorage grid && grid.TryGetPlacement(item, out var placed) ? placed.MainIndex : slot;
                    inserted.Add(occupied);
                }
            }
            catch
            {
                for (int i = inserted.Count - 1; i >= 0; i--) storage.TryExportItem(inserted[i], out _);
                foreach (var original in previous)
                    if (!storage.TryPutItem(original.Item, original.Slot, original.Rotation))
                        throw new InvalidOperationException("Crate storage rejected its original contents.");
                throw;
            }
            foreach (var original in previous) original.Item.Destroy();
        }
        finally { foreach (var item in batch) if (!item.IsHeld()) item.Destroy(); }
    }
}

internal static class CrateLoot
{
    private static ResourceId Key(string name) => new("ps", "loot_table", "loot_crate_" + name);
    internal static ItemLootContext Context(ShopSession shop) =>
        new(shop.ItemFactory, GameplayRandom.Current, shop.Day, shop.SkipIntro, shop.Player.Properties.Get(ShopPlayerProperties.Luck), shop);
    internal static void Offer(ShopSession shop, string name, bool stolen = true)
    {
        var item = shop.Catalog.Results.Get(ShopLoot.Tables)[Key(name)].Roll(Context(shop));
        if (item == null) return;
        try
        {
            if (stolen) item.Get<IStolenGoods>().SetStolen(true);
            shop.OfferCounterItem(item, queueWhenFull: true);
        }
        finally { if (item.Lifecycle == ItemLifecycle.Alive && !item.IsHeld()) item.Destroy(); }
    }

    internal static void Register(DefinitionWriter<IItemLootTable> writer, IItemRegistry items, Func<IItemLootTable> food)
    {
        CrateLootEntry Item(int chance, string name, int count = 1, Action<IGameItem, ItemLootContext> init = null)
        {
            var id = StockItem.Item(name);
            return new(chance, ContextItem(items.Get(id), init), count, id);
        }
        CrateLootEntry Box(int chance, string name, string contents, int count) =>
            Item(chance, name, 1, (box, ctx) => StockItem.Fill(ctx.Factory, box.Storage, contents, count));
        CrateLootEntry Cell(int chance, string name, int min, int max) => Item(chance, name, 1, (cell, ctx) =>
        {
            int capacity = name == "energy_credit" ? 100 : 250;
            cell.Get<IItemPower>().TrySupply(capacity - ctx.Random.Next(min, max + 1));
        });
        CrateLootEntry Wine(int chance, string name, int count = 1)
        {
            var id = StockItem.Item(name);
            var spawn = ContextItem(items.Get(id));
            return new(chance, ctx => ctx.Shop.Offers(static access => access.Wine.Value) ? spawn(ctx) : null, count, id);
        }
        void RollModule(IGameItem module, ItemLootContext ctx) => module.Get<IModuleLootRoll>().Roll(ctx.Random, ctx.SkipIntro || ctx.Day >= 21);
        void Poor(IGameItem item, ItemLootContext ctx) { item.Get<Manufacturing.IEquipmentGrade>().Grade = Manufacturing.EquipmentGrade.Poor; }
        var tapes = new ItemDefinition[14];
        for (int i = 0; i < tapes.Length; i++) tapes[i] = items.Get(StockItem.Item("cassette" + (i + 1) + "d"));
        IGameItem Tape(ItemLootContext ctx)
        {
            var held = ctx.Shop?.Player.HeldItems;
            var pool = new List<ItemDefinition>(tapes.Length);
            foreach (var tape in tapes)
                if (held == null || held.Count(tape) == 0) pool.Add(tape);
            return ctx.Factory.Create(pool.Count == 0 ? tapes[ctx.Random.Next(tapes.Length)] : pool[ctx.Random.Next(pool.Count)]);
        }
        var tapeKey = new ResourceId("ps", "loot_entry", "cassette");
        void Register(string name, string box, params CrateLootEntry[] entries) =>
            writer.Register(new CrateLootTable(Key(name), items.Get(StockItem.Item(box)), entries));

        Register("evidence", "evidence_box",
            Item(20, "current_converter"),
            Item(4, "skincare_cream"),
            Item(6, "bottled_water_premium"),
            Item(4, "neuroactive_perfume"),
            Item(6, "pheromone_perfume"),
            Item(6, "turbo_booster_adv"),
            Item(6, "module_programmer"),
            Item(12, "precision_tool"),
            Item(6, "precision_tool_adv"),
            Item(6, "blue_blood_bag"),
            Item(15, "scav_token"),
            Item(6, "water_filter_adv"),
            Item(3, "portable_water_purifier"),
            Item(25, "large_purple_injector", 1, (item, _) => item.Get<IImmunivax>().SetCondition(InjectorCondition.Counterfeit)),
            Item(35, "pink_alt_injector", 2),
            Item(5, "bottled_water_premium"),
            Item(12, "heavy_handmade_pistol", 1, Poor),
            Item(12, "handmade_pistol", 1, Poor),
            Item(8, "stinger_smg", 1, Poor),
            Item(5, "decker_smg", 1, Poor),
            Item(12, "double_barrel_shotgun", 1, Poor),
            new(15, Tape, 1, tapeKey),
            Item(15, "kitchen_knife"),
            Item(12, "combat_knife"),
            Item(15, "glass_shard_shiv"),
            Item(15, "kitchen_cleaver"),
            Item(12, "hatchet"),
            Item(15, "pipe_weapon"),
            Item(25, "pink_injector"),
            Item(25, "raw_meat"),
            Item(15, "sec_keycard"),
            Item(20, "med_keycard"),
            Item(20, "eng_keycard"),
            Item(10, "cmd_keycard"),
            Item(75, "common_chemical", 2),
            Item(50, "restricted_chemical"),
            Item(33, "common_electronic"),
            Item(33, "scratcher"),
            Item(25, "processed_cheese"),
            Item(33, "unlicensed_phagimycin_pill", 4),
            Item(50, "dream_dust", 4),
            Item(33, "zyanide_pill", 2),
            Item(50, "fanta_pill", 4),
            Item(33, "small_pistol_ammo"),
            Item(33, "small_pistol_ammo_p"),
            Item(33, "small_pistol_ammo_nl"),
            Item(33, "heavy_pistol_ammo"),
            Item(33, "heavy_pistol_ammo_p"),
            Item(33, "heavy_pistol_ammo_nl"),
            Item(25, "nudka"),
            Wine(50, "wine_yeast_red", 2));
        Register("medical", "med_box",
            Item(50, "med_keycard", 2),
            Item(33, "black_injector", 2),
            Item(-1, "large_purple_injector", 1, (it, _) => it.Get<IImmunivax>().SetCondition(InjectorCondition.Genuine)),
            Item(25, "surgery_tool"),
            Item(75, "common_chemical", 3),
            Item(50, "restricted_chemical"),
            Item(50, "common_medical"),
            Item(75, "salve"),
            Item(75, "rubbing_alcohol"),
            Cell(-1, "energy_credit", 25, 50),
            Item(75, "bandage_item", 2),
            Item(50, "bandage_item", 2),
            Item(50, "blood_bag"),
            Item(25, "blue_blood_bag"),
            Item(33, "galaxy_blend", 2),
            Item(75, "hemostatic_bandage_item", 2),
            Item(50, "pink_injector"),
            Item(33, "pink_injector", 2),
            Item(50, "phagimycin_pill", 5),
            Item(50, "fanta_pill", 3),
            Item(50, "smelling_salt", 3),
            Item(50, "birth_control_pill", 3),
            Item(50, "caffeine_pill", 3));
        Register("security", "sec_box",
            Item(20, "glock_receiver"),
            Item(20, "stun_gun"),
            Item(33, "tazer"),
            Item(20, "current_converter"),
            Cell(-1, "energy_credit", 50, 100),
            Item(35, "stun_baton", 2),
            Item(35, "combat_knife", 2),
            Item(50, "pink_injector", 3),
            Item(50, "sec_keycard", 2),
            Item(50, "flashbang_grenade", 2),
            Item(33, "flashlight"),
            Item(50, "smoke_grenade", 2),
            Item(55, "heavy_pistol_ammo"),
            Item(55, "heavy_pistol_ammo_p"),
            Item(55, "heavy_pistol_ammo_nl"),
            Item(55, "heavy_pistol_ammo"),
            Item(55, "heavy_pistol_ammo_p"),
            Item(55, "heavy_pistol_ammo_nl"),
            Item(55, "topical_bandage_item", 2));
        Register("service", "service_box",
            new(20, Tape, 1, tapeKey),
            Item(33, "current_converter"),
            Item(8, "neuroactive_perfume"),
            Item(66, "ser_keycard"),
            Item(33, "ser_keycard"),
            Item(15, "aquascan"),
            Item(15, "uv_filter"),
            Item(12, "water_filter_adv"),
            Item(8, "portable_water_purifier"),
            Item(50, "toilet_paper"),
            Item(33, "toilet_paper"),
            Item(15, "toilet_paper"),
            Item(33, "processed_cheese"),
            Item(75, "toothpaste"),
            Item(75, "water_filter"),
            Item(50, "water_filter"),
            Item(33, "water_filter"),
            Box(33, "nutrifruit_seed_packet", "nutrifruit_seed", 9),
            Box(50, "water_test_container", "water_test_strip", 10),
            Box(50, "water_tablet_container", "water_tablet", 9),
            Cell(75, "energy_credit", 100, 100),
            Cell(25, "energy_credit", 33, 33),
            Item(33, "box_cutter"),
            Item(33, "kitchen_knife"),
            Item(25, "hatchet"),
            Item(33, "paper_towel", 2),
            Item(33, "shampoo", 2),
            Item(33, "caffeine_pill", 3),
            Item(75, "kotton_seed"),
            Item(50, "kotton_seed"),
            Item(33, "kotton_seed"),
            Item(75, "hydroreed_seed"),
            Item(50, "hydroreed_seed"),
            Item(25, "module_bay_expansion_kit"),
            Item(50, "nutrient_tablet", 3),
            new(-1, ctx => food().Roll(ctx), 2, ShopLoot.PackedFood));
        Register("engineering", "eng_box",
            Item(12, "energy_credit_breeder"),
            Item(4, "system_capped_neural_core"),
            Item(25, "module_bay_expansion_kit", 2),
            Item(50, "current_converter"),
            Cell(-1, "energy_credit", 100, 100),
            Cell(50, "energy_credit", 0, 100),
            Cell(-1, "energy_credit_ext", 0, 125),
            Item(50, "screwdriver"),
            Item(50, "wire_cutter"),
            Item(50, "welder"),
            Item(25, "module_extractor", 2),
            Item(12, "module_extractor_advanced"),
            Item(25, "turbo_booster", 2),
            Item(8, "turbo_booster_adv"),
            Item(8, "module_programmer"),
            Item(8, "programmable_printer_chip"),
            Item(25, "precision_tool"),
            Item(8, "precision_tool_adv"),
            Item(12, "advanced_flux_agent"),
            Item(15, "furnace_module_blast"),
            Item(50, "eng_keycard", 2),
            Item(50, "system_module_performance", 1, RollModule),
            Item(50, "system_module_efficiancy", 1, RollModule),
            Item(50, "system_module_quality", 1, RollModule),
            Item(50, "node_medium", 2, RollModule),
            Item(33, "system_module_overclock"),
            Item(33, "system_module_eco"),
            Item(33, "system_module_fineness"),
            Item(33, "common_electronic", 3),
            Item(33, "nuts_metal", 2),
            Item(50, "flux_agent", 3),
            Item(50, "crowbar"));
    }
}
