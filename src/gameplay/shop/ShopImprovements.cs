using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class ShopPromotion : IComponent
{
    public IWritableBaseProperty<int> EndorsementBudgetPercent { get; } = new ModifiableProperty<int>(0, Math.Max);
    public IWritableBaseProperty<int> ExtraShowcaseCategories { get; } = new ModifiableProperty<int>(0, Math.Max);
    public IWritableBaseProperty<int> FixerLevel { get; } = new ModifiableProperty<int>(1, Math.Max);
}

internal static class ShopImprovements
{
    private static ResourceId Upgrade(string key) => new("ps", "network_upgrade", key);
    private static readonly ResourceId[] Endorsements = { Upgrade("endorsement1"), Upgrade("endorsement2"), Upgrade("endorsement3") };
    private static readonly ResourceId[] Showcases = { Upgrade("showcase_i"), Upgrade("showcase_ii") };

    internal static void Register(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.NetworkUpgrades, writer =>
    {
        writer.OnShopCreated(shop => shop.Set(new ShopPromotion()));
        NetworkUpgradeDefinition Add(ResourceId id, int cost, Action<ShopSession> apply, params ResourceId[] required)
        {
            var definition = new NetworkUpgradeDefinition(id, writer.Texts.Bind(id, "title"), cost, prerequisites: required, applyToShop: apply);
            writer.Register(definition);
            return definition;
        }
        void Benefit(NetworkUpgradeDefinition upgrade, Func<ShopPromotion, IModifiableProperty<int>> target, int amount) =>
            writer.Edit(upgrade.WhileHeld).RegAfter((ref FunctionCall<NetworkBenefitBinding, ValueTuple> call) =>
            {
                var binding = call.Arguments;
                binding.Contribute(target(binding.Shop.Get<ShopPromotion>()), amount);
            });

        void ServiceUpgrade(string upgrade,string service,int cost) =>
            Add(Upgrade(upgrade),cost,s=>s.Get<ShopServiceAccess>().IntroduceService(ShopNightServices.Service(service)));
        ServiceUpgrade("inspection_informant","security_informant",300);
        ServiceUpgrade("buyer_referral","buyer_referral",200);
        ServiceUpgrade("seller_referral","seller_referral",200);
        ServiceUpgrade("criminal_network","criminal_network",350);
        ServiceUpgrade("wild_fixer","wild_fixer",350);
        Benefit(Add(Upgrade("wild_fixer2"),450,null,Upgrade("wild_fixer")), s => s.FixerLevel, 2);
        Benefit(Add(Upgrade("wild_fixer3"),550,null,Upgrade("wild_fixer2")), s => s.FixerLevel, 3);
        void Endorse(int tier, int cost, int bonus, params ResourceId[] prerequisites)
        {
            var id = Endorsements[tier];
            var upgrade = new NetworkUpgradeDefinition(id, writer.Texts.Bind(id,"title"), cost,
                prerequisites:prerequisites, isVisible:ShopTenancyAccess.OwnsPremises);
            writer.Register(upgrade);
            Benefit(upgrade, s => s.EndorsementBudgetPercent, bonus);
        }
        Endorse(0,2500,25);
        Endorse(1,5000,50,Endorsements[0]);
        Endorse(2,10000,75,Endorsements[1]);
        void Renovate(ShopSession shop) => shop.Get<ShopAttraction>().AttractionBase.SetBase(checked(shop.Get<ShopAttraction>().AttractionBase.BaseValue + 150));
        Add(Upgrade("renovation1"), 500, Renovate);
        Add(Upgrade("renovation2"), 750, Renovate, Upgrade("renovation1"));
        Add(Upgrade("renovation3"), 1000, Renovate, Upgrade("renovation2"));
        Add(Upgrade("dossier_upgrade"), 300, shop => shop.GetGrid(ShopArea.Dossier).Expand(17, 10));
        Add(Upgrade("trashcan_upgrade"), 300, shop => shop.GetGrid(ShopArea.Trash).Expand(17, 10));
        Benefit(Add(Showcases[0], 200, shop => shop.GetGrid(ShopArea.DisplayCase).Expand(8, 6)), s => s.ExtraShowcaseCategories, 1);
        Benefit(Add(Showcases[1], 500, shop => shop.GetGrid(ShopArea.DisplayCase).Expand(9, 7), Showcases[0]), s => s.ExtraShowcaseCategories, 2);
    });
}
