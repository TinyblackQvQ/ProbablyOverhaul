using ProbablyOverhaul.Content;

namespace SupplyPack;

public static class RegisterShopHost
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            items.OnShopCreated(shop =>
            {
                shop.Set<ISupplyLedger>(new ShopSupplyLedger());
                if (shop.TryGet<ISupplyLedger>(out var current))
                    current.RecordRestock(1);
            });
        });
    }
}
