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
    private static readonly string[] commonModules = { "system_module_performance", "system_module_efficiancy", "system_module_quality", "node_medium" };
    private static readonly string[] advancedModules = { "system_module_overclock", "system_module_eco", "system_module_fineness" };
    private static readonly string[] farmModules = { "nutrifruit", "dream_cap", "kotton_loom", "nightmare_cap", "fillerweed_production", "hydroreed_filter", "smuggler" };
    private static readonly string[] signsAndGuides = { "sign_water", "sign_food", "sign_medical", "sign_household", "sign_material", "black_lamp", "cigarette_guide", "cigarette_color" };

    private static void OfferEquipment(ShopSession shop, IItemRegistry catalog)
    {
        bool Owns(string id) => shop.Player.HeldItems.Count(catalog.Get(StockItem.Item(id))) > 0;
        void Offer(string id, Action<IGameItem> prepare = null) => shop.OfferCounterItem(StockItem.Item(id), prepare);
        void Missing(string id, int chance = 100, Action<IGameItem> prepare = null)
        {
            if (!Owns(id) && (chance == 100 || Roll(chance))) Offer(id, prepare);
        }
        void Machine(string id, string manual, int newChance = 100)
        {
            if (Roll(Owns(id) ? 25 : newChance))
                Offer(id, it => FarmConnections.InstallManual(shop.ItemFactory, it, manual, shop.Text));
        }
        void Modules(string[] pool, int chance)
        {
            foreach (var id in pool)
                if (chance == 100 || Roll(chance))
                    Offer(id, it => it.Get<IModuleLootRoll>().Roll(GameplayRandom.Current, shop.SkipIntro || shop.Day >= 21));
        }

        bool first = shop.HasNetworkUpgrade(FarmConnections.Jackson1), second = shop.HasNetworkUpgrade(FarmConnections.Jackson2);
        Missing("security_alarm", 66, it=>FarmConnections.InstallManual(shop.ItemFactory,it,"alarm",shop.Text));
        if (Roll(20)) Offer("alarm_module_transmitter");
        Missing("metal_scanner", 50);
        Missing("flashlight", 50);
        foreach (var id in signsAndGuides) Missing(id);
        if (Roll(15 + (int)shop.Player.Reputation.ForFaction(FactionRanks.Market).Amount / 2)) Offer("black_lamp");
        if (shop.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess)) { Missing("stamp_guide"); Missing("logo_checker"); }
        if (shop.Player.Get<StoryFlags>().Get<bool>(InspectionSupplies.InjectorsIntroduced)) Missing("injector_guide");
        if (Roll(5)) Offer("mouse_trap");
        if (Roll(8))
        {
            var tapes = Enumerable.Range(1, 14).Select(i => "cassette" + i + "d").ToArray();
            var owned = shop.GetGrid(ShopArea.CassetteStorage).Placed.Concat(shop.GetGrid(ShopArea.CassetteDeck).Placed)
                .Select(p => p.Item.Definition.Id);
            var missing = tapes.Where(id => !owned.Contains(StockItem.Item(id))).ToArray();
            var choices = missing.Length == 0 ? tapes : missing;
            Offer(choices[Draw(0, choices.Length - 1)]);
        }

        if (Roll(4)) Offer("module_extractor_advanced");
        if (HasNetwork(shop))
        {
            Missing("water_filter_adv", 15);
            Missing("portable_water_purifier", 15, it => it.Get<IPortablePurifier>().SetRemaining(Draw(15, 50)));
            if (Roll(Owns("uv_filter") ? 10 : 20)) Offer("uv_filter");
            Machine("water_purifier", "water_purifier");
            for (int i = 0; i < 1 + (first ? 1 : 0) + (second ? 1 : 0); i++) if (Roll(50)) Offer("water_tank");
            Machine("moisture_farm", "moisture_farm");
        }
        if (shop.HasNetworkUpgrade(FarmConnections.Farmer))
        {
            Missing("hydroponic_guide");
            Machine("hydroponic", "hydroponic", 66);
            foreach (var type in farmModules) if (Roll(25)) Offer("farm_module_" + type);
        }
        if (shop.HasNetworkUpgrade(FarmConnections.Chemist))
        {
            for (int i = 0; i < 1 + (first ? 1 : 0) + (second ? 1 : 0); i++) if (Roll(50)) Offer("chem_module");
            if (Roll(25)) Offer("chem_module");
        }
        if (shop.HasNetworkUpgrade(FarmConnections.Winemaker))
        {
            if (Roll(33)) Offer("wine_rack", it => FarmConnections.InstallManual(shop.ItemFactory, it, "age_well", shop.Text));
            if (Roll(20)) Offer("wine_yeast_infinite");
        }
        bool aqua = shop.HasNetworkUpgrade(FarmConnections.Aqua);
        if (aqua)
        {
            if (Roll(Owns("ras") ? 50 : 66))
                Offer("ras", it => StockItem.Fill(shop.ItemFactory, it.Get<IWorkstationAccess>(), "ras_water_tank", 1));
            if (Roll(Owns("livestock_feed_dispenser") ? 50 : 66)) Offer("livestock_feed_dispenser");
        }
        if (aqua || shop.HasNetworkUpgrade(FarmConnections.Rancher)) Offer("auto_butcher");
        Modules(commonModules, 33);
        Modules(advancedModules, 16);
        if (first) { Modules(commonModules, 100); if (Roll(20)) Offer("module_bay_expansion_kit"); }
        if (second) { Modules(commonModules, 100); Modules(advancedModules, 100); if (Roll(20)) Offer("module_bay_expansion_kit"); }
    }
}
