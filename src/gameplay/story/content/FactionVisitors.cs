using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Agriculture;
using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static class FactionVisitors
{
    private static readonly string[] modules = {
        "system_module_performance", "system_module_efficiancy", "system_module_quality",
        "system_module_overclock", "system_module_eco", "system_module_fineness"
    };
    private static readonly string[] charityTypes = { "food", "energy_cell", "weapon", "water", "medical" };
    private static bool Roll(double chance) => GameplayRandom.Current.NextDouble() * 100 < chance;

    internal static void Register(RegistrationPlan plan)
    {
        ShopInvestigation.Register(plan);
        CartelVisits.Register(plan);
        LouVisits.Register(plan);
        void Visit(string id, string name, string lines, int count, Action<ShopVisit> portrait, CustomerTrade trade = null,
            Action<ShopSession> stock = null, Func<ShopSession, int> wholesale = null, int revisitDays = 1, int arrivalCooldown = 0, string wanted = null,
            Func<ShopSession,long?> budget = null, bool markup = false, int budgetConversion = 50)
        {
            CustomerInterests interests = null;
            if (wanted != null)
            {
                plan.OnRegister(BuiltInFlows.Customers, (_, r) => interests = new CustomerInterests(
                    wanted.Split(' ').Select(name => r.Get(BuiltInFlows.Categories).Get(StockItem.Category(name)))));
                trade = new CustomerTrade((_,item) => interests.Accepts(item) ? TradeValue.Of(item) : null, budget,
                    budgetConversionPercent:budgetConversion, acceptsRetailMarkup:markup);
            }
            new StoryVisit("ranks/" + id, id, name, null, StoryVisit.Lines("name_" + name, "dialog_" + lines + "_", count),
                onEnd: (shop, _) => stock?.Invoke(shop), trade: trade, dismissable: true, recurring: true,
                onArrival: arrivalCooldown == 0 ? null : (shop, _) => shop.Player.Get<StoryFlags>().Set("ranks.next/" + id, shop.Day + arrivalCooldown))
                .Register(plan, portrait, (shop, visit) =>
                {
                    if (interests != null) visit.Set<ICustomerInterests>(interests);
                    if (wholesale != null) visit.Set<IWholesaleOffer>(new WholesaleOffer(wholesale(shop)));
                }, revisitDays: revisitDays);
        }
        Visit("secRequisitionOfficer", "security_requisition_officer", "sec_req_officer", 3, CustomerPortraits.Security,
            wanted: "food medical", budget: _ => 300, markup: true);
        Visit("secSurplusMerchant", "security_requisition_officer", "sec_surplus", 3, CustomerPortraits.Security,
            new CustomerTrade(), SecurityStock, _ => 15);
        Visit("revQuartermaster", "revolution_quartermaster", "rev_quartermaster", 3, CustomerPortraits.Revolution, new CustomerTrade(), shop =>
        {
            string id = Roll(25) ? "common_ore" : Roll(25) ? "scrap_metal" : "nutrifruit";
            int bonus = (int)shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Revolution).Amount / 20;
            int count = id == "nutrifruit" ? Math.Clamp(6 + bonus, 5, 15) : Math.Clamp(5 + bonus, 5, 12);
            Offer(shop, id, count);
        }, RevolutionDiscount);
        Visit("revRaider", "revolution_raider", "rev_raider", 3, CustomerPortraits.Revolution, new CustomerTrade(), RaiderStock, RevolutionDiscount);
        Visit("lower_level_rare_merchant", "rare_merchant", "rare_merchant", 3, CustomerPortraits.Citizen, new CustomerTrade(), shop =>
        {
            Offer(shop, "energy_credit_breeder");
            foreach (var id in modules) Offer(shop, id, module: true);
            foreach (var id in new[] { "advanced_flux_agent", "neuroactive_perfume", "module_extractor_advanced", "turbo_booster_adv" })
                if (Roll(33)) Offer(shop, id);
        });
        Visit("rareLowerLevelChemist", "pharmacist", "rare_chemist", 3, CustomerPortraits.Scientist,
            stock: shop =>
        {
            string id = Roll(25) ? "dream_dust" : Roll(25) ? "pink_injector" : Roll(25) ? "black_injector" : "fanta_pill";
            int count = id switch { "black_injector" => 1, "pink_injector" => 2, _ => 4 };
            Offer(shop, id, count + (id != "black_injector" && Roll(75) ? 1 : 0) + (Roll(50) ? 1 : 0));
        }, wholesale: _ => 25, wanted: "chemical_supplies", budget: _ => 75, budgetConversion:125);
        Visit("upperLowerVisitor", "upper_level_visitor", "upper_lower_visitor", 3, CustomerPortraits.Upper,
            wanted: "substance", budget: shop => GameplayRandom.Current.Next(250, 301) + shop.Day * 2L, markup: true);
        Visit("upperLowerVisitorLuxury", "upper_level_visitor", "upper_lower_visitor_luxury", 2, CustomerPortraits.Upper,
            wanted: "luxury_item", budget: shop => GameplayRandom.Current.Next(250, 301) + shop.Day * 2L, markup: true);
        Visit("revolutionaryBuyer", "revolutionary_fighter", "rev_buyer", 3, CustomerPortraits.Revolution,
            wanted: "weapon munition ammunition medical", budget: shop => GameplayRandom.Current.Next(150, 201) + shop.Day * 2L, markup: true);
        Visit("foodThief", "food_thief", "food_thief", 2, CustomerPortraits.BlackMarket, new CustomerTrade(), FoodTheftStock,
            _ => GameplayRandom.Current.Next(15, 21), 2);
        Visit("pettyThief", "petty_thief", "petty_thief", 2, CustomerPortraits.BlackMarket, new CustomerTrade(), PettyTheftStock, _ => 10, 2);
        Visit("ulDiscerningShopper", "upper_level_visitor", "upper_lower_visitor_luxury", 2, CustomerPortraits.Upper,
            arrivalCooldown: 5, wanted: "luxury_item", budget: shop => 750L + GameplayRandom.Current.Next(251) + shop.Day, markup: true);
        Visit("upperLevelCharity", "upper_level_volunteer", "upper_charity", 2, CustomerPortraits.Upper, null, shop =>
        {
            foreach (var category in charityTypes)
                if (Shortage(shop, category)) Donate(shop, category);
        }, revisitDays: 5);
    }

    internal static void Generate(ShopSession shop, GenerateShopCustomers day)
    {
        var rep = shop.Player.Get<PlayerReputation>();
        bool Ready(string id) => shop.Day >= shop.Player.Get<StoryFlags>().Get<int>("ranks.next/" + id);
        void Add(string id)
        {
            var key = OpeningSchedule.Customer(id);
            if (!day.Contains(key)) day.Enqueue(new ShopVisit(key));
        }
        shop.Get<ShopInvestigation>().ScheduleInspection(shop, day);
        if (shop.Get<ShopInvestigation>().Evidence >= 100) Add("securityOfficer");
        void First(string id) => day.Enqueue(new ShopVisit(OpeningSchedule.Customer(id)), next: true);
        if (shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.MobLeaderSummons)) First("morningMobLeader");
        if (shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ArrestSummons)) First("morningSecLeader");
        if (shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RevolutionHitOrdered)) LouVisits.BeginEnding(shop, "bombed");
        if (shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CartelAccess) && shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.CartelRetirementSummons)) First("cartelRetired");
        int weekday = day.Day % 7;
        if (weekday == 3 && shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SurplusMerchantVisits)) Add("secSurplusMerchant");
        if (weekday == 4 && day.Day > 7 && shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RequisitionVisits)) Add("secRequisitionOfficer");
        if (weekday is 1 or 5 && shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RareMerchantVisits))
        {
            if (Roll(50)) Add("lower_level_rare_merchant");
            else if (Roll(25)) Add("lower_level_gunsmith");
            else if (Roll(25)) Add("rareLowerLevelChemist");
        }
        if (shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ThiefVisits))
        {
            if (weekday == 1) Add("thief");
            if (Roll(20)) Add("pettyThief");
        }
        int upperGuestChance = shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.UpperGuestChance);
        if (upperGuestChance > 0 && Roll(upperGuestChance))
            shop.Get<RegularVisitors>().TryDrawUpper(day);
        if ((shop.Get<RunOpening>().SkipIntro || day.Day > 13) && Ready("ulDiscerningShopper") && shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.LuxuryShopperVisits) &&
            shop.GetGrid(ShopArea.DisplayCase).Placed.Any(p => p.Item.Categories.Contains(StockItem.Category("luxury_item"))) &&
            Roll(1 + (int)rep.ForFaction(FactionRanks.Upper).Amount / 5)) Add("ulDiscerningShopper");
        if (shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.CharityVisits) && charityTypes.Any(id => Shortage(shop, id)))
            day.TryEnqueueRegular(new ShopVisit(OpeningSchedule.Customer("upperLevelCharity")));
        if (weekday == 0 && shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.QuartermasterVisits)) Add("revQuartermaster");
        if (weekday == 5 && shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RaiderVisits)) Add("revRaider");
    }

    private static bool Shortage(ShopSession shop, string category) => shop.GetMarketPrices()?.CategoryPricePercent(StockItem.Category(category)) >= 66;
    private static int RevolutionDiscount(ShopSession shop) => Math.Clamp(20 + ((int)shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Revolution).Amount - 40) / 4, 0, 100);
    private static void Donate(ShopSession shop, string category)
    {
        void Give(string id, Action<IGameItem> init = null) => shop.GiveCounterItem(StockItem.Item(id), ShopArea.FrontCounter, prepare: init);
        switch (category)
        {
            case "food": Give("galaxy_blend"); Give("galaxy_blend"); break;
            case "energy_cell": Give("energy_credit", i => i.Get<IItemPower>().TrySupply(57)); Give("energy_credit", i => i.Get<IItemPower>().TrySupply(74)); break;
            case "weapon": Give("tazer"); break;
            case "water": Give("large_bottled_water"); Give("large_bottled_water"); break;
            case "medical": Give("phagimycin_pill"); Give("hemostatic_bandage_item"); break;
        }
    }
    private static void Offer(ShopSession shop, string id, int count = 1, bool stolen = false, bool module = false)
    {
        for (int i = 0; i < count; i++)
            ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item(id), item =>
            {
                if (stolen) item.Get<IStolenGoods>().SetStolen(true);
                if (module && item.TryGet<IModuleLootRoll>(out var roll)) roll.Roll(GameplayRandom.Current, shop.Get<RunOpening>().SkipIntro || shop.Day >= 21);
            });
    }
    private static void SecurityStock(ShopSession shop)
    {
        shop.Get<FirearmLicensing>().OfferSecurityStock();
        bool reliable = shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.GuaranteedSurplusStock);
        if (reliable || Roll(15)) Offer(shop, "stun_gun");
        if (reliable || Roll(15)) Offer(shop, "tazer");
        if (reliable || Roll(50)) Offer(shop, "pink_injector");
        Offer(shop, "heavy_pistol_ammo_nl", 3); Offer(shop, "pink_injector");
    }
    private static void RaiderStock(ShopSession shop)
    {
        void Stock(string id, double chance, bool stolen = true, int count = 1)
        {
            for (int i = 0; i < count; i++) if (Roll(chance)) Offer(shop, id, stolen: stolen);
        }
        Stock("energy_credit_dis", 12); Stock("energy_credit_breeder", 6); Stock("turbo_booster_adv", 7.5); Stock("advanced_flux_agent", 7.5);
        Stock("module_extractor_advanced", 6); Stock("module_bay_expansion_kit", 9);
        foreach (var id in modules) if (Roll(22.5)) Offer(shop, id, stolen: true, module: true);
        Stock("blue_blood_bag", 22.5); Stock("common_electronic", 37.5, count: 2); Stock("printer_plastic", 22.5, false, 2);
        Stock("small_raw_meat", 22.5, count: 3); Stock("common_medical", 22.5, count: 2); Stock("toilet_paper", 22.5, false);
        Stock("toothpaste", 22.5, false); Stock("shampoo", 22.5, false); Stock("birth_control_pill", 7.5, false, 3);
        Stock("common_chemical", 45); Stock("restricted_chemical", 22.5); Stock("module_extractor", 22.5); Offer(shop, "toilet_paper");
    }
    private static void FoodTheftStock(ShopSession shop)
    {
        double rep = shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Market).Amount;
        double multiplier = rep >= 100 ? 2.5 : rep >= 80 ? 1.75 : rep >= 60 ? 1.5 : rep >= 40 ? 1.25 : 1;
        void Stock(string id, params int[] chances)
        {
            foreach (var chance in chances)
                if (chance == 100 || Roll(chance * multiplier))
                    ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item(id), item => item.Get<IStolenGoods>().SetHeat(25));
        }
        Stock("galaxy_blend", 15, 10, 8);
        Stock("processed_milk", 8, 8, 12, 10);
        Stock("processed_meat", 10, 10, 10, 10);
        Stock("nutrifruit", 10, 10, 10, 10, 20);
        Stock("processed_juice", 10, 5, 5, 5);
        Stock("nutrifruit", 100);
        shop.Get<CommissaryInventory>().RecordCommissaryBurglary();
    }
    private static void PettyTheftStock(ShopSession shop)
    {
        var ctx = CrateLoot.Context(shop);
        double rep = shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Market).Amount;
        double chance = 25 * (rep >= 100 ? 2.5 : rep >= 80 ? 1.75 : rep >= 60 ? 1.5 : rep >= 40 ? 1.25 : 1);
        void From(ResourceId table, int draws, bool guaranteed = false)
        {
            for (int i = 0; i < draws; i++)
            {
                if (!guaranteed && !Roll(chance)) continue;
                var item = shop.Catalog.Results.Get(ShopLoot.Tables)[table].Roll(ctx);
                if (item == null) continue;
                try { item.Get<IStolenGoods>().SetStolen(true); ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(item, queueWhenFull: true); }
                finally { if (!shop.FrontCounter.Owns(item)) item.Destroy(); }
            }
        }
        From(ShopLoot.PackedFood, 4); From(DumpingGroundLoot.Household, 4); From(DumpingGroundLoot.Medical, 2);
        if (shop.Offers(static access => access.Wine.Value))
            for (int i = 0; i < 3; i++) if (Roll(chance)) Offer(shop, "wine_yeast_red", stolen: true);
        From(ShopLoot.PackedFood, 1, true);
    }
}
