using ProbablyOverhaul.NewGame;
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
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item(id), module => module.Get<IModuleLootRoll>().Roll(GameplayRandom.Current,
            shop.Get<RunOpening>().SkipIntro || shop.Day >= 21));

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
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item(choices[Draw(0, choices.Length - 1)]));
    }

    private static void OfferNetworkEquipment(ShopSession shop, IItemRegistry catalog, bool first, bool second,
        ItemDefinition scanner, ItemDefinition printer, ItemDefinition analyser, ItemDefinition genetics)
    {
        bool Owns(string id) => shop.Player.HeldItems.Count(catalog.Get(StockItem.Item(id))) > 0;
        void Offer(string id, Action<IGameItem> prepare = null) => ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item(id), prepare);
        void Stock(ItemDefinition definition)
        {
            if (definition != null && shop.Player.HeldItems.Count(definition) == 0) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(definition.Id);
        }
        void Missing(string id, int chance = 100)
        {
            if (!Owns(id) && (chance == 100 || Roll(chance))) Offer(id);
        }
        void Machine(string id, int newChance = 100)
        {
            if (Roll(Owns(id) ? 25 : newChance))
                Offer(id, it => MachineInstructions.Install(shop.ItemFactory,it));
        }
        if (HasNetwork(shop))
        {
            Stock(scanner);
            Missing("water_filter_adv", 15);
            if (Roll(15)) Offer("portable_water_purifier", it => it.Get<IPortablePurifier>().SetRemaining(Draw(15, 50)));
            if (Roll(Owns("uv_filter") ? 10 : 20)) Offer("uv_filter");
            Stock(printer);
            Machine("water_purifier");
            for (int i = 0; i < 1 + (first ? 1 : 0) + (second ? 1 : 0); i++) if (Roll(50)) Offer("water_tank");
            Machine("moisture_farm");
        }
        if (shop.Offers(static access => access.Crops.Value))
        {
            Missing("hydroponic_guide");
            Machine("hydroponic", 66);
            foreach (var type in farmModules) if (Roll(25)) Offer("farm_module_" + type);
            Stock(analyser);
        }
        if (shop.Offers(static access => access.Reagents.Value))
        {
            for (int i = 0; i < 1 + (first ? 1 : 0) + (second ? 1 : 0); i++) if (Roll(50)) Offer("chem_module");
            if (Roll(25)) Offer("chem_module");
        }
        bool dna = shop.Offers(static access => access.Genetics.Value);
        if (dna)
        {
            if (Roll(50)) FarmConnections.OfferManipulator(shop);
            int disks = 1 + (Roll(50) ? 1 : 0) + (Roll(50) ? 1 : 0) + (first ? 1 : 0) + (second ? 1 : 0);
            for (int i = 0; i < disks; i++) Offer("plant_dna_disk");
            foreach (var suffix in new[] { "stabilizer", "positive_filter", "negative_filter", "precision" })
                if (Roll(25)) Offer("dna_manipulator_module_"+suffix);
        }
        if (dna || shop.Offers(static access => access.Livestock.Value)) Stock(genetics);
        if (shop.Offers(static access => access.Wine.Value))
        {
            if (Roll(33)) Offer("wine_rack", it => MachineInstructions.Install(shop.ItemFactory,it));
            if (Roll(20)) Offer("wine_yeast_infinite");
        }
        bool aqua = shop.Offers(static access => access.Fish.Value);
        if (aqua)
        {
            if (Roll(Owns("ras") ? 50 : 66))
                Offer("ras", it => StockItem.Fill(shop.ItemFactory, it.Get<IWorkstationAccess>(), "ras_water_tank", 1));
            if (Roll(Owns("livestock_feed_dispenser") ? 50 : 66)) Offer("livestock_feed_dispenser");
        }
        if (aqua || shop.Offers(static access => access.Livestock.Value)) Offer("auto_butcher");
    }
}
