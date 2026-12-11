using System;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal static class MarketTradeGuests
{
    private static readonly string[] kinds = { "food", "medical", "substance", "material", "weapon", "armor" };
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.Customers,w =>
        {
            foreach (string key in new[] { "hospitalAdmin", "merchant", "shadyMerchant", "street_dealer", "wanted4Normal" })
                if (w.Shop.TryGetCustomer(OpeningSchedule.Customer(key),out var customer))
                    customer.Extend(visit => visit.Set<ICustomerSaleInspection>(CustomerChemicalInspection.Instance));
        });
        plan.OnRegister(BuiltInFlows.Customers, (w, results) =>
        {
            var categories = results.Get(BuiltInFlows.Categories);
            ItemCategoryDefinition[] Categories(string ids) => ids.Length == 0 ? Array.Empty<ItemCategoryDefinition>() :
                ids.Split(' ').Select(key => categories.Get(StockItem.Category(key))).ToArray();
            void Add(string key, Action<ShopVisit> portrait, string wanted, int low, int high, int dayDivisor,
                int[] variants, bool variety = false, string excluded = "", int narcoticGrade = 0,
                bool surplus = false, int scannerChance = 0, Action<ShopSession> stock = null, int dailyBonus = 0,
                int minDiscount = 0, int maxDiscount = 0, Func<ShopVisit, IGameItem, long?> customBid = null, int conversion = 50,
                int revisitDays = 1, int[] severeVariants = null)
            {
                var id = OpeningSchedule.Customer(key);
                var interests = new CustomerInterests(Categories(wanted), Categories(excluded));
                var speaker = w.Texts.Bind(id, "name");
                var def = CustomerDefinition.Invited(id, key, _ => { });
                def.RevisitDays = revisitDays;
                var bid = customBid ?? ((_,it) => interests.Accepts(it) ? TradeValue.Of(it) : (long?)null);
                int lowestGrade = narcoticGrade > 0 ? narcoticGrade : 4;
                long? Offer(ShopVisit visit, IGameItem item)
                {
                    if (item.TryGet<IFinishedChemical>(out var product))
                    {
                        if (product.EffectiveGrade > lowestGrade) return null;
                        if (narcoticGrade > 0) return TradeValue.Of(item);
                    }
                    return bid(visit, item);
                }
                def.Trade = new CustomerTrade(Offer,
                    s => high == 0 ? null : high < 0 ? 0L : GameplayRandom.Current.Next(low, high + 1) + (dayDivisor == 0 ? 0 : s.Day / dayDivisor) + dailyBonus * (long)s.Day,
                    variety, conversion, acceptsRetailMarkup: key is not ("merchant" or "shadyMerchant"));
                CustomerReception.Configure(def);
                def.LocalizedName = speaker;
                def.Extend(portrait);
                def.Extend((shop, visit) =>
                {
                    if (key == "merchant") visit.Data["purchaseDiscount"] = shop.Difficulty?.MerchantPurchaseDiscount ?? 15;
                    else if (key == "shadyMerchant") visit.Data["contrabandMarkup"] = shop.Difficulty?.ContrabandMarkupMultiplier ?? 1m;
                    visit.Set<ICustomerInterests>(interests);
                    visit.Set<ITradeConversation>(new TradeReplies(visit, speaker, stock != null || surplus, wanted.Length != 0));
                    var strong = (bool?)visit.Data["severe"] == true;
                    if (surplus) visit.Set<IWholesaleOffer>(new WholesaleOffer(strong ? 20 : 15));
                    else if (maxDiscount > 0)
                    {
                        visit.Data["discount"] ??= GameplayRandom.Current.Next(minDiscount, maxDiscount + 1);
                        visit.Set<IWholesaleOffer>(new WholesaleOffer((int)visit.Data["discount"]));
                    }
                    var script = strong && severeVariants != null ? severeVariants : variants;
                    var fields = new string[script.Length];
                    for (int i = 0; i < fields.Length; i++)
                    {
                        if (script[i] == 0) continue; // REV13 can advance a silent line before delivering stock.
                        string field = "line_" + (i + 1);
                        if (script[i] > 1)
                        {
                            visit.Data[field] ??= GameplayRandom.Current.Next(1, script[i] + 1);
                            field += "_" + visit.Data[field];
                        }
                        else if (strong) field += "_severe";
                        else if (scannerChance != 0 && i == script.Length - 1)
                        {
                            visit.Data["scanner"] ??= GameplayRandom.Current.Next(100) < scannerChance;
                            if ((bool)visit.Data["scanner"])
                            {
                                field += "_scanner";
                                visit.Set<ICustomerSaleInspection>(CustomerChemicalInspection.Instance);
                            }
                        }
                        fields[i] = field;
                    }
                    visit.Set<IConversation>(new Conversation("0", cursor =>
                    {
                        int i = int.Parse(cursor);
                        bool last = i == fields.Length - 1;
                        long? argument = key == "merchant" && i == 3 ? (int)visit.Data["purchaseDiscount"] : visit.Budget;
                        return new DialogueLine(speaker, fields[i] == null ? string.Empty : w.Texts.Bind(id, fields[i]).Format(argument),
                            last ? null : (i + 1).ToString(), last && surplus ? () => SurplusStock(shop, key, strong) : last && stock != null ? () => stock(shop) : null);
                    }, true));
                });
                w.Register(def);
                if (key == "merchant")
                    w.ReplaceMain(def.BidAdjustmentPercent, (visit, _) => -(int)visit.Data["purchaseDiscount"]);
                else if (key == "shadyMerchant")
                    w.ReplaceMain(def.BidAdjustmentPercent, (visit, item) => -TradeRestrictions.ContrabandMarkup(item.HeldRestriction(), visit.Data.Value<decimal?>("contrabandMarkup") ?? 1m) / 2);
            }
            foreach (string type in new[] { "Food","Material","Med","Household" })
                foreach (bool thief in new[] { false,true })
                    Add((thief ? "thiefGeneric" : "scavGeneric") + type + "Seller",
                        thief ? CustomerPortraits.BlackMarket : CustomerPortraits.Scavenger, "", 0,0,0, thief ? new[]{1,1} : new[] {10,10},
                        stock: s => SupplierSign.Stock(s,type,thief), minDiscount:15, maxDiscount: thief ? 15 : 25, revisitDays: thief ? 2 : 1);
            Add("merchant", CustomerPortraits.Fixed("merchant"), "", 200, 300, 0, new[] { 1, 1, 1, 1, 1, 1 }, dailyBonus: 3, revisitDays: 3,
                customBid: (_, it) => it.TryGet<IContraband>(out var c) && c.Level > 0 ? null : TradeValue.Of(it));
            Add("shadyMerchant", CustomerPortraits.Fixed("shadyMerchant"), "access_card contraband", 250, 300, 0, new[] { 1, 1, 1, 1, 1 }, dailyBonus: 3);
            Add("spacerFood", CustomerPortraits.Scavenger, "food", 35, 50, 0, new[] { 1, 1 }, dailyBonus: 2);
            Add("foodBankBuyer", CustomerPortraits.Citizen, "food", 150, 200, 0, new[] { 1, 1, 1, 1 }, dailyBonus: 2, revisitDays: 6,
                customBid: (_, it) => it.Categories.Contains(StockItem.Category("food")) ? TradeValue.Of(it) / 2 : null);
            Add("junker", CustomerPortraits.Scavenger, "substance", 50, 75, 1, new[] { 1, 1, 1 }, stock: RegularGuestStock.Junk, minDiscount: 15, maxDiscount: 15);
            Add("scavCrate", CustomerPortraits.Scavenger, "", 0, 0, 0, new[] { 5, 5 }, stock: RegularGuestStock.FoodCrate, minDiscount: 15, maxDiscount: 20);
            Add("scavInspectable", CustomerPortraits.Scavenger, "", 0, 0, 0, new[] { 5, 5 }, stock: RegularGuestStock.Marked, minDiscount: 10, maxDiscount: 20, revisitDays: 3);
            Add("waterSeller", CustomerPortraits.Fixed("merchant"), "", 0, 0, 0, new[] { 1, 1 }, stock: RegularGuestStock.Water, minDiscount: 15, maxDiscount: 20);
            Add("scavBlood", CustomerPortraits.Scavenger, "food water water_ration", 0, -1, 0, new[] { 1, 1, 1 }, stock: RegularGuestStock.Blood, conversion: 100);
            Add("brokeUpperLevel", CustomerPortraits.UpperMale, "", 0, 0, 0, new[] { 2, 2 }, stock: RegularGuestStock.Upper, minDiscount: 35, maxDiscount: 35, revisitDays: 3);
            Add("spacerMedical", CustomerPortraits.Citizen, "medical", 80, 105, 0, new[] { 1, 1 });
            Add("sickChildCaretaker", CustomerPortraits.Scavenger, "medical", 80, 100, 0, new[] { 1, 1 });
            Add("lowLevelDoctor", CustomerPortraits.Scientist, "medical", 100, 150, 0, new[] { 1, 1, 1, 1, 1 }, variety: true, scannerChance: 50);
            Add("clinicNurse", CustomerPortraits.Scientist, "medical", 145, 195, 4, new[] { 1, 1, 1 }, scannerChance: 75);
            Add("hospitalAdmin", CustomerPortraits.Upper, "medical", 750, 1000, 1, new[] { 1, 1, 1, 1 });
            Add("scavenger", CustomerPortraits.Scavenger, "weapon armor ammunition", 80, 120, 0, new[] { 3, 3, 3, 3 });
            Add("selfDefenseEnthusiast", CustomerPortraits.Citizen, "weapon armor ammunition", 145, 195, 4, new[] { 3, 3, 3 });
            Add("privateSecurityContractor", CustomerPortraits.Mercenary, "weapon armor ammunition", 500, 700, 1, new[] { 3, 3, 3 }, excluded: "makeshift household_good");
            Add("wornOutSpacer", CustomerPortraits.Citizen, "substance", 145, 180, 4, new[] { 3, 3, 3 }, narcoticGrade: 3);
            Add("upperLevelHedonist", CustomerPortraits.Upper, "substance", 350, 435, 1, new[] { 3, 3, 3 }, narcoticGrade: 3);
            foreach (var (kind, low, high, portrait) in new[] {
                ("food", 125, 175, CustomerPortraits.Citizen), ("medical", 150, 200, CustomerPortraits.Citizen),
                ("substance", 100, 130, CustomerPortraits.BlackMarket), ("material", 190, 240, CustomerPortraits.Scavenger),
                ("weapon_armor", 250, 300, CustomerPortraits.Citizen) })
            {
                int revisitDays = kind is "weapon_armor" or "material" ? 3 : 2;
                Add(kind + "_shortage_client", portrait, kind.Replace('_', ' '), low, high, 0, new[] { 1, 1 }, revisitDays: revisitDays);
                Add(kind + "_surplus_client", kind == "material" ? CustomerPortraits.Citizen : portrait, "", 0, 0, 0, kind == "food" ? new[] { 0, 0 } : new[] { 1 },
                    surplus: true, revisitDays: revisitDays, severeVariants: new[] { 1 });
            }
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "market/price_visitors"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.GeneratingCustomers, queue =>
                {
                    if (shop.GetMarketPrices() == null) return;
                    foreach (string kind in kinds)
                    {
                        int percent = shop.GetMarketPrices().CategoryPricePercent(StockItem.Category(kind));
                        if (Math.Abs((long)percent) < 30) continue;
                        string pair = kind is "weapon" or "armor" ? "weapon_armor" : kind;
                        var id = OpeningSchedule.Customer(pair + (percent > 0 ? "_shortage_client" : "_surplus_client"));
                        if (!queue.CanDrawRegular(id)) continue;
                        int other = pair == "weapon_armor" ? shop.GetMarketPrices().CategoryPricePercent(StockItem.Category(kind == "weapon" ? "armor" : "weapon")) : 0;
                        bool severe = percent > 0 ? Math.Max(percent, other) > 75 : Math.Min(percent, other) < -75;
                        var visit = new ShopVisit(id);
                        visit.Data["severe"] = severe;
                        queue.TryEnqueueRegular(visit);
                    }
                });
            }, initiallyActive: true)));
    }

    private static void SurplusStock(ShopSession shop, string visitor, bool severe)
    {
        void Goods(string id, int chance = 100)
        {
            if (chance < 100 && GameplayRandom.Current.Next(100) >= chance) return;
            if (id == "packed_food")
            {
                var item = shop.Catalog.Results.Get(ShopLoot.Tables)[ShopLoot.PackedFood].Roll(CrateLoot.Context(shop));
                if (item != null) shop.OfferCounterItem(item, queueWhenFull: true);
            }
            else shop.OfferCounterItem(StockItem.Item(id));
        }
        switch (visitor)
        {
            case "food_surplus_client":
                for (int i = 0; i < 5; i++) Goods("packed_food", 50);
                if (severe) for (int i = 0; i < 5; i++) Goods("packed_food", 25);
                Goods("processed_meat");
                break;
            case "medical_surplus_client":
                Goods("bandage_item", 50);
                Goods("topical_bandage_item", 50);
                Goods("pink_injector", 50);
                Goods("caffeine_pill", 50);
                Goods("birth_control_pill", 50);
                Goods("salve", 50);
                Goods("bandage_item");
                if (severe)
                {
                    Goods("bandage_item", 25);
                    Goods("topical_bandage_item", 25);
                    Goods("pink_injector", 25);
                    Goods("caffeine_pill", 25);
                    Goods("birth_control_pill", 25);
                    Goods("salve", 25);
                }
                break;
            case "substance_surplus_client":
                for (int i = 0; i < 2; i++) Goods("fanta_pill", 50);
                for (int i = 0; i < 2; i++) Goods("dream_dust", 50);
                for (int i = 0; i < 2; i++) Goods("pink_injector", 50);
                Goods("dream_dust");
                if (severe)
                {
                    Goods("fanta_pill", 50);
                    Goods("dream_dust", 50);
                    Goods("pink_injector", 50);
                }
                break;
            case "weapon_armor_surplus_client":
                Goods("combat_knife", 50);
                Goods("box_cutter", 50);
                Goods("hatchet", 50);
                Goods("combat_knife", 25);
                Goods("box_cutter", 25);
                Goods("hatchet", 25);
                for (int i = 0; i < 2; i++) Goods("armor_lining", 50);
                Goods("kitchen_knife");
                if (severe)
                {
                    Goods("combat_knife", 50);
                    Goods("box_cutter", 50);
                    Goods("hatchet", 50);
                    Goods("armor_lining", 50);
                }
                break;
            case "material_surplus_client":
                for (int i = 0; i < 2; i++) Goods("common_ore", 50);
                for (int i = 0; i < 2; i++) Goods("scrap_metal", 50);
                for (int i = 0; i < 2; i++) Goods("wire", 50);
                Goods("common_electronic", 50);
                Goods("scrap_metal");
                if (severe)
                {
                    Goods("common_ore", 50);
                    Goods("scrap_metal", 50);
                    Goods("wire", 50);
                    Goods("common_electronic", 50);
                }
                break;
        }
    }
}
