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

    private int baseUnitValue = 300;
    public int BaseUnitValue { get => baseUnitValue; set { RequireEditable(); baseUnitValue = value; } }
    private int basePowerUse = 4;
    public int BasePowerUse { get => basePowerUse; set { RequireEditable(); basePowerUse = value; } }
    private int baseHeatPerSide = 8;
    public int BaseHeatPerSide { get => baseHeatPerSide; set { RequireEditable(); baseHeatPerSide = value; } }
    private int maxSidesCounted = 4;
    public int MaxSidesCounted { get => maxSidesCounted; set { RequireEditable(); maxSidesCounted = value; } }
    private int maxHeatUpgrades = 4;
    public int MaxHeatUpgrades { get => maxHeatUpgrades; set { RequireEditable(); maxHeatUpgrades = value; } }
    private int maxPowerUpgrades = 4;
    public int MaxPowerUpgrades { get => maxPowerUpgrades; set { RequireEditable(); maxPowerUpgrades = value; } }
    private int heatUpgradePerSide = 2;
    public int HeatUpgradePerSide { get => heatUpgradePerSide; set { RequireEditable(); heatUpgradePerSide = value; } }
    private int heatUpgradePowerIncrease = 2;
    public int HeatUpgradePowerIncrease { get => heatUpgradePowerIncrease; set { RequireEditable(); heatUpgradePowerIncrease = value; } }
    private int powerUpgradeReduction = 2;
    public int PowerUpgradeReduction { get => powerUpgradeReduction; set { RequireEditable(); powerUpgradeReduction = value; } }
    private int minPowerUse = 1;
    public int MinPowerUse { get => minPowerUse; set { RequireEditable(); minPowerUse = value; } }
    private ResourceId heatUpgradeMaterial = DefaultHeatUpgradeMaterial;
    public ResourceId HeatUpgradeMaterial { get => heatUpgradeMaterial; set { RequireEditable(); heatUpgradeMaterial = value; } }
    private ResourceId powerUpgradeMaterial = DefaultPowerUpgradeMaterial;
    public ResourceId PowerUpgradeMaterial { get => powerUpgradeMaterial; set { RequireEditable(); powerUpgradeMaterial = value; } }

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
        return (int)Math.Min(int.MaxValue, (long)clampedSides * Math.Max(0, heatPerSide));
    }
}
