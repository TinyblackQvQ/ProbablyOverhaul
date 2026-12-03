using System;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static partial class WaterMerchants
{
    private static readonly string[] commonModules = { "system_module_performance", "system_module_efficiancy", "system_module_quality" };
    private static readonly string[] advancedModules = { "system_module_overclock", "system_module_eco", "system_module_fineness" };
    private static readonly string[] farmModules = { "nutrifruit", "dream_cap", "kotton_loom", "nightmare_cap", "fillerweed_production", "hydroreed_filter", "smuggler" };
    private static readonly string[] jacksonSigns = { "sign_water", "sign_food", "sign_medical", "sign_household", "sign_material" };

    private static void OfferJacksonModule(ShopSession shop, string id) =>
        shop.OfferCounterItem(StockItem.Item(id), module => module.Get<IModuleLootRoll>().Roll(GameplayRandom.Current,
            shop.SkipIntro || shop.Day >= 21));

    private static void OfferJacksonModules(ShopSession shop, string[] pool, int chance)
    {
        foreach (var id in pool)
            if (chance == 100 || Roll(chance)) OfferJacksonModule(shop,id);
    }

    private static void OfferJacksonTape(ShopSession shop)
    {
        var tapes = Enumerable.Range(1, 14).Select(i => "cassette" + i + "d").ToArray();
        var owned = shop.GetGrid(ShopArea.CassetteStorage).Placed.Concat(shop.GetGrid(ShopArea.CassetteDeck).Placed)
            .Select(p => p.Item.Definition.Id);
        var missing = tapes.Where(id => !owned.Contains(StockItem.Item(id))).ToArray();
        var choices = missing.Length == 0 ? tapes : missing;
        shop.OfferCounterItem(StockItem.Item(choices[Draw(0, choices.Length - 1)]));
    }

    private static void OfferNetworkEquipment(ShopSession shop, IItemRegistry catalog, bool first, bool second,
        ItemDefinition scanner, ItemDefinition printer, ItemDefinition analyser, ItemDefinition genetics)
    {
        bool Owns(string id) => shop.Player.HeldItems.Count(catalog.Get(StockItem.Item(id))) > 0;
        void Offer(string id, Action<IGameItem> prepare = null) => shop.OfferCounterItem(StockItem.Item(id), prepare);
        void Stock(ItemDefinition definition)
        {
            if (definition != null && shop.Player.HeldItems.Count(definition) == 0) shop.OfferCounterItem(definition.Id);
        }
        void Missing(string id, int chance = 100)
        {
            if (!Owns(id) && (chance == 100 || Roll(chance))) Offer(id);
        }
        void Machine(string id, string manual, int newChance = 100)
        {
            if (Roll(Owns(id) ? 25 : newChance))
                Offer(id, it => FarmConnections.InstallManual(shop.ItemFactory, it, manual, shop.Text));
        }
        if (HasNetwork(shop))
        {
            Stock(scanner);
            Missing("water_filter_adv", 15);
            if (Roll(15)) Offer("portable_water_purifier", it => it.Get<IPortablePurifier>().SetRemaining(Draw(15, 50)));
            if (Roll(Owns("uv_filter") ? 10 : 20)) Offer("uv_filter");
            Stock(printer);
            Machine("water_purifier", "water_purifier");
            for (int i = 0; i < 1 + (first ? 1 : 0) + (second ? 1 : 0); i++) if (Roll(50)) Offer("water_tank");
            Machine("moisture_farm", "moisture_farm");
        }
        if (shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Farmer))
        {
            Missing("hydroponic_guide");
            Machine("hydroponic", "hydroponic", 66);
            foreach (var type in farmModules) if (Roll(25)) Offer("farm_module_" + type);
            Stock(analyser);
        }
        if (shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Chemist))
        {
            for (int i = 0; i < 1 + (first ? 1 : 0) + (second ? 1 : 0); i++) if (Roll(50)) Offer("chem_module");
            if (Roll(25)) Offer("chem_module");
        }
        bool dna = shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Dna);
        if (dna)
        {
            if (Roll(50)) FarmConnections.OfferManipulator(shop);
            int disks = 1 + (Roll(50) ? 1 : 0) + (Roll(50) ? 1 : 0) + (first ? 1 : 0) + (second ? 1 : 0);
            for (int i = 0; i < disks; i++) Offer("plant_dna_disk");
            foreach (var suffix in new[] { "stabilizer", "positive_filter", "negative_filter", "precision" })
                if (Roll(25)) Offer("dna_manipulator_module_"+suffix);
        }
        if (dna || shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Rancher)) Stock(genetics);
        if (shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Winemaker))
        {
            if (Roll(33)) Offer("wine_rack", it => FarmConnections.InstallManual(shop.ItemFactory, it, "age_well", shop.Text));
            if (Roll(20)) Offer("wine_yeast_infinite");
        }
        bool aqua = shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Aqua);
        if (aqua)
        {
            if (Roll(Owns("ras") ? 50 : 66))
                Offer("ras", it => StockItem.Fill(shop.ItemFactory, it.Get<IWorkstationAccess>(), "ras_water_tank", 1));
            if (Roll(Owns("livestock_feed_dispenser") ? 50 : 66)) Offer("livestock_feed_dispenser");
        }
        if (aqua || shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Rancher)) Offer("auto_butcher");
    }
}
