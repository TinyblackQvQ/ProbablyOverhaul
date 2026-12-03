using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using static ProbablyOverhaul.Shop.WeightedItemLootTable;

namespace ProbablyOverhaul.Shop;

internal static class DumpingGroundLoot
{
    private static void ConfigureRandomModule(IGameItem item, ItemLootContext context)
    {
        if (item.TryGet<Machines.IModuleLootRoll>(out var roll))
            roll.Roll(context.Random, context.SkipIntro || context.Day >= 21);
    }

    internal static readonly ResourceId Junk = new("ps", "loot_table", "junk"), Material = new("ps", "loot_table", "material");
    internal static readonly ResourceId Household = new("ps", "loot_table", "household"), Medical = new("ps", "loot_table", "medical_supplies");
    internal static readonly ResourceId NonJunk = new("ps","loot_table","dumping_ground_non_junk");
    internal static readonly ResourceId Key = ResourceId.Parse("ps::loot_table/dumping_ground");

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(ShopLoot.Tables, (writer, results) =>
        {
            var items = results.Get(BuiltInFlows.Items);
            var unavailable = new SortedSet<string>(System.StringComparer.Ordinal);
            ContextSpawn Stock(string id)
            {
                var key = StockItem.Item(id);
                if (items.TryGet(key,out var definition))
                    return id == "scratcher" ? ContextItem(definition,(item,ctx) => item.Get<ScratchTicket>().Generate(ctx.Random,ctx.Luck)) : ContextItem(definition);
                unavailable.Add(key.FullId);
                return _ => null;
            }
            ContextSpawn Module(string id) => ContextItem(items.Get(StockItem.Item(id)), ConfigureRandomModule);
            ContextSpawn FullBox(string box, string contents, int count) => ContextItem(items.Get(StockItem.Item(box)),
                (item, context) => StockItem.Fill(context.Factory, item.Get<IItemStorageAccess>(), contents, count));

            var junkTable = ContextPool(
                (0.85000002, Stock("junk")),
                (0.03, Stock("glass_shard")),
                (0.03, Stock("system_module_ruined")),
                (0.03, Stock("pipe_weapon")),
                (0.03, Stock("empty_beer_bottle")),
                (0.03, Stock("scratcher")));
            var materialTable = ContextPool(
                (0.12499999, Stock("scrap_metal")),
                (0.12499999, Stock("nuts_metal")),
                (0.125, Stock("flux_agent")),
                (0.125, Stock("printer_plastic")),
                (0.125, Stock("wire")),
                (0.12499999, Stock("gun_part")),
                (0.125, Stock("common_electronic")),
                (0.12499999, Stock("kotton_fabric")));
            var t1moduleTable = ContextPool(
                (0.33333331, Module("system_module_performance")),
                (0.33333331, Module("system_module_efficiancy")),
                (0.33333334, Module("system_module_quality")));
            var t2moduleTable = ContextPool(
                (0.33333331, Module("system_module_overclock")),
                (0.33333331, Module("system_module_eco")),
                (0.33333334, Module("system_module_fineness")));
            var toolTable = ContextPool(
                (0.16666666, Stock("screwdriver")),
                (0.16666666, Stock("wire_cutter")),
                (0.16666667, Stock("module_extractor")),
                (0.16666667, Stock("welder")),
                (0.16666667, Stock("turbo_booster")),
                (0.16666666, Stock("crowbar")));
            var householdTable = ContextPool(
                (0.12499999, Stock("caffeine_pill")),
                (0.12499999, Stock("toothpaste")),
                (0.125, Stock("water_filter")),
                (0.125, Stock("shampoo")),
                (0.125, Stock("paper_towel")),
                (0.12499999, Stock("toilet_paper")),
                (0.125, FullBox("water_test_container", "water_test_strip", 10)),
                (0.12499999, FullBox("water_tablet_container", "water_tablet", 9)));
            var makeshiftWeaponTable = ContextPool(
                (0.24999999, Stock("glass_shard_shiv")),
                (0.24999999, Stock("box_cutter")),
                (0.25, Stock("kitchen_knife")),
                (0.25, Stock("pipe_weapon")));
            var packedFood = new WeightedItemLootTable(ShopLoot.PackedFood, new (double,ContextSpawn)[] {
                (0.08181818, Stock("galaxy_blend")),
                (0.08181818, Stock("energy_drink")),
                (0.08181819, Stock("soda_red")),
                (0.08181819, Stock("cat_bar")),
                (0.08181819, Stock("li_eat_snackbar")),
                (0.08181818, Stock("red_beer")),
                (0.08181819, Stock("processed_milk")),
                (0.08181818, Stock("processed_juice")),
                (0.08181819, Stock("processed_meat")),
                (0.08181818, Stock("zerochew")),
                (0.08181819, Stock("cup_noodle")),
                (0.05, Stock("nudka")),
                (0.05000001, Stock("beis_icecream")) });
            writer.Register(packedFood);
            var catalog = writer.Shop;
            CrateLoot.Register(writer, items, () => catalog.Results.Get(ShopLoot.Tables)[ShopLoot.PackedFood]);
            var dumpingGroundMedical = ContextPool(
                (0.33333331, Stock("bandage_item")),
                (0.33333331, Stock("hemostatic_bandage_item")),
                (0.33333334, Stock("topical_bandage_item")));
            var otherGroups = new (double Weight,ContextSpawn Create)[] {
                (0.15, materialTable),
                (0.01, t1moduleTable),
                (0.005, t2moduleTable),
                (0.02, toolTable),
                (0.0475, householdTable),
                (0.02, makeshiftWeaponTable),
                (0.0475, packedFood.Roll),
                (0.05, dumpingGroundMedical) };
            writer.Register(new WeightedItemLootTable(Household, new (double, ContextSpawn)[] { (1, householdTable) }));
            writer.Register(new WeightedItemLootTable(Medical, new (double, ContextSpawn)[] { (1, dumpingGroundMedical) }));
            writer.Register(new WeightedItemLootTable(Junk, new (double, ContextSpawn)[] { (1, junkTable) }));
            writer.Register(new WeightedItemLootTable(Material, new (double, ContextSpawn)[] { (1, materialTable) }));
            writer.Register(new WeightedItemLootTable(NonJunk,otherGroups));
            var allGroups = new (double,ContextSpawn)[otherGroups.Length+1];
            allGroups[0] = (.65,junkTable);
            System.Array.Copy(otherGroups,0,allGroups,1,otherGroups.Length);
            writer.Register(new WeightedItemLootTable(Key,allGroups));
            if (unavailable.Count != 0) writer.Events.Publish(new MissingLootContent(Key,unavailable));
        });
    }

}
