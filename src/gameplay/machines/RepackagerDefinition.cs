using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

/// <summary>Registration-scoped definition for repackager machines published on <see cref="BuiltInFlows.RepackagerDefinitions"/>.</summary>
public class RepackagerDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = new(ResourceId.VanillaSource, "repackager", "default");
    public static readonly ResourceId DefaultHeatUpgradeMaterial = StockItem.Item("scrap_metal");
    public static readonly ResourceId DefaultPowerUpgradeMaterial = StockItem.Item("common_electronic");

    public int BaseUnitValue { get; set; } = 300;
    public int BasePowerUse { get; set; } = 4;
    public int BaseHeatPerSide { get; set; } = 8;
    public int MaxSidesCounted { get; set; } = 4;
    public int MaxHeatUpgrades { get; set; } = 4;
    public int MaxPowerUpgrades { get; set; } = 4;
    public int HeatUpgradePerSide { get; set; } = 2;
    public int HeatUpgradePowerIncrease { get; set; } = 2;
    public int PowerUpgradeReduction { get; set; } = 2;
    public int MinPowerUse { get; set; } = 1;
    public ResourceId HeatUpgradeMaterial { get; set; } = DefaultHeatUpgradeMaterial;
    public ResourceId PowerUpgradeMaterial { get; set; } = DefaultPowerUpgradeMaterial;

    /// <summary>Optional override computing final heat removed for a given stolen target, base heat per side, and raw touching side count.</summary>
    public HandlerSlot<Func<IGameItem, int, int, int>> ComputeHeatReduction { get; }

    public RepackagerDefinition(ResourceId id, Func<IGameItem, int, int, int> computeHeatReduction = null)
        : base(id)
    {
        if (id.Kind != "repackager")
            throw new ArgumentException("Expected a repackager resource ID.", nameof(id));
        ComputeHeatReduction = DefineFunction(computeHeatReduction ?? DefaultComputeHeatReduction, nameof(ComputeHeatReduction));
    }

    public int DefaultComputeHeatReduction(IGameItem target, int heatPerSide, int touchingSides)
    {
        int clampedSides = Math.Clamp(touchingSides, 0, Math.Max(0, MaxSidesCounted));
        return Math.Max(0, checked(clampedSides * Math.Max(0, heatPerSide)));
    }
}
