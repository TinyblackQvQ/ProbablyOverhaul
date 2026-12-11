# 循环水养殖机

循环水养殖机（**RAS**，`ps::item/ras`，`4×3`，基础价 `300`）是水产养殖的核心宿主容器，通过 `RasDefinition`（`ProbablyOverhaul.Machines`）、`RasRules`（`ProbablyOverhaul.Gameplay`）与水质修复流 **`AgricultureFlows.RasRemediations`**（`ps::flow/ras_remediations`，位于 `Chemicals` 之后、`Items` 之前）开放扩展。

## 槽位布局（默认 `4` 滤芯、`8×4` 水箱，共 `40` 格）

| 角色（`RasSlotRole`） | 索引 | 接受条件 | 说明 |
| :--- | :--- | :--- | :--- |
| `Battery` | `0` | `power_source` | 供电电池；电鳗 `GeneratedPower` 在早夜同时为其与相邻电池充电 |
| `WaterTank` | `1` | `ps::item/ras_water_tank`（`12 L`） | **不可导出**；直接向 RAS 拖入其他 `ILiquidContainer` 可向其注水 |
| `Filter` | `2..5` | `water_filter`（默认 `FilterSlotCount = 4`） | 通电过夜时依次调用 `IWaterFilter` 将污染物转为 `water` |
| `Dispenser` | `6` | `feed_dispenser` | 自动喂食器（同时作为 `IInstalledFeedReceiver`） |
| `Butcher` | `7` | `auto_butcher` | 自动屠宰器（`Habitat = StockHabitat.Water`） |
| `Tank` | `8..39` | 存活、非机器、非容器且为 `fish` / `fish_group` 或含 `Calories` | 可通过升级从 `8×4` 扩至 `12×8` |

## 升级项与耗电公式

- 内置升级：`RasRules.WidthUpgrade`（`1× scrap_metal`，上限 `4` 次，每级 `+1` 列、耗电 `+2`）、`RasRules.HeightUpgrade`（`1× metal_ingot`，上限 `4` 次，每级 `+1` 行、耗电 `+3`）、`RasRules.PowerUpgrade`（`1× common_electronic`，上限 `12` 次，每级耗电 `-2`）。
- **每晚耗电**：`PowerUse = Clamp(5 + widthUpgrades * 2 + heightUpgrades * 3 - powerUpgrades * 2, 1, int.MaxValue)`。

## 夜间结算与水质修复流程

```mermaid
flowchart LR
    Early["ProcessEarly\n电鳗为电池充电"] --> Power["校验并扣除 PowerUse"]
    Power --> Loss["断电时触发 OnPowerLoss"]
    Loss --> Grow["Grow 生长与孵化"]
    Grow --> Feed["Feed 喂食器与觅食"]
    Feed --> Treat["TreatWaterHandler\n排污 → 修复规则 → 生物处理 → 滤芯"]
    Treat --> Cond["ApplyWaterConditions"]
    Cond --> Egg["TryLayEggs 产卵"]
    Egg --> Move["Move 扩形或漫游"]
```

`RasWaterCycle.Treat` 按以下顺序在副本上处理并经 `SetContents` 原子提交（同步聚合滤芯磨损回调）：

1. 按 `Round(wasteMl * 1000)` µL 将 `water` 转为 `organic_waste`（水不足时直接补足至水箱容量上限）。
2. 按 `Priority` **降序**执行 `RasRemediationRule`（内置 `3` 条，均替换为 `ps::chemical/water`：`heavy_metal` 底线 `25` bp 优先级 `100`、`chemical_contaminant` `16` bp 优先级 `50`、`physical_contaminant` `7` bp 优先级 `10`）。
3. 对所有存活 `IAquaticStock` 调用 `TreatWater`。
4. 若通电，依次运行 `Filter` 槽内滤芯。
5. 返回 `waste * 100 / Volume`（空箱为 `0`）。

## 注册自定义水质修复规则

<<< @/../examples/LivestockGuide/RegisterRasRemediation.cs

对 `RasDefinition` 本身可在 `OnPostRegister(BuiltInFlows.Items)` 使用 `RasContentExtensions.ReplaceHandler(machine, role, handler)`，或编辑 `ProcessTankHandler` 与 `TreatWaterHandler`。

## 持久化

`RasMachine`：`probablystolen::component/ras`（版本 `1`），字段 `widthUpgrades`、`heightUpgrades`、`powerUpgrades`、`upgradeValue`、`slots: { filters, width, height }`、`contents: [{ role, x, y, item }]`。

## 相关页面

- [鱼种与鱼苗](/guide/livestock/aquaculture/species)
- [过滤器](/guide/chemistry/purifier/filters)
- [饲料设备](/guide/livestock/feeding)
- [查看水产养殖注册流](/reference/flows/agriculture/aquaculture)
