using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Reloading;

public enum ReloadComponentKind
{
    Powder,
    Primer,
    Casing,
    Projectile,
    UsedCasing
}

/// <summary>Metadata identifying an item usable inside an Ammo Reloading Press.</summary>
public interface IReloadComponent : IItemComponent
{
    ReloadComponentKind Kind { get; }
    int Caliber { get; }
    long FullValue { get; }
    bool IsSingle { get; }
}

/// <summary>Projectile specification pressed together with casing, powder and optional primer.</summary>
public interface IReloadProjectile : IReloadComponent
{
    ResourceId OutputAmmoId { get; }
    int WorkRequired { get; }
    bool RequiresPrimer { get; }
    int PowderUses { get; }
}

/// <summary>Spent casing batch cleaned inside an Ammo Reloading Press into reusable casings.</summary>
public interface IUsedCasing : IReloadComponent
{
    ResourceId CleanCasingId { get; }
    int WorkPerUse { get; }
}

/// <summary>Runtime state and operations exposed by an Ammo Reloading Press instance.</summary>
public interface IAmmoPress : IItemComponent
{
    int SpeedUpgrades { get; }
    int PowerUpgrades { get; }
    int Speed { get; }
    int PowerDraw { get; }
    bool IsWorking { get; }
    bool IsCleaning { get; }
    ResourceId? ActiveOutputId { get; }
    ResourceId? ActiveCleanOutputId { get; }
    float ProgressRatio { get; }
    float CleaningRatio { get; }
    bool CanUpgradeSpeed();
    bool CanUpgradeEfficiency();
    int GetCleanedUses(int usedUses);
}

/// <summary>Optional declarative press recipe checked ahead of intrinsic IReloadProjectile data.</summary>
public class ReloadRecipeDefinition : FunctionDefinition
{
    private ResourceId projectileItemId;
    public ResourceId ProjectileItemId { get => projectileItemId; set { RequireEditable(); projectileItemId = value; } }
    private int caliber;
    public int Caliber { get => caliber; set { RequireEditable(); caliber = value; } }
    private ResourceId outputAmmoId;
    public ResourceId OutputAmmoId { get => outputAmmoId; set { RequireEditable(); outputAmmoId = value; } }
    private int workRequired;
    public int WorkRequired { get => workRequired; set { RequireEditable(); workRequired = value; } }
    private bool requiresPrimer = true;
    public bool RequiresPrimer { get => requiresPrimer; set { RequireEditable(); requiresPrimer = value; } }
    private int powderUses = 1;
    public int PowderUses { get => powderUses; set { RequireEditable(); powderUses = value; } }

    public ReloadRecipeDefinition(ResourceId id, ResourceId projectileItemId, int caliber, ResourceId outputAmmoId,
        int workRequired, bool requiresPrimer = true, int powderUses = 1) : base(id)
    {
        if (id.Kind != "reload_recipe")
            throw new ArgumentException("Expected a reload_recipe ID.", nameof(id));
        if (projectileItemId.Kind != "item" || outputAmmoId.Kind != "item")
            throw new ArgumentException("Expected item IDs for projectile and output ammo.");
        if (workRequired <= 0)
            throw new ArgumentOutOfRangeException(nameof(workRequired));
        if (powderUses <= 0)
            throw new ArgumentOutOfRangeException(nameof(powderUses));
        ProjectileItemId = projectileItemId;
        Caliber = caliber;
        OutputAmmoId = outputAmmoId;
        WorkRequired = workRequired;
        RequiresPrimer = requiresPrimer;
        PowderUses = powderUses;
    }
}

/// <summary>Configurable definition for ammo reloading press workstations.</summary>
public class AmmoPressDefinition : WorkstationDefinition
{
    private int baseSpeed = 40;
    public int BaseSpeed { get => baseSpeed; set { RequireEditable(); baseSpeed = value; } }
    private int speedPerUpgrade = 10;
    public int SpeedPerUpgrade { get => speedPerUpgrade; set { RequireEditable(); speedPerUpgrade = value; } }
    private int maxSpeedUpgrades = 10;
    public int MaxSpeedUpgrades { get => maxSpeedUpgrades; set { RequireEditable(); maxSpeedUpgrades = value; } }
    private int basePowerUse = 6;
    public int BasePowerUse { get => basePowerUse; set { RequireEditable(); basePowerUse = value; } }
    private int powerPerSpeedUpgrade = 2;
    public int PowerPerSpeedUpgrade { get => powerPerSpeedUpgrade; set { RequireEditable(); powerPerSpeedUpgrade = value; } }
    private int powerReductionPerEfficiencyUpgrade = 2;
    public int PowerReductionPerEfficiencyUpgrade { get => powerReductionPerEfficiencyUpgrade; set { RequireEditable(); powerReductionPerEfficiencyUpgrade = value; } }
    private int minPowerUse = 2;
    public int MinPowerUse { get => minPowerUse; set { RequireEditable(); minPowerUse = value; } }
    private int maxPowerUpgrades = 12;
    public int MaxPowerUpgrades { get => maxPowerUpgrades; set { RequireEditable(); maxPowerUpgrades = value; } }
    private int cleanUpgradesPerBonus = 2;
    public int CleanUpgradesPerBonus { get => cleanUpgradesPerBonus; set { RequireEditable(); cleanUpgradesPerBonus = value; } }

    public HandlerSlot<Func<int, int>> SpeedHandler { get; }
    public HandlerSlot<Func<int, int, int>> PowerCostHandler { get; }
    public HandlerSlot<Func<int, int, int>> CleanYieldHandler { get; }

    public AmmoPressDefinition(ResourceId id, ShapeGrid body, Action<ItemBuilder, WorkstationDefinition> assemble)
        : base(id, body, assemble)
    {
        SpeedHandler = CreateHandler<Func<int, int>>("ammo_press/speed",
            speedUpgrades => Math.Max(0, BaseSpeed + Math.Clamp(speedUpgrades, 0, MaxSpeedUpgrades) * SpeedPerUpgrade));
        PowerCostHandler = CreateHandler<Func<int, int, int>>("ammo_press/power_cost",
            (speedUpgrades, powerUpgrades) => Math.Max(MinPowerUse,
                BasePowerUse + Math.Clamp(speedUpgrades, 0, MaxSpeedUpgrades) * PowerPerSpeedUpgrade
                - Math.Clamp(powerUpgrades, 0, MaxPowerUpgrades) * PowerReductionPerEfficiencyUpgrade));
        CleanYieldHandler = CreateHandler<Func<int, int, int>>("ammo_press/clean_yield",
            (usedUses, speedUpgrades) =>
            {
                if (usedUses <= 0) return 0;
                int step = Math.Max(1, CleanUpgradesPerBonus);
                int bonusSteps = Math.Clamp(speedUpgrades, 0, MaxSpeedUpgrades) / step;
                return (int)Math.Min(int.MaxValue, (long)usedUses + (long)usedUses * bonusSteps / 10L);
            });
    }
}
