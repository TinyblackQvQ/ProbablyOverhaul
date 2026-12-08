using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

/// <summary>Marks a visit that immediately places a replacement empty container on the counter whenever the player buys one.</summary>
public interface IEmptyBottleRestocker : IComponent { }

internal static class CustomerTrades
{

    private static readonly ResourceId Crate = ResourceId.Parse("ps::item/luxury_supply_crate");
    private static readonly ResourceId BlackInjector = ResourceId.Parse("ps::item/black_injector");
    private static readonly ResourceId Shot = OpeningSchedule.Customer("officerLunShot");
    private static readonly ResourceId Duty = OpeningSchedule.Customer("officerLunBackOnDuty");

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            w.RegisterCategory("medical"); w.RegisterCategory("narcotic"); w.RegisterCategory("treat"); w.RegisterCategory("brevage"); w.RegisterCategory("cigarette").ShowInTooltip = false;
            foreach (var key in new[] { "water_ration","weapon","armor","ammunition","luxury_item" }) w.RegisterCategory(key); w.RegisterCategory("module"); w.RegisterCategory("node");
        });
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var crate = new StockItemDefinition(Crate, "Luxury Supply Crate", ShapeGrid.Rectangle(5, 3)) { DefaultUnitValue = 300 };
            crate.AddCategory(w.Categories.Get(ResourceId.Parse("ps::category/household_good")));
            crate.AddCategory(w.Categories.Get(ResourceId.Parse("ps::category/luxury_item")));
            var sprite = new ShopSpriteReference("Items/items_container", "eleanor_box");
            crate.Extend(b => b.Add<ShopSpriteReference>(sprite));
            w.Register(crate);
        });

        // Bind category handles once from this registration batch. They include later Mods' definitions.
        plan.OnRegister(BuiltInFlows.StoryEvents, (writer, results) =>
        {
            var narcotic = results.Get(BuiltInFlows.Categories).Get(ResourceId.Parse("ps::category/narcotic"));
            writer.Register(StoryEventDefinition.Listen(ResourceId.Parse("ps::story/lun/purchases"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Player.Get<ITradeAbility>().Sold, sale =>
                {
                    if (sale.Buyer is not ShopVisit visit) return;
                    var id = visit.Customer;
                    if (!id.Equals(Shot) && !id.Equals(Duty)) return;
                    int delta = id.Equals(Duty) && sale.Item.Definition.Id.Equals(BlackInjector) ? -10 :
                        sale.Item.Categories.Contains(narcotic) ? (id.Equals(Shot) ? 1 : 2) : 0;
                    if (delta == 0) return;
                    var state = shop.Player.Get<StoryFlags>();
                    state.Set("lun.addiction", (state.Get<int?>("lun.addiction") ?? 0) + delta);
                });
            }, initiallyActive: true));
        });

        Buyer("lun/first_visit", "officerLunVisit", "Officer Lun", CustomerPortraits.Fixed("officer_lun"), "name_lun", "dialog_lun_visit_", 3, 50, new[] { "food" });
        Buyer("lun/wounded", "officerLunShot", "Officer Lun", CustomerPortraits.Fixed("officer_lun"), "name_lun", "dialog_lun_shot_", 4, 100, new[] { "medical", "narcotic" });
        Buyer("lun/back_on_duty", "officerLunBackOnDuty", "Officer Lun", CustomerPortraits.Fixed("officer_lun"), "name_lun", "dialog_lun_duty_", 6, 94, new[] { "narcotic" }, alsoAccept: BlackInjector);
        Buyer("eleanor/introduction", "eleanorIntro", "Eleanor", CustomerPortraits.Fixed("eleanor1"), "name_eleanor", "dialog_eleanor_intro_", 7, 300, new[] { "food" }, variety: true);
        Buyer("eleanor/household_goods", "eleanor2", "Eleanor", CustomerPortraits.Fixed("eleanor1"), "name_eleanor", "dialog_eleanor2_", 9, 200, new[] { "household_good" });
        new StoryVisit("eleanor/premium_water", "eleanor3", "Eleanor", null, (shop, _, cursor) =>
        {
            int line = int.Parse(cursor, CultureInfo.InvariantCulture);
            string key = line == 4 ? "dialog_eleanor3_no_family" : "dialog_eleanor3_" + (line > 4 ? line - 1 : line);
            return new DialogueLine(StoryVisit.Name("name_eleanor"), StoryVisit.Text(key),
                line == 9 ? null : (line + 1).ToString(CultureInfo.InvariantCulture));
        }, onEnd: (shop, _) =>
        {
            foreach (var id in new[] { "bottled_water_premium", "box_tampon", "neuroactive_perfume" })
                shop.OfferCounterItem(StockItem.Item(id));
        },
            trade: new CustomerTrade(), dismissable: true,
            assemble: visit => visit.Set<IWholesaleOffer>(new WholesaleOffer(50))).Register(plan, CustomerPortraits.Fixed("eleanor2"));
        Buyer("serpico/introduction", "serpico1", "Serpico", CustomerPortraits.Fixed("serpico"), "name_serpico", "dialog_serpico1_", 8, 100, new[] { "food", "treat" });
        Buyer("serpico/drinks", "serpico3", "Serpico", CustomerPortraits.Fixed("serpico"), "name_serpico", "dialog_serpico3_", 8, 120, new[] { "alcohol" });
        Buyer("serpico/food", "serpico4", "Serpico", CustomerPortraits.Fixed("serpico"), "name_serpico", "dialog_serpico4_", 6, 120, new[] { "food", "brevage", "treat" }, exclude: "alcohol");
        Buyer("opening/spacer_food", "spacerFoodStory", "Spacer", CustomerPortraits.Citizen, "name_spacer", "dialog_story_food_buyer_", 2, 61, new[] { "food" }, extraBudget: 8, budgetLine: 2);
        Buyer("opening/repairman", "lowerRepairman", "Repairman", CustomerPortraits.Engineer, "name_lower_level_repairman", "dialog_lower_repairman_", 2, 100,
            new[] { "material", "tool", "energy_cell" }, extraBudget: 25, budgetLine: 2, recurring: true);
        Buyer("opening/food_buyer", "spacerFoodI", "Spacer", CustomerPortraits.Citizen, "name_spacer", "dialog_scav_food_", 2, 80,
            new[] { "food" }, extraBudget: 25, budgetLine: 2, recurring: true);
        Buyer("opening/wanted_arthur", "wanted3", "Lower Levels Citizen", CustomerPortraits.Fixed("wanted3"), "name_lower_levels_citizen", "dialog_wanted3_", 2, 125,
            new[] { "food", "material" }, extraBudget: 25, recurring: true, assemble: WantedEncounters.Arthur);
        new StoryVisit("opening/food_seller", "food_scav_story", "Scavenger", null,
            StoryVisit.Lines("name_scavenger", "dialog_story_food_seller_", 2, (line, shop, _) =>
            {
                if (line != 2) return;
                foreach (var id in new[] { "galaxy_blend", "galaxy_blend", "cat_bar", "soda_red", "soda_red" })
                    shop.OfferCounterItem(new ResourceId("ps", "item", id));
            }), trade: new CustomerTrade(), dismissable: true).Register(plan, CustomerPortraits.Scavenger);
        Buyer("opening/spacer_variety", "spacerFoodStory2", "Spacer", CustomerPortraits.Citizen, "name_spacer", "dialog_story_food_buyer2_", 5, 75, new[] { "food", "brevage" }, variety: true, extraBudget: 25, budgetLine: 2);
        Buyer("opening/off_duty_officer", "offDutyOfficerStoryTreat", "Off-duty Officer", CustomerPortraits.OffDuty, "name_off_duty_officer", "dialog_off_duty_officer_", 4, 100,
            new[] { "treat", "cigarette" }, extraBudget: 15, budgetLine: 4);
        new StoryVisit("serpico/flight", "serpico6", "Serpico", null, StoryVisit.Lines("name_serpico", "dialog_serpico6_", 5), dismissable: true).Register(plan, CustomerPortraits.Fixed("serpico"));
        new StoryVisit("eleanor/uncle", "eleanorUncle", "Eleanor's Uncle", null,
            StoryVisit.Lines("name_eleanor_uncle", "dialog_eleanor_uncle_", 7, (line, shop, _) =>
            {
                if (line == 2) shop.OfferCounterItem(Crate, 0, item => item.Get<IStolenGoods>().SetStolen(true), nearCenter: true);
            }), trade: new CustomerTrade()).Register(plan, CustomerPortraits.Fixed("maleBM5"));

        Buyer("showcase/hungrySpacer", "hungrySpacer", "Hungry Spacer", CustomerPortraits.Citizen, "name_hungry_spacer", "dialog_hungry_spacer_", 2, 80,
            new[] { "food" }, extraBudget: 20, budgetLine: 2, recurring: true);
        Buyer("showcase/spacerChef", "spacerChef", "Spacer Cook", CustomerPortraits.Chef, "name_spacer_cook", "dialog_spacer_chef_", 3, 100,
            new[] { "food" }, extraBudget: 20, variety: true, budgetLine: 3, recurring: true);
        Buyer("showcase/expeditionSupplier", "expeditionSupplier", "Expedition Supplier", CustomerPortraits.Citizen, "name_expedition_supplier", "dialog_expedition_supplier_", 2, 145,
            new[] { "food" }, extraBudget: 50, budgetLine: 2, budgetDayDivisor: 4, recurring: true);
        Buyer("showcase/privateChef", "privateChef", "Private Chef", CustomerPortraits.Chef, "name_upper_private_chef", "dialog_upper_chef_", 3, 400,
            new[] { "food" }, extraBudget: 100, budgetDayDivisor: 1, recurring: true);
        Buyer("showcase/scrap_byer", "scrap_byer", "Scrap Buyer", CustomerPortraits.Scavenger, "name_scrap_buyer", "dialog_scrapper_", 4, 80,
            new[] { "material", "tool", "energy_cell" }, extraBudget: 40, budgetLine: 4, recurring: true);
        Buyer("showcase/maintenanceWorker", "maintenanceWorker", "Maintenance Worker", CustomerPortraits.Engineer, "name_maintenance_worker", "dialog_maintenance_", 4, 100,
            new[] { "material", "tool", "energy_cell" }, extraBudget: 25, variety: true, budgetLine: 4, recurring: true);
        Buyer("showcase/lowerInventor", "lowerInventor", "Lower Level Inventor", CustomerPortraits.ScientistFemale, "name_lower_level_inventor", "dialog_lower_inventor_", 2, 145,
            new[] { "material", "module", "node", "tool", "energy_cell" }, extraBudget: 150, budgetDayDivisor: 4, recurring: true);
        Buyer("showcase/stationEngineer", "stationEngineer", "Station Engineer", CustomerPortraits.Engineer, "name_station_engineer", "dialog_station_engineer_", 2, 750,
            new[] { "material", "module", "node", "tool", "energy_cell" }, extraBudget: 250, budgetDayDivisor: 1, recurring: true);
        Buyer("showcase/spacerHouseholdItem", "spacerHouseholdItem", "Spacer", CustomerPortraits.Citizen, "name_spacer", "dialog_spacer_household_", 2, 80,
            new[] { "household_good" }, extraBudget: 25, budgetLine: 2, recurring: true);
        Buyer("showcase/youngSpacerHousehold", "youngSpacerHousehold", "Young Spacer", CustomerPortraits.Citizen, "name_young_spacer", "dialog_young_spacer_", 2, 80,
            new[] { "household_good" }, extraBudget: 20, budgetLine: 2, recurring: true);
        Buyer("showcase/familyMother", "familyMother", "Lower Level Parent", CustomerPortraits.Scavenger, "name_lower_level_parent", "dialog_family_mother_", 3, 100,
            new[] { "household_good" }, extraBudget: 15, variety: true, budgetLine: 3, recurring: true);
        Buyer("showcase/citizenHousehold", "citizenHousehold", "Citizen", CustomerPortraits.Citizen, "name_citizen", "dialog_citizen_household_", 1, 145,
            new[] { "household_good" }, extraBudget: 50, budgetDayDivisor: 4, recurring: true);
        Buyer("showcase/upperMaid", "upperMaid", "Upper Level Servant", CustomerPortraits.Citizen, "name_upper_level_servant", "dialog_upper_maid_", 2, 500,
            new[] { "household_good" }, extraBudget: 150, budgetDayDivisor: 1, recurring: true);

        Buyer("regular/food_variety","spacerFoodVariety","Spacer",CustomerPortraits.Citizen,"name_spacer","dialog_spacer_food_variety_",3,100,
            new[] { "food" },variety:true,extraBudget:20,budgetLine:2,recurring:true,budgetPerDay:2);
        Buyer("regular/household_variety","spacerAmenityVariety","Spacer",CustomerPortraits.Citizen,"name_spacer","dialog_spacer_amenity_",3,50,
            new[] { "household_good" },variety:true,extraBudget:35,budgetLine:2,recurring:true,budgetPerDay:2);
        Buyer("regular/mercenary","mercenaryBuyer","Mercenary",CustomerPortraits.Mercenary,"name_mercenary","dialog_merc_buyer_",3,300,
            new[] { "weapon","armor","ammunition" },exclude:"luxury_item",recurring:true,budgetPerDay:2);

        ItemCategoryDefinition waterRation = null;
        plan.OnRegister(BuiltInFlows.Customers, (_, results) =>
            waterRation = results.Get(BuiltInFlows.Categories).Get(StockItem.Category("water_ration")));

        void WaterBuyer(string id, string speaker, string prefix, int count, int budget, int spread, int divisor,
            int minimumBand, int maximumBand, bool ration, params string[] stock)
        {
            var premium = StockItem.Item("bottled_water_premium");
            Buyer("showcase/" + id, id, speaker, id == "waterStockpiler" ? CustomerPortraits.Upper : CustomerPortraits.Citizen,
                speaker, prefix, count, budget, ration ? new[] { "water", "water_ration" } : new[] { "water" },
                extraBudget: spread, budgetLine: count, budgetDayDivisor: divisor, recurring: true,
                acceptsItem: item =>
                {
                    if (ration && item.Categories.Contains(waterRation)) return true;
                    if (!ration && item.Definition.Id.Equals(premium)) return true;
                    if (!Chemistry.WaterQualityLabel.TryGetDisplayPurity(item, out int purity)) return false;
                    int band = WaterTestStrip.Band(purity);
                    return band >= minimumBand && band <= maximumBand;
                }, stock: stock);
        }
        WaterBuyer("thirstySpacer","name_thirsty_spacer","dialog_thirsty_spacer_",3,90,20,0,1,3,true,"small_bottled_water","bottled_water");
        WaterBuyer("scavWaterShopper","name_scav","dialog_hydration_seeker_",2,120,30,0,0,2,true,"small_bottled_water","bottled_water");
        WaterBuyer("waterSpace2","name_spacer","dialog_water_shopper_",3,145,50,4,1,2,true,"small_bottled_water","bottled_water","large_bottled_water");
        WaterBuyer("waterStockpiler","name_water_stockpiler","dialog_water_stockpiler_",4,500,100,1,0,1,false,"water_jug","large_bottled_water");

        var restockWaterBuyers = new HashSet<string>(StringComparer.Ordinal)
        {
            "panicBuyer", "corporateBuyer", "generic_water_buyer", "scavWaterMinor",
            "waterScavenger", "thirstySpacer", "scavWaterShopper", "waterSpace2", "waterStockpiler"
        };
        plan.OnRegister(BuiltInFlows.Customers, writer => writer.OnShopCreated(shop =>
            shop.TradeCompleted.Subscribe(trade =>
            {
                if (trade.Direction != TradeDirection.PlayerBuys || trade.Visit == null) return;
                if (!restockWaterBuyers.Contains(trade.Visit.Customer.Id) && !trade.Visit.TryGet<IEmptyBottleRestocker>(out _)) return;
                if (trade.Item.TryGet<Chemistry.ILiquidContainer>(out var lc) && lc.Contents.Volume == 0)
                    shop.OfferCounterItem(trade.Item.Definition.Id);
            })));

        void Buyer(string id, string customer, string name, Action<ShopVisit> portrait, string speaker, string lines, int count, long budget, string[] accepts,
            bool variety = false, ResourceId? alsoAccept = null, string exclude = null, int extraBudget = 0, int budgetLine = 0,
            bool recurring = false, Action<ShopVisit> assemble = null, int budgetDayDivisor = 0, Func<IGameItem, bool> acceptsItem = null, string[] stock = null, int budgetPerDay = 0)
        {
            // Capture immutable category handles when the customer flow runs, after all category contributions.
            CustomerInterests interests = null;
            plan.OnRegister(BuiltInFlows.Customers, (_, results) =>
            {
                var catalog = results.Get(BuiltInFlows.Categories);
                var categories = accepts.Select(key => catalog.Get(new ResourceId("ps", "category", key)));
                var excluded = exclude == null ? null : new[] { catalog.Get(new ResourceId("ps", "category", exclude)) };
                var items = alsoAccept.HasValue && results.Get(BuiltInFlows.Items).TryGet(alsoAccept.Value, out var extra) ? new[] { extra } : null;
                interests = new CustomerInterests(categories, excluded, items);
            });
            var terms = new CustomerTrade((_, item) => interests.Accepts(item) && (acceptsItem == null || acceptsItem(item)) ? Trading.TradeValue.Of(item) : (long?)null,
                shop => budget + (extraBudget == 0 ? 0 : GameplayRandom.Current.Next(extraBudget + 1)) +
                    (budgetDayDivisor == 0 ? 0 : shop.Day / budgetDayDivisor) + (long)budgetPerDay * shop.Day, variety, acceptsRetailMarkup: true);
            var who = StoryVisit.Name(speaker);
            new StoryVisit(id, customer, name, null, (shop, _, key) =>
            {
                int n = int.Parse(key, CultureInfo.InvariantCulture);
                var text = n == budgetLine ? StoryVisit.Text(lines + key, shop.CustomerBudget) : StoryVisit.Text(lines + key);
                return new DialogueLine(who, text, n < count ? (n + 1).ToString(CultureInfo.InvariantCulture) : null, n == count && stock != null ? () =>
                {
                    foreach (var product in stock) shop.OfferCounterItem(StockItem.Item(product));
                } : null);
            }, trade: terms, dismissable: true, recurring: recurring, assemble: visit =>
            {
                visit.Set<ICustomerInterests>(interests);
                assemble?.Invoke(visit);
            }).Register(plan, portrait);
        }
    }
}
