using System;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

public sealed class SupplierSign : IDisplayVisitor, ISharableComponent
{
    public static readonly IReadOnlyList<int> MaterialTierDays = Array.AsReadOnly(new[] { 15, 40, 75 });
    public static readonly IReadOnlyList<int> ScrapGuaranteed = Array.AsReadOnly(new[] { 1, 2, 4, 6 });
    public static readonly IReadOnlyList<int> ScrapRolls = Array.AsReadOnly(new[] { 4, 4, 6, 8 });
    public static readonly IReadOnlyList<int> ElectronicGuaranteed = Array.AsReadOnly(new[] { 0, 1, 2, 3 });
    public static readonly IReadOnlyList<int> PlasticGuaranteed = Array.AsReadOnly(new[] { 2, 3, 4, 5 });
    public static readonly IReadOnlyList<int> PlasticRolls = Array.AsReadOnly(new[] { 3, 3, 4, 5 });
    public static int GunsmithMaterialBonus { get; } = 4;
    public static int ThiefGunsmithGunParts { get; } = 3;

    public static int GetMaterialTier(int day)
    {
        int tier = 0;
        while (tier < MaterialTierDays.Count && day >= MaterialTierDays[tier]) tier++;
        return tier;
    }

    public static int GetMaterialTier(ShopSession shop, int day)
    {
        int tier = shop != null && shop.Catalog.Results.Get(BuiltInFlows.EquipmentSupplyPolicies).TryGet(EquipmentSupplyPolicyDefinition.DefaultId, out var policy)
            ? policy.ResolveMaterialTier.Value(day)
            : GetMaterialTier(day);
        return Math.Clamp(tier, 0, MaterialTierDays.Count);
    }

    private readonly ResourceId sign, scavenger, thief;
    public ResourceId Customer => scavenger;
    internal SupplierSign(string kind, string name)
    {
        sign = StockItem.Item("sign_" + kind);
        scavenger = OpeningSchedule.Customer("scavGeneric" + name + "Seller");
        thief = OpeningSchedule.Customer("thiefGeneric" + name + "Seller");
    }
    public int Chance(ShopSession shop) => 75;
    public ResourceId SelectCustomer(ShopSession shop) => shop.Get<SupplierDisplay>().PickDailyDisplayCustomer(sign, () =>
    {
        int lower = Math.Max(0,(int)shop.Player.Reputation.ForFaction(FactionRanks.Lower).Amount + 25);
        int market = Math.Max(0,(int)shop.Player.Reputation.ForFaction(FactionRanks.Market).Amount);
        return market > 0 && GameplayRandom.Current.Next(market + lower) < market ? thief : scavenger;
    });
    internal static void Stock(ShopSession shop, string kind, bool thief)
    {
        int standing=(int)shop.Player.Reputation.ForFaction(thief ? FactionRanks.Market : FactionRanks.Lower).Amount;
        bool large = thief && kind != "Food";
        int chance = (large ? 50 : 25) + Math.Max(large ? -25 : -15, standing/2);
        int chance2 = 10 + Math.Max(-5, standing/5);
        bool winemaking = shop.Offers(static access => access.Wine.Value);
        bool injectors = shop.Player.Get<StoryFlags>().Get<bool>(InspectionSupplies.InjectorsIntroduced) &&
            !OutOfStockSign.IsInspectableKindTurnedAway(shop, OutOfStockSign.InspectableInjector);
        void Offer(string id, int odds, int count = 1, bool? stolen = null)
        {
            for (int i=0; i<count; i++)
            {
                if (odds < 100 && GameplayRandom.Current.Next(100) >= odds) continue;
                if (id == "packed_food")
                {
                    var food = shop.Catalog.Results.Get(ShopLoot.Tables)[ShopLoot.PackedFood].Roll(CrateLoot.Context(shop));
                    try { shop.OfferCounterItem(food, queueWhenFull: true); }
                    finally { if (!shop.FrontCounter.Owns(food)) food.Destroy(); }
                    continue;
                }
                shop.OfferCounterItem(StockItem.Item(id), item =>
                {
                    if (stolen ?? thief) item.Get<IStolenGoods>().SetStolen(true);
                    switch (id)
                    {
                        case "water_test_container": StockItem.Fill(shop.ItemFactory,item.Storage,"water_test_strip",10); break;
                        case "water_tablet_container": StockItem.Fill(shop.ItemFactory,item.Storage,"water_tablet",9); break;
                        case "water_filter": item.Get<IWaterFilterWear>().SetRemaining(400); break;
                        case "large_purple_injector": Immunivax.RandomOffer(item); break;
                    }
                });
            }
        }
        switch (kind, thief)
        {
            case ("Food", false):
                Offer("packed_food", chance, 4);
                Offer("zerochew", chance, 2);
                Offer("processed_cheese", chance, 2);
                Offer("cat_bar", chance, 2);
                Offer("li_eat_snackbar", chance, 2);
                Offer("nutrifruit", chance, 3);
                Offer("processed_cheese", chance2);
                Offer("nutrifruit", 100);
                break;
            case ("Household", false):
                Offer("toilet_paper", chance, 2);
                Offer("toothpaste", chance, 2);
                Offer("shampoo", chance, 2);
                Offer("box_tampon", chance2);
                Offer("water_test_container", chance);
                Offer("water_tablet_container", chance);
                Offer("water_filter", chance);
                Offer("water_pitcher", chance);
                if (winemaking) Offer("wine_yeast", chance, 2, true);
                Offer("toilet_paper", 100);
                break;
            case ("Material", false):
            {
                int tier = GetMaterialTier(shop, shop.Day);
                int gunsmithBonus = IsGunsmithShop(shop) ? GunsmithMaterialBonus : 0;
                Offer("screwdriver", 20);
                Offer("welder", 10);
                Offer("wire_cutter", 15);
                Offer("printer_plastic", 100, PlasticGuaranteed[tier] + gunsmithBonus);
                Offer("printer_plastic", chance, PlasticRolls[tier]);
                Offer("flux_agent", chance, 2);
                Offer("common_electronic", 100, ElectronicGuaranteed[tier]);
                Offer("common_electronic", 80);
                Offer("wire", chance, 2);
                Offer("box_cutter", chance2);
                Offer("kotton_fabric", chance);
                Offer("scrap_metal", 100, ScrapGuaranteed[tier] + gunsmithBonus);
                Offer("scrap_metal", 50, ScrapRolls[tier]);
                break;
            }
            case ("Med", false):
                Offer("birth_control_pill", chance);
                Offer("birth_control_pill", chance2, 2);
                Offer("pink_injector", chance);
                Offer("pure_white_injector", chance);
                Offer("rubbing_alcohol", chance);
                Offer("smelling_salt", chance);
                Offer("hemostatic_bandage_item", chance, 2);
                Offer("surgery_tool", chance2, 2);
                Offer("common_medical", chance);
                if (injectors) Offer("large_purple_injector", chance2);
                Offer("hemostatic_bandage_item", 100);
                break;
            case ("Food", true):
                Offer("nudka", chance, 2);
                Offer("galaxy_blend", chance, 4);
                Offer("raw_meat", chance2);
                Offer("small_raw_meat", chance);
                Offer("processed_cheese", chance2, 1, false);
                Offer("small_raw_meat", 100);
                break;
            case ("Household", true):
                Offer("box_tampon", chance, 3);
                Offer("pack_condom", chance, 2);
                Offer("aquascan", chance2);
                Offer("kitchen_cleaver", chance2);
                if (winemaking) Offer("wine_superyeast", chance, 2);
                if (winemaking) Offer("wine_yeast_red", chance, 2);
                Offer("toilet_paper", 100);
                break;
            case ("Material", true):
                Offer("common_electronic", chance, 4);
                Offer("gun_part", chance, 2);
                if (IsGunsmithShop(shop)) Offer("gun_part", 100, ThiefGunsmithGunParts);
                Offer("common_electronic", 100);
                break;
            case ("Med", true):
                Offer("blood_bag", chance, 2);
                Offer("rubbing_alcohol", chance, 2);
                Offer("pink_injector", chance, 2);
                Offer("common_medical", chance, 2);
                Offer("surgery_tool", chance2, 2);
                Offer("salve", chance2, 2);
                Offer("pink_injector", 100);
                break;
        }
    }

    private static bool IsGunsmithShop(ShopSession shop) =>
        shop.StartingScenarioId?.Equals(EquipmentSuppliers.Opening) == true ||
        (shop.TryGet<NetworkAccount>(out var account) && account.HasNetworkUpgrade(FirearmLicensing.Gunsmith));
}
