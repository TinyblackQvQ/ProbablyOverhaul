using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Reloading;

/// <summary>Reloadable projectile descriptor attached to projectile boxes and single 25mm shells.</summary>
public class ReloadProjectileComponent : ReloadComponent, IReloadProjectile
{
    public ResourceId OutputAmmoId { get; }
    public int WorkRequired { get; }
    public bool RequiresPrimer { get; }
    public int PowderUses { get; }

    public ReloadProjectileComponent(int caliber, long fullValue, ResourceId outputAmmoId, int workRequired,
        int powderUses = 1, bool requiresPrimer = true, bool isSingle = false)
        : base(ReloadComponentKind.Projectile, caliber, fullValue, isSingle)
    {
        if (outputAmmoId.Kind != "item")
            throw new ArgumentException("Expected an item ID for output ammo.", nameof(outputAmmoId));
        OutputAmmoId = outputAmmoId;
        WorkRequired = Math.Max(1, workRequired);
        PowderUses = Math.Max(1, powderUses);
        RequiresPrimer = requiresPrimer;
    }

    public override void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        string ammoName = ItemLabel(shop, OutputAmmoId);
        output.Add(new ItemInfoEntry(FormatMechanic(shop, "mech_reload_projectile_tooltip_makes", "Makes: {0}", ammoName)));
        string workLabel = FormatMechanic(shop, "mech_machine_required_work", "Required work");
        output.Add(new ItemInfoEntry($"{workLabel} {WorkRequired}"));
        if (PowderUses > 1 && !IsSingle)
            output.Add(new ItemInfoEntry(FormatMechanic(shop, "mech_reload_projectile_tooltip_powder", "Gunpowder required: {0} uses", PowderUses)));
    }
}
