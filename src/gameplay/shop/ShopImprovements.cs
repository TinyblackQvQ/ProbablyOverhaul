using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal static class ShopImprovements
{
    private static ResourceId Upgrade(string key) => new("ps", "network_upgrade", key);
    private static readonly ResourceId[] Endorsements = { Upgrade("endorsement1"), Upgrade("endorsement2"), Upgrade("endorsement3") };
    private static readonly ResourceId[] Showcases = { Upgrade("showcase_i"), Upgrade("showcase_ii") };

    private static int Tier(ShopSession shop, ResourceId[] upgrades)
    {
        for (int i = upgrades.Length - 1; i >= 0; i--)
            if (shop.Get<NetworkAccount>().HasNetworkUpgrade(upgrades[i])) return i + 1;
        return 0;
    }
    internal static int EndorsementTier(ShopSession shop) => Tier(shop, Endorsements);
    internal static int ShowcaseTier(ShopSession shop) => Tier(shop, Showcases);

    internal static void Register(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.NetworkUpgrades, writer =>
    {
        void Add(ResourceId id, int cost, Action<ShopSession> apply, params ResourceId[] required) =>
            writer.Register(new NetworkUpgradeDefinition(id, writer.Texts.Bind(id, "title"),
                cost, null, required) { ApplyToShop = apply });

        void ServiceUpgrade(string upgrade,string service,int cost) =>
            Add(Upgrade(upgrade),cost,s=>s.IntroduceService(ShopNightServices.Service(service)));
        ServiceUpgrade("inspection_informant","security_informant",300);
        ServiceUpgrade("buyer_referral","buyer_referral",200);
        ServiceUpgrade("seller_referral","seller_referral",200);
        ServiceUpgrade("criminal_network","criminal_network",350);
        ServiceUpgrade("wild_fixer","wild_fixer",350);
        Add(Upgrade("wild_fixer2"),450,null,Upgrade("wild_fixer"));
        Add(Upgrade("wild_fixer3"),550,null,Upgrade("wild_fixer2"));
        Add(Endorsements[0], 2500, null);
        Add(Endorsements[1], 5000, null, Endorsements[0]);
        Add(Endorsements[2], 10000, null, Endorsements[1]);
        void Renovate(ShopSession shop) => shop.BaseAttractiveness += 150;
        Add(Upgrade("renovation1"), 500, Renovate);
        Add(Upgrade("renovation2"), 750, Renovate, Upgrade("renovation1"));
        Add(Upgrade("renovation3"), 1000, Renovate, Upgrade("renovation2"));
        Add(Upgrade("dossier_upgrade"), 300, shop => shop.GetGrid(ShopArea.Dossier).Expand(17, 10));
        Add(Upgrade("trashcan_upgrade"), 300, shop => shop.GetGrid(ShopArea.Trash).Expand(17, 10));
        Add(Showcases[0], 200, shop => shop.GetGrid(ShopArea.DisplayCase).Expand(8, 6));
        Add(Showcases[1], 500, shop => shop.GetGrid(ShopArea.DisplayCase).Expand(9, 7), Showcases[0]);
    });
}
