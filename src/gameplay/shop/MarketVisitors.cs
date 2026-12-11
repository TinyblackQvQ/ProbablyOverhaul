using ProbablyOverhaul.Players;
using System;
using System.Globalization;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal static class MarketVisitors
{
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Customers, (writer, results) =>
        {
            var categories = results.Get(BuiltInFlows.Categories);
            var waterRation = categories.Get(StockItem.Category("water_ration"));
            void Add(string id, Action<ShopVisit> portrait, int minBudget, int maxBudget,
                string wanted, int[] variants, Action<ShopSession> stock = null,
                (int Min, int Max) wholesale = default, (int Min, int Max)? water = null, bool variety = false,
                bool bargains = true, int conversion = 50, bool checksNarcotic = false)
            {
                var interests = new CustomerInterests(wanted.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(key => categories.Get(StockItem.Category(key))));
                var key=OpeningSchedule.Customer(id);
                DialogueText speaker=writer.Texts.Bind(key,"name");
                var lines=new I18n.TextRef[variants.Length][];
                for (int part=0;part<lines.Length;part++)
                {
                    lines[part]=new I18n.TextRef[variants[part]];
                    for (int variant=0;variant<lines[part].Length;variant++)
                        lines[part][variant]=writer.Texts.Bind(key,"line_"+(part+1)+"_"+(variant+1));
                }
                var visitor = CustomerDefinition.Invited(key,id,_ => { });
                visitor.LocalizedName = speaker;
                long? Bid(ShopVisit visit, IGameItem item)
                {
                    // REV13 tests the purity of any finished chemical; other goods must match the requested substance category.
                    if (checksNarcotic && item.TryGet<IFinishedChemical>(out var product))
                        return product.EffectiveGrade <= 4 ? TradeValue.Of(item) : null;
                    if (!interests.Accepts(item)) return null;
                    if (water is { } grades && !item.Categories.Contains(waterRation))
                    {
                        if (!WaterQualityLabel.TryGetDisplayPurity(item,out int purity)) return null;
                        int band = WaterTestStrip.Band(purity);
                        if (band < grades.Min || band > grades.Max) return null;
                    }
                    return TradeValue.Of(item);
                }
                visitor.Trade = new CustomerTrade(Bid, _ => maxBudget == 0 ? null : GameplayRandom.Current.Next(minBudget,maxBudget+1),
                    variety, conversion, acceptsRetailMarkup:true) { AllowsBargaining = bargains };
                CustomerReception.Configure(visitor);
                visitor.Extend(portrait);
                visitor.Extend((shop,visit) =>
                {
                    visit.Set<ICustomerInterests>(interests);
                    visit.Set<ITradeConversation>(new TradeReplies(visit,speaker,stock != null,wanted.Length != 0));
                    if (wholesale.Max > 0)
                    {
                        visit.Data["market.discount"] ??= GameplayRandom.Current.Next(wholesale.Min,wholesale.Max+1);
                        visit.Set<IWholesaleOffer>(new WholesaleOffer((int)visit.Data["market.discount"]));
                    }
                    var chosen = new I18n.TextRef[lines.Length];
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string field = "market.line." + i;
                        visit.Data[field] ??= lines[i].Length==1 ? 0 : GameplayRandom.Current.Next(lines[i].Length);
                        chosen[i]=lines[i][(int)visit.Data[field]];
                    }
                    visit.Set<IConversation>(new Conversation("0", cursor =>
                    {
                        int i = int.Parse(cursor,CultureInfo.InvariantCulture);
                        bool last = i == chosen.Length - 1;
                        return new DialogueLine(speaker, chosen[i].Format(visit.Get<VisitTrading>().Budget),
                            last ? null : (i+1).ToString(CultureInfo.InvariantCulture), last && stock != null ? () => stock(shop) : null);
                    }, true));
                });
                writer.Register(visitor);
            }
            Add("criminalBuyerThief",CustomerPortraits.BlackMarket,500,750,"access_card medical melee_weapon",
                new[] { 1, 1, 1 });
            Add("criminalBuyerMerc",CustomerPortraits.Mercenary,600,650,"armor medical weapon ammunition",
                new[] { 1, 1, 1 });
            Add("iceMiner", CustomerPortraits.Citizen, 65, 75, "substance",
                new[] { 5, 5 }, stock: Ice, wholesale: (15, 25));
            Add("foreman", CustomerPortraits.Engineer, 400, 400, "material",
                new[] { 5, 4 });
            Add("scavengerHousehold", CustomerPortraits.Scavenger, 0, 0, "",
                new[] { 5, 5 }, stock: Household, wholesale: (15, 20));
            Add("panicBuyer", CustomerPortraits.Citizen, 100, 120, "water water_ration",
                new[] { 5, 5 }, stock: SmallBottles, water: (0, 3));
            Add("corporateBuyer", CustomerPortraits.Upper, 450, 500, "water water_ration",
                new[] { 1, 2 }, stock: WaterBottles, water: (0, 2));
            Add("generic_water_buyer", CustomerPortraits.Citizen, 150, 200, "water water_ration",
                new[] { 1, 1 }, stock: WaterBottles, water: (1, 2));
            Add("foodBuyer", CustomerPortraits.Scavenger, 75, 100, "food",
                new[] { 5, 5 });
            Add("pharmacist", CustomerPortraits.Scientist, 150, 200, "medical",
                new[] { 5 });
            Add("farmerSeedBuyer", CustomerPortraits.Farmer, 100, 150, "seed",
                new[] { 4 }, stock: Fruit, wholesale: (20, 20), conversion: 100);
            Add("lynching_citizen", CustomerPortraits.Citizen, 75, 150, "weapon armor",
                new[] { 3, 3 });
            Add("lowerLevelCitizenPowerBuying", CustomerPortraits.Citizen, 150, 200, "energy_cell",
                new[] { 5, 3 });
            Add("lowerLevelCitizenMaintenanceBuying", CustomerPortraits.Citizen, 150, 200, "energy_cell",
                new[] { 2, 3 });
            Add("upperLevelCitizenPowerBuying", CustomerPortraits.Upper, 325, 400, "energy_cell",
                new[] { 3, 2 });
            Add("panickedShopkeeperWeaponBuyer", CustomerPortraits.Citizen, 150, 300, "weapon armor",
                new[] { 1, 3, 3 });
            Add("clinicVolunteer", CustomerPortraits.Medic, 0, 0, "",
                new[] { 1, 1, 1 }, stock: Clinic, bargains: false);
            Add("cluelessTouristBuyer", CustomerPortraits.Citizen, 180, 250, "food water water_ration substance",
                new[] { 6, 6 });
            Add("touristWeaponSouvenirBuyer", CustomerPortraits.Citizen, 200, 300, "weapon",
                new[] { 3, 5 });
            Add("touristJunkSouvenirBuyer", CustomerPortraits.Citizen, 125, 200, "material makeshift junk",
                new[] { 4, 4, 1 }, variety: true);
            Add("desperateAddict", CustomerPortraits.Scavenger, 100, 125, "substance",
                new[] { 3, 3, 3 }, checksNarcotic: true);
        });
    }
    private static void Fruit(ShopSession shop)
    {
        int count = 5 + GameplayRandom.Current.Next(2) + GameplayRandom.Current.Next(2);
        for (int i = 0; i < count; i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("nutrifruit"));
    }
    private static void Household(ShopSession shop)
    {
        foreach (var entry in new[] { ("toothpaste", 3), ("shampoo", 3), ("toilet_paper", 2) })
            for (int i = 0; i < entry.Item2; i++)
                if (GameplayRandom.Current.Next(2) == 0) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item(entry.Item1));
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("toilet_paper"));
    }
    private static void WaterBottles(ShopSession shop)
    {
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("bottled_water"));
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("large_bottled_water"));
    }
    private static void SmallBottles(ShopSession shop)
    {
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("small_bottled_water"));
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("bottled_water"));
    }
    private static void Ice(ShopSession shop)
    {
        void Fill(IGameItem item)
        {
            var container = item.Get<ILiquidContainer>();
            var mix = new GameLiquid(container.Contents.Catalog);
            int capacity = item.Get<ILiquidCapacity>().Microlitres;
            int water = (int)(((long)capacity * GameplayRandom.Current.Next(9900,9990) + 9999) / 10000);
            mix.SetAmount(mix.Catalog.Get(new ResourceId("ps","chemical","water")),water);
            foreach (var part in new[] { ("organic_waste",20), ("microbe",15), ("physical_contaminant",10), ("chemical_contaminant",30), ("mineral",15), ("heavy_metal",10) })
                mix.SetAmount(mix.Catalog.Get(new ResourceId("ps","chemical",part.Item1)),(capacity - water)*part.Item2/100);
            if (!container.SetContents(mix)) throw new InvalidOperationException("The ice miner's bottle refused its contents.");
            if (item.TryGet<IWaterQualityLabel>(out var label)) label.SetLabel((int)(10000L*water/mix.Volume),false);
        }
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("large_bottled_water"),Fill);
        int count = GameplayRandom.Current.Next(2) + (shop.Day >= 15 ? 1 : 0) + (shop.Day >= 45 ? 1 : 0);
        for (int i = 0; i < count; i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("bottled_water"),Fill);
    }
    private static void Clinic(ShopSession shop)
    {
        double standing = shop.Player.Get<PlayerReputation>().ForFaction(new ResourceId("ps","faction","lower_level")).Amount;
        int count = 2;
        foreach (int threshold in new[] { 33,66,99,149 }) if (standing >= threshold) count++;
        for (int i = 0; i < count; i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("pure_white_injector"),0);
    }
}
