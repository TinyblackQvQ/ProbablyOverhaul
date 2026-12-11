# 弹药复装

> 本系统为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Reloading`）。

弹药复装围绕 **`ps::item/ammo_press`**（`3×4`，基础价 `150`）运转，按整数口径 `Caliber`（`22`、`10`、`12`、`25`；通用火药与底火为 `0`）匹配弹头与弹壳，无需单独模具槽。通过网络升级 `ps::network_upgrade/ammo_reloading`（花费 `200`，前置 `ps::network_upgrade/retired_gunsmith`）解锁并发放新手套件。

## 槽位布局（`AmmoPressSlots`，共 `145` 格）

| 区域 | 起始索引 | 尺寸 | 准入类型（`ReloadComponentKind`） |
| :--- | :---: | :---: | :--- |
| `Battery` | `0` | 单槽 | `IItemPower` |
| `Projectile` | `1` | `4×4` | `Projectile` |
| `Powder` | `17` | `4×4` | `Powder` |
| `Casing` | `33` | `6×4` | `Casing` |
| `Primer` | `57` | `6×4` | `Primer` |
| `Output`（主输出） | `81` | `6×4` | 仅输出 |
| `CleanInput` | `105` | `4×4` | `UsedCasing` |
| `CleanOutput` | `121` | `8×3` | 仅输出 |

## 速度、耗电与洗壳公式

- `AmmoPressDefinition` 默认值：`BaseSpeed = 40`、`SpeedPerUpgrade = 10`（上限 `10` 次，投 `ps::item/scrap_metal` 升级）、`BasePowerUse = 6`、`PowerPerSpeedUpgrade = 2`、`PowerReductionPerEfficiencyUpgrade = 2`（上限 `12` 次，投 `ps::item/common_electronic` 升级）、`MinPowerUse = 2`、`CleanUpgradesPerBonus = 2`。
- **速率**：`Speed = max(0, BaseSpeed + speedUpgrades * SpeedPerUpgrade)`（默认 `40..140`）。
- **耗电**：`PowerDraw = max(MinPowerUse, BasePowerUse + speedUpgrades * PowerPerSpeedUpgrade - powerUpgrades * PowerReductionPerEfficiencyUpgrade)`。
- **洗壳返还量**：每 `2` 次速度升级额外 `+10%` 整数返还（满级 `+50%`）：`usedUses + usedUses * (speedUpgrades / CleanUpgradesPerBonus) / 10`。
- **单周期结算**：压装与洗壳只要任一推进，本周期仅扣除**一次** `PowerDraw`，随后分别为压装与洗壳提供独立的一份 `Speed` 工时预算（各自最多迭代 `1000` 次）。火药可跨多瓶按行优先扣除；洗壳启动时立即消耗整盒旧弹壳（总工时 `max(1, uses * WorkPerUse)`）。
- `AmmoPressDefinition` 暴露 `SpeedHandler`、`PowerCostHandler` 与 `CleanYieldHandler` 三个 `HandlerSlot`。

## 配方查找与注册（`BuiltInFlows.ReloadRecipes`）

`AmmoPressMachine` 优先按 `ProjectileItemId` 查找 `BuiltInFlows.ReloadRecipes`（`ps::flow/reload_recipes`）中的 `ReloadRecipeDefinition`；未命中时回退读取弹头物品自带的 `IReloadProjectile`（内置弹头均直接挂载 `ReloadProjectileComponent`）。

```csharp
// 101-rev4
plan.OnRegister(BuiltInFlows.ReloadRecipes, recipes =>
{
    recipes.Register(new ReloadRecipeDefinition(
        id: new ResourceId("mymod", "reload_recipe", "custom_22"),
        projectileItemId: myProjectileId,
        caliber: 22,
        outputAmmoId: myAmmoId,
        workRequired: 24,
        requiresPrimer: true,
        powderUses: 2));
});
```

## 内置复装物品摘要

- **通用耗材**：`gun_powder`（60 次，价 `90`）、`primer`（50 次，价 `50`）。
- **干净弹壳**：`casing_box_22`（20 次）、`casing_box_10`（20 次）、`casing_box_12`（20 次）、`casing_box_25`（单发 `isSingle = true`）。
- **旧弹壳（每盒 10 次）**：`used_casing_22`（`5` 工时/次 → `casing_box_22`）、`used_casing_10`（`8` 工时/次 → `casing_box_10`）。
- **弹头**：`.22`（火药 `2`）、`10mm`（火药 `3`）、`12ga`（火药 `4`）各含 `nl` / 标准 / `ap` 三档盒装（20 次，需底火）；`25mm` 含 `nl` / 标准 / `ap` / `ab` 四档单发（火药 `4`，无需底火）。配套 `18` 枚按次数输出的 3D 打印芯片（参见 `ReloadNetworkContent.ChipIds22/10/12/25`）。

## 持久化

- `AmmoPressMachine`：`ps::component/ammo_press`（版本 `1`），保存 `speedUpgrades`、`powerUpgrades`、`addedValue`，以及进行中的压装 / 洗壳进度段。
- `AmmoPressTrays`：`probablystolen::component/workstation_slots`（版本 `1`）。

## 相关页面

- [打印程序](/guide/manufacturing/printing/programs)
- [枪械订单与许可芯片](/guide/manufacturing/firearms/orders-and-permits)
- [查看枪械与战术装备注册流（`101-rev4` 含弹药复装子板块）](/reference/flows/firearms/)
