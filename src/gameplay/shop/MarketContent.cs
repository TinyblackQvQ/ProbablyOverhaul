using ProbablyOverhaul.Players;
using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal static class MarketContent
{
    internal static readonly ResourceId Crackdown = new("ps", "market_event", "crackdown");
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Customers, writer =>
            writer.Edit(writer.Shop.SupplierMarketAdjustment).RegAfter(static (ref FunctionCall<SupplierQuote, decimal> call) =>
            {
                var quote = call.Arguments;
                call.Result += quote.Shop.GetMarketPrices()?.PricePercent(quote.Item, quote.Explain) ?? 0;
            }));
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer =>
            writer.Edit(writer.Shop.OpenTransit).RegBefore(static (ref FunctionCall<ShopSession, bool> call) =>
            {
                if (call.Arguments.GetMarketEvents()?.TransitClosed == true) call.Return(false);
            }));
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer =>
            writer.Edit(writer.Shop.EnterDestination).RegBefore(static (ref FunctionCall<(ShopSession Shop, OutsideDestinationDefinition Destination), bool> call) =>
            {
                var (shop, destination) = call.Arguments;
                if (shop.GetOutingEvents()?.ActiveOutings(shop, destination.Id).Any(e => e.ClosesDestination) == true) call.Return(false);
            }));
        plan.OnRegister(BuiltInFlows.MarketEvents, writer => writer.OnShopCreated(shop =>
            shop.Events.Subscribe<OpeningMarketDay>(day => shop.Get<ShopCalendar>().LearnMarketDates(day.Events))));
        plan.OnRegister(BuiltInFlows.MarketEvents, writer => writer.OnShopCreated(shop =>
            shop.Get<ShopVisitQueue>().GeneratingMarketVisitors += static (s, queue) => s.GetMarketEvents()?.GenerateVisitors(s, queue)));
        WorldMarketCalendar.RegisterWorld(plan);
        MarketVisitors.Register(plan);
        MarketTradeGuests.Register(plan);
        Story.Content.BarterGuests.Register(plan);
        MarketOrders.Register(plan);
        plan.OnRegister(BuiltInFlows.MarketEvents, (writer, results) =>
        {
            var categories = results.Get(BuiltInFlows.Categories);
            MarketEventDefinition Add(string id, int duration, int weight, int cooldown, bool cosmetic,
                params (string Category, int Percent)[] modifiers)
            {
                var rates = Array.ConvertAll(modifiers, rate => (Category: categories.TryGet(new ResourceId("ps","category",rate.Category),out var category) ? category : null,rate.Percent));
                int Percent(IGameItem item)
                {
                    int sum = 0;
                    foreach (var rate in rates) if (rate.Category != null && item.Categories.Contains(rate.Category)) sum += rate.Percent;
                    return sum;
                }
                var resource = new ResourceId("ps", "market_event", id);
                var definition = new MarketEventDefinition(resource, writer.Texts.Bind(resource, "title"),
                    writer.Texts.Bind(resource, "description"), duration, weight, cooldown, cosmetic)
                {
                    StartsLockdown = id == "sec_martial_law",
                    BlockedDuringLockdown = id is "ll_riot" or "ll_worker_strike" or "bm_gang_war" or "rev_mobilization" or "rev_raid_upper_level" or "raid_security",
                    NewsTitle = writer.Texts.Bind(resource, "news_title"),
                    CalendarPriceChanges = Array.AsReadOnly(rates)
                };
                writer.Register(definition);
                if (rates.Length != 0) writer.ReplaceMain(definition.PricePercent, Percent);
                writer.ReplaceMain(definition.CategoryPricePercent, category =>
                {
                    foreach (var rate in rates) if (rate.Category?.Id.Equals(category) == true) return rate.Percent;
                    return 0;
                });
                int total = 0;
                foreach (var modifier in modifiers) total += modifier.Percent;
                definition.PriceDirection = Math.Sign(total);
                return definition;
            }
            static Action<ShopSession,GenerateShopCustomers> Single(string id)
            {
                var customer = new ResourceId("ps", "customer", id);
                return (_, queue) => queue.Enqueue(new ShopVisit(customer));
            }
            static void Queue(GenerateShopCustomers queue, string id) => queue.Enqueue(new ShopVisit(new ResourceId("ps","customer",id)));
            static bool Chance(int percent) => Gameplay.GameplayRandom.Current.Next(100) < percent;
            Add("louAdmiralAssassinated", 1, 8, 0, true).DrawRandomly = false;
            Add("louWarehouseShootout", 1, 8, 0, true).DrawRandomly = false;
            Add("ll_riot", 1, 10, 8, false, ("food", 30), ("weapon", 50), ("ammunition", 50)).DefineOperation(writer, FactionRanks.Lower, (a, day) => a.Unrest >= 85, a => a.Change(unrest: -40, revolution: 10),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.LowerMarketIntelligence));
            Add("ll_worker_strike", 3, 10, 5, false, ("water", 40), ("water_ration", 40), ("food", 40)).DefineOperation(writer, FactionRanks.Lower, (a, day) => a.Unrest >= 50, a => a.Change(unrest: 20, revolution: 5),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.LowerMarketIntelligence));
            Add("bm_gang_war", 3, 10, 10, false, ("medical", 50)).DefineOperation(writer, FactionRanks.Market, (a, day) => day > 9 && a.Market >= 85, a => a.Change(unrest: 20, upper: 15, market: -50),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.BlackMarketIntelligence));
            Add("bm_illegal_weapon_shipment", 2, 10, 8, false, ("weapon", -35), ("ammunition", -35)).DefineOperation(writer, FactionRanks.Market, (a, day) => day > 9, a => a.Change(unrest: 10, market: 20),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.BlackMarketIntelligence));
            Add("sec_increase_patrols", 4, 10, 6, false).DefineOperation(writer, FactionRanks.Security, (a, day) => day > 5 && a.Security >= 20 && (a.Revolution >= 33 || a.Unrest >= 33 || a.Market >= 33), a => a.Change(unrest: -40, market: -15, security: -20, revolution: -15),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SecurityMarketIntelligence));
            var crackdown = Add("crackdown", 2, 10, 3, false);
            crackdown.ClosesTransit = true;
            writer.ReplaceMain(crackdown.GenerateVisitors, (_,day) => RoutineInspection.Schedule(day));
            crackdown.DefineOperation(writer, FactionRanks.Security, (a, day) => day > 5 && a.Security >= 20 && a.Market >= 40, a => a.Change(unrest: -20, market: -40, security: -20),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SecurityMarketIntelligence));
            Add("sec_raid_black_market", 2, 10, 5, false, ("narcotic", 50), ("weapon", 40), ("ammunition", 40)).DefineOperation(writer, FactionRanks.Security, (a, day) => day > 5 && a.Security >= 15 && a.Market >= 40, a => a.Change(unrest: -10, market: -40, security: -15),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SecurityMarketIntelligence));
            Add("sec_raid_revolution", 1, 10, 8, false).DefineOperation(writer, FactionRanks.Security, (a, day) => day > 5 && a.Security >= 15 && a.Revolution >= 40, a => a.Change(security: -20, revolution: -40),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SecurityMarketIntelligence));
            Add("sec_martial_law", 3, 10, 10, false).DefineOperation(writer, FactionRanks.Security, (a, day) => day > 5 && a.Security >= 50 && (a.Revolution >= 65 || a.Unrest >= 65 || a.Market >= 65), a => a.Change(unrest: -50, market: -50, security: -50, revolution: -50),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SecurityMarketIntelligence));
            Add("sec_budget_increase", 1, 10, 10, false).DefineOperation(writer, FactionRanks.Security, (a, day) => day > 5 && a.Security <= 5, a => a.Change(security: 50),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SecurityMarketIntelligence));
            Add("ul_medical_aid", 2, 10, 5, false, ("medical", -25), ("food", -10)).DefineOperation(writer, FactionRanks.Upper, (a, day) => a.Upper >= 50 && a.Unrest >= 50, a => a.Change(unrest: -20, upper: -25, revolution: -10),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.UpperMarketIntelligence));
            Add("ul_household_relief", 2, 10, 0, false, ("household_good", -40)).DefineOperation(writer, FactionRanks.Upper, (a, day) => a.Upper >= 50 && a.Unrest <= 35, a => a.Change(unrest: -15, upper: -20),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.UpperMarketIntelligence));
            Add("rev_mobilization_secret", 3, 10, 2, false, ("weapon", 25), ("ammunition", 25)).DefineOperation(writer, FactionRanks.Revolution, (a, day) => day > 7 && a.Revolution <= 25, a => a.Change(revolution: 15),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RevolutionMarketIntelligence));
            Add("rev_mobilization", 2, 10, 12, false, ("weapon", 40), ("ammunition", 40), ("medical", 40), ("armor", 40)).DefineOperation(writer, FactionRanks.Revolution, (a, day) => day > 7 && a.Revolution >= 50, a => a.Change(revolution: 40),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RevolutionMarketIntelligence));
            Add("rev_raid_upper_level", 1, 10, 5, false, ("household_good", -30)).DefineOperation(writer, FactionRanks.Revolution, (a, day) => day > 7 && a.Revolution >= 15, a => a.Change(upper: -50, revolution: 15),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RevolutionMarketIntelligence));
            Add("raid_security", 1, 10, 5, false, ("medical", 75)).DefineOperation(writer, FactionRanks.Revolution, (a, day) => day > 7 && a.Revolution >= 25, a => a.Change(unrest: 15, security: -35, revolution: -25),
                    player => player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RevolutionMarketIntelligence));
            var meteor = Add("meteor_shower", 3, 7, 0, false, ("material", 50));
            meteor.DrawRandomly = false;
            writer.ReplaceMain(meteor.GenerateVisitors, Single("foreman"));
            meteor.OfferedOrders = Array.AsReadOnly(new[] { new ResourceId("ps", "shop_order", "meteor_ll"), new ResourceId("ps", "shop_order", "meteor_ul") });
            var evidence = Add("evidence_locker_break_in", 1, 6, 0, false);
            evidence.DrawRandomly = false;
            writer.ReplaceMain(evidence.StartsOnDay, (day, skipIntro) => day == 7 && !skipIntro);
            writer.ReplaceMain(evidence.GenerateVisitors, Single("evidence_seller"));
            evidence.OfferedOrders = Array.AsReadOnly(new[] { new ResourceId("ps", "shop_order", "sec_evidence"), new ResourceId("ps", "shop_order", "bm_evidence") });
            Add("nutrifruitHarvest", 3, 15, 3, false, ("food", -20)).DrawRandomly = false;
            var harvest = Add("badNutrifruitHarvest", 3, 15, 3, false, ("food", 50));
            harvest.OfferedOrders = Array.AsReadOnly(new[] { new ResourceId("ps","shop_order","ll_soup_kitchen") });
            writer.ReplaceMain(harvest.GenerateVisitors, Single("foodBuyer"));
            var seeds = Add("seedShortage", 2, 15, 3, false, ("food", 33), ("seed", 50));
            writer.ReplaceMain(seeds.GenerateVisitors, Single("farmerSeedBuyer"));
            writer.ReplaceMain(seeds.RetiresWhen, shop => shop.Player.Get<Story.StoryFlags>().Get<int>("eleanor.driveChoice") == 2 &&
                shop.Day > shop.Player.Get<Story.StoryFlags>().Get<int>("eleanor.choiceDay"));
            var shortage = Add("medicalSuppliesShortage", 2, 15, 3, false, ("medical", 50));
            shortage.OfferedOrders = Array.AsReadOnly(new[] { new ResourceId("ps","shop_order","medshortage_ll"), new ResourceId("ps","shop_order","medshortage_ul"), new ResourceId("ps","shop_order","medshortage_bm") });
            writer.ReplaceMain(shortage.GenerateVisitors, Single("pharmacist"));
            writer.ReplaceMain(Add("water_treatment_breakdown", 3, 15, 3, false, ("water", 50), ("water_ration", 50), ("brevage", 45), ("water_purification_supply", 40)).GenerateVisitors, (_, q) => Queue(q, Chance(50) ? "panicBuyer" : "corporateBuyer"));
            writer.ReplaceMain(Add("scheduled_treatment_maintenance", 2, 15, 3, false, ("water", 35), ("water_ration", 35), ("brevage", 30), ("water_purification_supply", 25)).GenerateVisitors, Single("generic_water_buyer"));
            writer.ReplaceMain(Add("miner_return_ice_asteroid", 2, 15, 3, false, ("water", -25), ("water_ration", -25), ("brevage", -20), ("water_purification_supply", -15)).GenerateVisitors, Single("iceMiner"));
            writer.ReplaceMain(Add("lower_level_mob_justice", 1, 8, 10, false, ("weapon", 33), ("ammunition", 33), ("armor", 33)).GenerateVisitors, Single("lynching_citizen"));
            writer.ReplaceMain(Add("storeroom_excavated", 1, 15, 3, false, ("household_good", -20)).GenerateVisitors, Single("scavengerHousehold"));
            writer.ReplaceMain(Add("miningExpeditionReturn", 1, 15, 3, false, ("material", -25)).GenerateVisitors, Single("miner"));
            var construction = Add("construction_project", 3, 15, 3, false, ("material", 30));
            construction.OfferedOrders = Array.AsReadOnly(new[] { new ResourceId("ps","shop_order","ll_construction"), new ResourceId("ps","shop_order","bm_construction") });
            writer.ReplaceMain(construction.GenerateVisitors, Single("foreman"));
            writer.ReplaceMain(Add("powerShortage", 2, 7, 3, false, ("energy_cell", 66)).GenerateVisitors, Single("lowerLevelCitizenPowerBuying"));
            writer.ReplaceMain(Add("powerPlantMaintenance", 1, 10, 3, false, ("energy_cell", 33)).GenerateVisitors, Single("lowerLevelCitizenMaintenanceBuying"));
            var blackout = Add("stationWideBlackout", 2, 4, 3, false, ("energy_cell", 50), ("weapon", 25), ("ammunition", 25));
            blackout.InterruptsGridPower = true;
            writer.ReplaceMain(blackout.GenerateVisitors, (_, q) =>
            {
                Queue(q,"upperLevelCitizenPowerBuying");
                if (Chance(25)) Queue(q,"panickedShopkeeperWeaponBuyer");
            });
            writer.ReplaceMain(Add("cruiseShipDocked", 2, 10, 3, false).GenerateVisitors, (_, q) =>
                Queue(q, Chance(33) ? "cluelessTouristBuyer" : Chance(33) ? "touristWeaponSouvenirBuyer" : "touristJunkSouvenirBuyer"));
            writer.ReplaceMain(Add("oxymoreWave", 2, 6, 5, false, ("medical", 25)).GenerateVisitors, (_, q) =>
            {
                if (Chance(33)) Queue(q,"clinicVolunteer");
                else if (Chance(33)) Queue(q,"desperateAddict");
            });
            Add("ScheduledEletricalMaintenance", 1, 10, 0, true);
            Add("NutrifruitGrow", 1, 10, 0, true);
            Add("PeatContent", 1, 10, 0, true);
            Add("RecyclingAwarenessCampaign", 1, 10, 0, true);
            Add("ArtistShowcase", 1, 10, 0, true);
            Add("MaintenanceCrewStrike", 1, 10, 0, true);
            Add("TechDemoDay", 1, 10, 0, true);
            Add("NewTransitLine", 1, 10, 0, true);
            Add("WaterFountainUnveiled", 1, 10, 0, true);
            Add("CommunityGardenExpansion", 1, 10, 0, true);
            Add("ArtContestHeld", 1, 10, 0, true);
            Add("CulturalCelebration", 1, 10, 0, true);
            Add("RoutineSpacewalkTraining", 1, 10, 0, true);
        });
    }
}
