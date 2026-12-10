using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Registration-scoped hooks controlling extra firearm probabilities, supplier delivery delay offsets, supplier introductions, and material tier progression.</summary>
public class EquipmentSupplyPolicyDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = new(ResourceId.VanillaSource, "equipment_supply_policy", "default");

    public HandlerSlot<Func<ShopSession, int, int>> ComputeExtraGunChance { get; }
    public HandlerSlot<Func<ShopSession, int, int>> ComputeSupplierDeliveryDelay { get; }
    public HandlerSlot<Func<int, int>> ResolveMaterialTier { get; }
    public HandlerSlot<Action<ShopSession>> OnIntroduceSuppliers { get; }

    public EquipmentSupplyPolicyDefinition(
        ResourceId id,
        Func<ShopSession, int, int> computeExtraGunChance,
        Func<ShopSession, int, int> computeSupplierDeliveryDelay,
        Func<int, int> resolveMaterialTier,
        Action<ShopSession> onIntroduceSuppliers = null)
        : base(id)
    {
        if (id.Kind != "equipment_supply_policy")
            throw new ArgumentException("Expected an equipment_supply_policy resource ID.", nameof(id));
        ComputeExtraGunChance = DefineFunction(computeExtraGunChance ?? throw new ArgumentNullException(nameof(computeExtraGunChance)), nameof(ComputeExtraGunChance));
        ComputeSupplierDeliveryDelay = DefineFunction(computeSupplierDeliveryDelay ?? throw new ArgumentNullException(nameof(computeSupplierDeliveryDelay)), nameof(ComputeSupplierDeliveryDelay));
        ResolveMaterialTier = DefineFunction(resolveMaterialTier ?? throw new ArgumentNullException(nameof(resolveMaterialTier)), nameof(ResolveMaterialTier));
        OnIntroduceSuppliers = DefineFunction(onIntroduceSuppliers ?? (static _ => { }), nameof(OnIntroduceSuppliers));
    }
}
