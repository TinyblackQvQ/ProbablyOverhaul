using ProbablyOverhaul.NewGame;
using System;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

/// <summary>Basic display-case visitor at business opening. Rankings use the contents of this shop's display case.</summary>
internal sealed class ShowcaseVisitors
{
    private static readonly string[] majorTypes =
        { "food", "medical", "material", "household_good", "substance", "weapon", "water", "armor", "tool", "module", "ammunition" };
    private static readonly string[] water = { "thirstySpacer", "scavWaterShopper" };
    private static readonly string[] medical = { "spacerMedical", "sickChildCaretaker", "lowLevelDoctor" };
    private static readonly string[] food = { "spacerFoodI", "hungrySpacer", "spacerChef" };
    private static readonly string[] materials = { "lowerRepairman", "scrap_byer", "maintenanceWorker" };
    private static readonly string[] household = { "spacerHouseholdItem", "youngSpacerHousehold", "familyMother" };
    private readonly ItemCategoryDefinition[] categories = new ItemCategoryDefinition[majorTypes.Length];
    private readonly ItemCategoryDefinition energy, ration, document;

    internal ShowcaseVisitors(CategoryRegistry registry)
    {
        ItemCategoryDefinition Find(string name) => registry.TryGet(new ResourceId("ps", "category", name), out var category) ? category : null;
        for (int i = 0; i < categories.Length; i++) categories[i] = Find(majorTypes[i]);
        energy = Find("energy_cell");
        ration = Find("water_ration");
        document = Find("document");
    }

    internal ItemCategoryDefinition LeadingCategory(ShopSession shop, out decimal stockValue)
    {
        foreach (var candidate in RankedCategories(shop, 1))
        {
            stockValue = candidate.Value;
            return candidate.Category;
        }
        stockValue = 0;
        return null;
    }

    private System.Collections.Generic.IEnumerable<(ItemCategoryDefinition Category, decimal Value)> RankedCategories(ShopSession shop, int count)
    {
        var display = shop.GetGrid(ShopArea.DisplayCase);
        if (!display.HasPlacedItems) yield break;
        // One pass when the shutter opens. The base fixture has 35 cells.
        var ranking = new decimal[majorTypes.Length];
        var value = new decimal[majorTypes.Length];
        var first = new int[majorTypes.Length];
        Array.Fill(first, int.MaxValue);
        int seen = 0;
        foreach (var placed in display.Placed)
        {
            var item = placed.Item;
            long price = Trading.TradeValue.Of(item);
            for (int i = 0; i < categories.Length; i++)
            {
                bool present = categories[i] != null && item.Categories.Contains(categories[i]);
                bool battery = majorTypes[i] == "material" && energy != null && item.Categories.Contains(energy);
                bool waterRation = majorTypes[i] == "water" && ration != null && item.Categories.Contains(ration);
                if (!present && !battery && !waterRation) continue;
                if (first[i] == int.MaxValue) first[i] = seen++;
                if (present || battery) { ranking[i] += price; value[i] += price; }
                if (waterRation) ranking[i] += price;
            }
        }
        for (int place = 0; place < count; place++)
        {
            int winner = 0;
            for (int i = 1; i < ranking.Length; i++)
                if (ranking[i] > ranking[winner] || ranking[i] == ranking[winner] && first[i] < first[winner]) winner = i;
            if (ranking[winner] <= 0) yield break;
            yield return (categories[winner], value[winner]);
            ranking[winner] = 0;
        }
    }

    internal void Generate(ShopSession shop, GenerateShopCustomers morning)
    {
        var display = shop.GetGrid(ShopArea.DisplayCase);
        bool observed = false;
        foreach (var placed in display.Placed)
            if (placed.Item.LevelFor(shop.Player) > 0) { observed = true; break; }
        if (!observed)
            foreach (var placed in display.Placed)
                if (placed.Item.TryGet<IStolenGoods>(out var stolen) && stolen.IsStolen && GameplayRandom.Current.Next(100) < stolen.Heat)
                {
                    stolen.SetHeat(100);
                    observed = true;
                    break;
                }
        if (observed) RoutineInspection.Schedule(morning,fromShowcase:true);
        if (shop.Get<ShopAttraction>().Attractiveness < 100 || morning.Day == 1 && !shop.Get<RunOpening>().SkipIntro) return;
        foreach (var (leading, stockValue) in RankedCategories(shop, shop.Get<ShopNightServices>().Vandalized ? 1 : 1 + (shop.TryGet<ShopPromotion>(out var promotion) ? promotion.ExtraShowcaseCategories.Value : 0) + (shop.Get<StorefrontSecurity>().HasShopperReferral(morning.Day)?1:0)))
            AddVisitor(shop, morning, leading, stockValue);
    }

    private void AddVisitor(ShopSession shop, GenerateShopCustomers morning, ItemCategoryDefinition leading, decimal stockValue,bool display=true)
    {
        if (leading.Id.Source != ResourceId.VanillaSource) return;
        string kind = leading.Id.Id;
        bool high = morning.Day >= 14 && stockValue >= (kind == "household_good" ? 300 : 350);
        bool medium = stockValue >= 145 || shop.Get<ShopAttraction>().Attractiveness >= 400;
        string customer = kind switch
        {
            "water" => WaterVisitor(shop, morning.Day, stockValue),
            "medical" => high ? "hospitalAdmin" : medium ? "clinicNurse" : Pick(medical),
            "weapon" or "armor" or "ammunition" => high ? "privateSecurityContractor" : medium ? "selfDefenseEnthusiast" : "scavenger",
            "substance" => high ? "upperLevelHedonist" : medium ? "wornOutSpacer" : "desperateAddict",
            "food" => high ? "privateChef" : medium ? "expeditionSupplier" : Pick(food),
            "household_good" => high ? "upperMaid" : medium ? "citizenHousehold" : Pick(household),
            "tool" or "module" => high ? "stationEngineer" : "lowerInventor",
            "material" => high ? "stationEngineer" : medium ? "lowerInventor" : Pick(materials),
            _ => null
        };
        if (customer == null) return;
        var id = OpeningSchedule.Customer(customer);
        if (shop.Catalog.TryGetCustomer(id, out _))
            morning.TryEnqueue(new ShopVisit(id) { Attraction = display ? leading.Id : null });
    }
    internal void AddShopperReferral(ShopSession shop, GenerateShopCustomers day)
    {
        var counts=new System.Collections.Generic.Dictionary<ItemCategoryDefinition,int>();
        ItemCategoryDefinition leading=null;
        foreach (var p in shop.Storage.Placed)
            foreach (var category in p.Item.Categories.Enumerate())
            {
                if (category.Id.Source != ResourceId.VanillaSource || ReferenceEquals(category, document)) continue;
                counts.TryGetValue(category,out int count);
                counts[category]=count+1;
            }
        int highest=0;
        foreach (var pair in counts)
            if (pair.Value>highest) { leading=pair.Key; highest=pair.Value; }
        if (leading==null) return;
        decimal value=0;
        foreach (var p in shop.GetGrid(ShopArea.DisplayCase).Placed)
            if (p.Item.Categories.Contains(leading)) value+=Trading.TradeValue.Of(p.Item);
        AddVisitor(shop,day,leading,value,false);
    }
    private string WaterVisitor(ShopSession shop, int day, decimal value)
    {
        var values = new decimal[6];
        var order = new int[6];
        Array.Fill(order, int.MaxValue);
        int seen = 0;
        foreach (var slot in shop.GetGrid(ShopArea.DisplayCase).Placed)
        {
            var item = slot.Item;
            if (!item.Categories.Contains(categories[6])) continue;
            void Count(int band)
            {
                if (order[band] == int.MaxValue) order[band] = seen++;
                values[band] += Trading.TradeValue.Of(item);
            }
            if (Chemistry.WaterQualityLabel.TryGetDisplayPurity(item, out int purity)) Count(WaterTestStrip.Band(purity));
            if (ration != null && item.Categories.Contains(ration)) Count(2);
        }
        int best = 0;
        for (int i = 1; i < values.Length; i++)
            if (values[i] > values[best] || values[i] == values[best] && order[i] < order[best]) best = i;
        if (values[best] == 0) best = -1;
        if (day >= 14 && (value >= 350 || best == 0)) return "waterStockpiler";
        return value >= 145 || best is 0 or 1 || shop.Get<ShopAttraction>().Attractiveness >= 400 ? "waterSpace2" : Pick(water);
    }
    private static string Pick(string[] pool) => pool[GameplayRandom.Current.Next(pool.Length)];
}
