using ProbablyOverhaul.Content;

namespace SupplyPack;

public static class SupplyAssets
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Assets, assets =>
        {
            // 单参数重载按约定路径读取：assets/drawable/items/field_ration.png
            assets.RegisterSprite(SupplyIds.RationSprite);
            assets.RegisterSprite(SupplyIds.RationAltSprite, "assets/drawable/custom_ration.png");
            assets.RegisterAlias(SupplyIds.RationAliasSprite, SupplyIds.RationSprite);
            assets.RegisterFile(SupplyIds.BalanceTable, "assets/data/ration_balance.json");
        });
    }
}
