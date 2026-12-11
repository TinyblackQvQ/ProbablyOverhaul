using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Agriculture;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

internal static class RegularGuestStock
{
    private static bool Roll(int chance) => GameplayRandom.Current.Next(100) < chance;
    private static void Give(ShopSession s, string id, int n = 1)
    {
        for (int i = 0; i < n; i++) ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item(id));
    }
    internal static void Junk(ShopSession s)
    {
        Give(s, "scrap_metal", Roll(50) ? 4 : 3); Give(s, "common_electronic", Roll(15) ? 2 : 1);
        Give(s, "nuts_metal", 2); Give(s, "wire", Roll(50) ? 3 : 2); Give(s, "printer_plastic", Roll(50) ? 3 : 2);
        if (s.Offers(static access => access.Wine.Value))
            for (int i = 0; i < 3; i++) if (Roll(50)) Give(s, "wine_bottle");
    }
    internal static void FoodCrate(ShopSession s)
    {
        var item = s.Catalog.Results.Get(ShopLoot.Tables)[ShopLoot.PackedFood].Roll(CrateLoot.Context(s));
        if (item == null) return;
        int price = (int)item.Definition.DefaultUnitValue;
        int n = GameplayRandom.Current.Next(5, 7) + (s.Day >= 20 ? 1 : 0) + (price <= 10 ? 1 : 0) + (price <= 16 ? 1 : 0);
        var id = item.Definition.Id;
        ICustomerStock.Find(s.CurrentVisit)?.TryOffer(item);
        for (int i = 1; i < n; i++) ICustomerStock.Find(s.CurrentVisit)?.TryOffer(id);
    }
    internal static void Marked(ShopSession s)
    {
        var flags = s.Player.Get<StoryFlags>();
        var stock = new List<Action>(3);
        if (flags.Get<bool>(ShopStoryContent.StampsIntroduced) && s.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CommissaryAccess))
            stock.Add(() => InspectionSupplies.OfferStamp(s));
        if (flags.Get<bool>("tutorial.visualInspectionIntroduced"))
            stock.Add(() => ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item("packet_red_cigarette"), it => OpeningVisitors.RandomPacket(it.Get<ICigaretteMarkings>(), true)));
        if (flags.Get<bool>(InspectionSupplies.InjectorsIntroduced))
            stock.Add(() => ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item("large_purple_injector"), Immunivax.RandomOffer));
        if (stock.Count == 0) { Give(s, "nutrifruit", 5); return; }
        var add = stock[GameplayRandom.Current.Next(stock.Count)];
        add(); if (s.Day >= 15) add(); if (s.Day >= 40) add(); if (s.Day >= 75) add();
    }
    internal static void Water(ShopSession s)
    {
        bool network = WaterMerchants.HasNetwork(s);
        void Bottle(string id) => ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item(id), network ? it => WaterStock.Fill(it, GameplayRandom.Current.Next(2, 5)) : null);
        int baseCount = 1 + (s.Day >= 20 ? 1 : 0) + (s.Day >= 50 ? 1 : 0);
        for (int i = 0; i < baseCount; i++) Bottle(network ? "large_bottled_water" : "water_ration");
        for (int i = 0; i < (network ? 3 : 5); i++)
            if (Roll(33)) Bottle(network ? "large_bottled_water" : "water_ration_small");
        if (network && Roll(33)) Bottle("water_jug");
    }
    internal static void Blood(ShopSession s) => Give(s, "blood_bag", 2 + Math.Min(3, s.Day / 25));
    internal static void Upper(ShopSession s)
    {
        string[][] stock = { new[] { "tazer", "stun_gun" }, new[] { "water_filter_adv", "portable_water_purifier" },
            new[] { "energy_credit_breeder" }, new[] { "system_module_performance", "system_module_efficiancy", "system_module_quality" },
            new[] { "system_module_efficiancy", "system_module_efficiancy" }, new[] { "system_module_quality", "system_module_quality" },
            new[] { "system_module_performance", "system_module_performance" } };
        foreach (var group in stock)
        {
            if (GameplayRandom.Current.NextDouble() >= .1428) continue;
            foreach (string id in group) ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item(id), it =>
            {
                if (it.TryGet<IModuleLootRoll>(out var module)) module.Roll(GameplayRandom.Current, s.Get<RunOpening>().SkipIntro || s.Day >= 21);
            });
            return;
        }
        Give(s, "blue_blood_bag");
    }
}
