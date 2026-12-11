using ProbablyOverhaul.Resources;

namespace SupplyPack;

#region resource-ids
public static class SupplyIds
{
    public const string Source = "supplypack";

    public static readonly ResourceId RationItem = new(Source, "item", "field_ration");
    public static readonly ResourceId RationSprite = new(Source, "sprite", "items/field_ration");
    public static readonly ResourceId RationAltSprite = new(Source, "sprite", "items/field_ration_alt");
    public static readonly ResourceId RationAliasSprite = new(Source, "sprite", "items/field_ration_copy");
    public static readonly ResourceId OpenSound = new(Source, "sound", "ration_open");
    public static readonly ResourceId BalanceTable = new(Source, "data", "ration_balance");
    public static readonly ResourceId SupplyCategory = new(Source, "category", "shift_supply");

    // 引用原版内置物品，来源 "ps" 等价于 "probablystolen"
    public static readonly ResourceId VanillaRedBeer = new("ps", "item", "red_beer");
}
#endregion
