using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Reloading;

/// <summary>Spent casing descriptor declaring the clean casing item produced and work required per use.</summary>
public class UsedCasingComponent : ReloadComponent, IUsedCasing
{
    public ResourceId CleanCasingId { get; }
    public int WorkPerUse { get; }

    public UsedCasingComponent(int caliber, long fullValue, ResourceId cleanCasingId, int workPerUse)
        : base(ReloadComponentKind.UsedCasing, caliber, fullValue, isSingle: false)
    {
        if (cleanCasingId.Kind != "item")
            throw new ArgumentException("Expected an item ID for clean casing.", nameof(cleanCasingId));
        CleanCasingId = cleanCasingId;
        WorkPerUse = Math.Max(1, workPerUse);
    }

    public override void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        string cleanName = ItemLabel(shop, CleanCasingId);
        output.Add(new ItemInfoEntry(FormatMechanic(shop, "mech_reload_used_casing_tooltip_cleans", "Cleans into: {0}", cleanName)));
        int work = Math.Max(1, GetUsesLeft(context.Item)) * WorkPerUse;
        string workLabel = FormatMechanic(shop, "mech_machine_required_work", "Required work");
        output.Add(new ItemInfoEntry($"{workLabel} {work}"));
    }
}
