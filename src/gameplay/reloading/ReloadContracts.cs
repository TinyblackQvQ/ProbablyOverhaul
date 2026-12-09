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
    public ResourceId ProjectileItemId { get; set; }
    public int Caliber { get; set; }
    public ResourceId OutputAmmoId { get; set; }
    public int WorkRequired { get; set; }
    public bool RequiresPrimer { get; set; } = true;
    public int PowderUses { get; set; } = 1;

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
    public int BaseSpeed { get; set; } = 40;
    public int SpeedPerUpgrade { get; set; } = 10;
    public int MaxSpeedUpgrades { get; set; } = 10;
    public int BasePowerUse { get; set; } = 6;
    public int PowerPerSpeedUpgrade { get; set; } = 2;
    public int PowerReductionPerEfficiencyUpgrade { get; set; } = 2;
    public int MinPowerUse { get; set; } = 2;
    public int MaxPowerUpgrades { get; set; } = 12;
    public int CleanUpgradesPerBonus { get; set; } = 2;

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
