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

internal sealed class CrateLoot : ICrateLootTable
{
    private readonly struct Entry
    {
        internal int Chance { get; }
        internal int Count { get; }
        internal readonly ContextSpawn Spawn;
        internal Entry(int chance, ContextSpawn spawn, int count = 1) { Chance = chance; Spawn = spawn; Count = count; }
    }
    public ResourceId Id { get; }
    private readonly ItemDefinition crate;
    private readonly Entry[] entries;
    private CrateLoot(string name, ItemDefinition crate, Entry[] entries)
    { Id = Key(name); this.crate = crate; this.entries = entries; }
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
    public IGameItem Roll(IItemFactory factory, Random random) => Roll(new ItemLootContext(factory, random));
    public IGameItem Roll(ItemLootContext context) => context.Factory.Create(crate, box =>
    {
        box.Get<ICrateManifest>().Stamp(Id, context.Luck);
        Fill(box.Storage, context, false);
    });
    public void Fill(IItemStorageAccess storage, ItemLootContext context, bool replace)
    {
        var batch = new List<IGameItem>();
        try
        {
            foreach (var entry in entries)
                for (int i = 0; i < entry.Count; i++)
                    if ((entry.Chance < 0 || context.Random.NextDouble() * 100 < entry.Chance * (1 + context.Luck / 100f)) && entry.Spawn(context) is {} item)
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

    internal static void Register(DefinitionWriter<IItemLootTable> writer, IItemRegistry items, Func<IItemLootTable> food)
    {
        ContextSpawn Item(string name, Action<IGameItem, ItemLootContext> init = null) =>
            ContextItem(items.Get(StockItem.Item(name)), init);
        ContextSpawn Box(string name, string contents, int count) => Item(name, (box, ctx) => StockItem.Fill(ctx.Factory, box.Storage, contents, count));
        ContextSpawn Cell(string name, int min, int max) => Item(name, (cell, ctx) =>
        {
            int capacity = name == "energy_credit" ? 100 : 250;
            cell.Get<IItemPower>().TrySupply(capacity - ctx.Random.Next(min, max + 1));
        });
        ContextSpawn Wine(ContextSpawn spawn) => ctx => ctx.Shop.Offers(static access => access.Wine.Value) ? spawn(ctx) : null;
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
        void Register(string name, string box, params Entry[] entries)
        {
            var table = new CrateLoot(name, items.Get(StockItem.Item(box)), entries);
            writer.Register(table);
        }
        Register("evidence", "evidence_box",
            new(20, Item("current_converter")),
            new(4, Item("skincare_cream")),
            new(6, Item("bottled_water_premium")),
            new(4, Item("neuroactive_perfume")),
            new(6, Item("pheromone_perfume")),
            new(6, Item("turbo_booster_adv")),
            new(6, Item("blue_blood_bag")),
            new(15, Item("scav_token")),
            new(6, Item("water_filter_adv")),
            new(3, Item("portable_water_purifier")),
            new(25, Item("large_purple_injector", (item, _) => item.Get<IImmunivax>().SetCondition(InjectorCondition.Counterfeit))),
            new(35, Item("pink_alt_injector"), 2),
            new(5, Item("bottled_water_premium")),
            new(12, Item("heavy_handmade_pistol", Poor)),
            new(12, Item("handmade_pistol", Poor)),
            new(15, Tape),
            new(15, Item("kitchen_knife")),
            new(12, Item("combat_knife")),
            new(15, Item("glass_shard_shiv")),
            new(15, Item("kitchen_cleaver")),
            new(12, Item("hatchet")),
            new(15, Item("pipe_weapon")),
            new(25, Item("pink_injector")),
            new(25, Item("raw_meat")),
            new(15, Item("sec_keycard")),
            new(20, Item("med_keycard")),
            new(20, Item("eng_keycard")),
            new(10, Item("cmd_keycard")),
            new(75, Item("common_chemical"), 2),
            new(50, Item("restricted_chemical")),
            new(33, Item("common_electronic")),
            new(33, Item("scratcher")),
            new(25, Item("processed_cheese")),
            new(33, Item("unlicensed_phagimycin_pill"), 4),
            new(50, Item("dream_dust"), 4),
            new(33, Item("zyanide_pill"), 2),
            new(50, Item("fanta_pill"), 4),
            new(33, Item("small_pistol_ammo")),
            new(33, Item("small_pistol_ammo_p")),
            new(33, Item("small_pistol_ammo_nl")),
            new(33, Item("heavy_pistol_ammo")),
            new(33, Item("heavy_pistol_ammo_p")),
            new(33, Item("heavy_pistol_ammo_nl")),
            new(25, Item("nudka")),
            new(50, Wine(Item("wine_yeast_red")), 2));
        Register("medical", "med_box",
            new(50, Item("med_keycard"), 2),
            new(33, Item("black_injector"), 2),
            new(-1, Item("large_purple_injector", (it, _) => it.Get<IImmunivax>().SetCondition(InjectorCondition.Genuine))),
            new(25, Item("surgery_tool")),
            new(75, Item("common_chemical"), 3),
            new(50, Item("restricted_chemical")),
            new(50, Item("common_medical")),
            new(75, Item("salve")),
            new(75, Item("rubbing_alcohol")),
            new(-1, Cell("energy_credit", 25, 50)),
            new(75, Item("bandage_item"), 2),
            new(50, Item("bandage_item"), 2),
            new(50, Item("blood_bag")),
            new(25, Item("blue_blood_bag")),
            new(33, Item("galaxy_blend"), 2),
            new(75, Item("hemostatic_bandage_item"), 2),
            new(50, Item("pink_injector")),
            new(33, Item("pink_injector"), 2),
            new(50, Item("phagimycin_pill"), 5),
            new(50, Item("fanta_pill"), 3),
            new(50, Item("smelling_salt"), 3),
            new(50, Item("birth_control_pill"), 3),
            new(50, Item("caffeine_pill"), 3));
        Register("security", "sec_box",
            new(20, Item("glock_receiver")),
            new(20, Item("stun_gun")),
            new(33, Item("tazer")),
            new(20, Item("current_converter")),
            new(-1, Cell("energy_credit", 50, 100)),
            new(35, Item("stun_baton"), 2),
            new(35, Item("combat_knife"), 2),
            new(50, Item("pink_injector"), 3),
            new(50, Item("sec_keycard"), 2),
            new(50, Item("flashbang_grenade"), 2),
            new(33, Item("flashlight")),
            new(50, Item("smoke_grenade"), 2),
            new(55, Item("heavy_pistol_ammo")),
            new(55, Item("heavy_pistol_ammo_p")),
            new(55, Item("heavy_pistol_ammo_nl")),
            new(55, Item("heavy_pistol_ammo")),
            new(55, Item("heavy_pistol_ammo_p")),
            new(55, Item("heavy_pistol_ammo_nl")),
            new(55, Item("topical_bandage_item"), 2));
        Register("service", "service_box",
            new(20, Tape),
            new(33, Item("current_converter")),
            new(8, Item("neuroactive_perfume")),
            new(66, Item("ser_keycard")),
            new(33, Item("ser_keycard")),
            new(15, Item("aquascan")),
            new(15, Item("uv_filter")),
            new(12, Item("water_filter_adv")),
            new(8, Item("portable_water_purifier")),
            new(50, Item("toilet_paper")),
            new(33, Item("toilet_paper")),
            new(15, Item("toilet_paper")),
            new(33, Item("processed_cheese")),
            new(75, Item("toothpaste")),
            new(75, Item("water_filter")),
            new(50, Item("water_filter")),
            new(33, Item("water_filter")),
            new(33, Box("nutrifruit_seed_packet", "nutrifruit_seed", 9)),
            new(50, Box("water_test_container", "water_test_strip", 10)),
            new(50, Box("water_tablet_container", "water_tablet", 9)),
            new(75, Cell("energy_credit", 100, 100)),
            new(25, Cell("energy_credit", 33, 33)),
            new(33, Item("box_cutter")),
            new(33, Item("kitchen_knife")),
            new(25, Item("hatchet")),
            new(33, Item("paper_towel"), 2),
            new(33, Item("shampoo"), 2),
            new(33, Item("caffeine_pill"), 3),
            new(75, Item("kotton_seed")),
            new(50, Item("kotton_seed")),
            new(33, Item("kotton_seed")),
            new(75, Item("hydroreed_seed")),
            new(50, Item("hydroreed_seed")),
            new(25, Item("module_bay_expansion_kit")),
            new(50, Item("nutrient_tablet"), 3),
            new(-1, ctx => food().Roll(ctx), 2));
        Register("engineering", "eng_box",
            new(12, Item("energy_credit_breeder")),
            new(4, Item("system_capped_neural_core")),
            new(25, Item("module_bay_expansion_kit"), 2),
            new(50, Item("current_converter")),
            new(-1, Cell("energy_credit", 100, 100)),
            new(50, Cell("energy_credit", 0, 100)),
            new(-1, Cell("energy_credit_ext", 0, 125)),
            new(50, Item("screwdriver")),
            new(50, Item("wire_cutter")),
            new(50, Item("crowbar")),
            new(50, Item("welder")),
            new(25, Item("module_extractor"), 2),
            new(12, Item("module_extractor_advanced")),
            new(25, Item("turbo_booster"), 2),
            new(8, Item("turbo_booster_adv")),
            new(12, Item("advanced_flux_agent")),
            new(15, Item("furnace_module_blast")),
            new(50, Item("eng_keycard"), 2),
            new(50, Item("system_module_performance", RollModule)),
            new(50, Item("system_module_efficiancy", RollModule)),
            new(50, Item("system_module_quality", RollModule)),
            new(50, Item("node_medium", RollModule), 2),
            new(33, Item("system_module_overclock")),
            new(33, Item("system_module_eco")),
            new(33, Item("system_module_fineness")),
            new(33, Item("common_electronic"), 3),
            new(33, Item("nuts_metal"), 2),
            new(50, Item("flux_agent"), 3));
    }
}
