using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Upgrades;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

public static class RasRules
{
    public static readonly ResourceId RasId = ResourceId.Parse("ps::item/ras");
    public static readonly ResourceId WidthUpgrade = ResourceId.Parse("ps::machine_upgrade/ras/tank_width");
    public static readonly ResourceId HeightUpgrade = ResourceId.Parse("ps::machine_upgrade/ras/tank_height");
    public static readonly ResourceId PowerUpgrade = ResourceId.Parse("ps::machine_upgrade/ras/power_efficiency");
    private static readonly ResourceId WaterTank = ResourceId.Parse("ps::item/ras_water_tank");

    public static RasDefinition CreateRas(ShapeGrid shape) => new RasDefinition(RasId, shape, BindRasInput, CreateRasUpgrades);

    private static IUpgradable CreateRasUpgrades(SharedItemComponents components) => new Upgradable(components,
        CreateUpgrade(WidthUpgrade, "scrap_metal", (ras, config) => ras.WidthUpgrades < config.MaxWidthUpgrades,
            (ras, value) => ras.TrySetUpgradeLevels(ras.WidthUpgrades + 1, ras.HeightUpgrades, ras.PowerUpgrades, value)),
        CreateUpgrade(HeightUpgrade, "metal_ingot", (ras, config) => ras.HeightUpgrades < config.MaxHeightUpgrades,
            (ras, value) => ras.TrySetUpgradeLevels(ras.WidthUpgrades, ras.HeightUpgrades + 1, ras.PowerUpgrades, value)),
        CreateUpgrade(PowerUpgrade, "common_electronic", (ras, config) => ras.PowerUpgrades < config.MaxPowerUpgrades,
            (ras, value) => ras.TrySetUpgradeLevels(ras.WidthUpgrades, ras.HeightUpgrades, ras.PowerUpgrades + 1, value)));

    private static UpgradeDefinition CreateUpgrade(ResourceId id, string material, Func<IRasMachine, RasDefinition, bool> available,
        Func<IRasMachine, long, bool> apply)
    {
        var upgrade = new UpgradeDefinition(id, (rule, owner, items) =>
        {
            if (items == null || items.Length != 1 || !rule.Matches(items[0])) return false;
            if (!apply(owner.Get<IRasMachine>(), items[0].UnitValue)) return false;
            UpgradeMaterial.Consume(items[0]);
            return true;
        }, owner => owner.Definition is RasDefinition config && available(owner.Get<IRasMachine>(), config));
        upgrade.UseItems.Add(new ResourceId(ResourceId.VanillaSource, "item", material));
        return upgrade;
    }

    private static Func<IGameItem, bool> BindRasInput(CategoryRegistry categories, RasSlotRole role) => role switch
    {
        RasSlotRole.Battery => AcceptCategory(categories, "power_source"),
        RasSlotRole.WaterTank => item => item.Definition.Id.Equals(WaterTank),
        RasSlotRole.Filter => AcceptCategory(categories, "water_filter"),
        RasSlotRole.Dispenser => AcceptCategory(categories, "feed_dispenser"),
        RasSlotRole.Butcher => AcceptCategory(categories, "auto_butcher"),
        RasSlotRole.Tank => AcceptRasTank(categories),
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    private static Func<IGameItem, bool> AcceptCategory(CategoryRegistry categories, string id)
    {
        var category = GetCategory(categories, id);
        return item => item.Categories.Contains(category);
    }

    private static Func<IGameItem, bool> AcceptRasTank(CategoryRegistry categories)
    {
        var container = GetCategory(categories, "container");
        var fish = GetCategory(categories, "fish");
        var fishGroup = GetCategory(categories, "fish_group");
        return item => item?.Lifecycle == ItemLifecycle.Alive && !(item.Definition is MachineDefinition) &&
            !item.TryGet<IItemMachine>(out _) && !item.Categories.Contains(container) &&
            (item.Categories.Contains(fish) || item.Categories.Contains(fishGroup) ||
             (item.TryGet<IItemCalories>(out var food) && food.Calories.HasValue));
    }

    private static ItemCategoryDefinition GetCategory(CategoryRegistry categories, string id) =>
        categories.Get(new ResourceId(ResourceId.VanillaSource, "category", id));
}
