# 水培机与营养液

水培机（`ps::item/hydroponic`，`3×4`，基础价 `300`）按过夜或涡轮加速周期推进种子生长，以原子方式扣减水分与电量，并在成熟后按健康度与模块效果生成收获物。

## 槽位布局（共 `93` 格）

| 区域 | 索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 电池槽 `BatterySlot` | `0` | 单槽 | `IItemPower` |
| 水瓶槽 `WaterSlot` | `1` | 单槽 | 同化学目录的 `ILiquidContainer` |
| 种子槽 `SeedSlot` | `2` | 单槽 | `IItemHydroponicSeed`（`IsGrowing == true` 期间锁定） |
| 收获盘 `Output` | `3..56` | `9×6` | 仅输出 |
| 模块仓 `Modules` | `57..91` | `7×5` | `IMachineModule` 或 `IHydroponicModule`（生长期间锁定；仓位等级 `0/1/2` 分别开放 `26 / 31 / 35` 格） |
| 便签槽 `ManualSlot` | `92` | 单槽 | 由 `AcceptManual` 校验（内置接受 `ps::item/postit`） |

## 耗电、步长与质量公式

- 内置默认值（`HydroponicRules.HydroponicId`）：`PowerUse = 8`、`ProcessingSpeed = 8`、`HarvestQualityBonus = 0`；监测污染物为 `heavy_metal`、`chemical_contaminant`、`microbe`、`organic_waste`、`acid`、`base`。
- **单周期耗电**：`Clamp(PowerUse - Truncate(PowerUse * efficiency / 100), PowerUse == 0 ? 0 : 1, int.MaxValue)`。
- **单周期步数**：`Clamp(ProcessingSpeed + Truncate(ProcessingSpeed * performance / 2) / 100, 0, int.MaxValue)`。
- **收获质量加成**：`Clamp(HarvestQualityBonus + quality / 2, int.MinValue, int.MaxValue)`；内置产量换算 `HydroponicRules.GetHydroponicHarvestCount` 计算 `Round_AwayFromZero(HarvestCount * (1 + qualityBonus / 100.0))`（钳位 `0..1024`）。
- 同一模块同时挂有 `IMachineModule` 与 `IHydroponicModule` 时，三维数值优先取 `IMachineModule.Contribution`；收获修改模块（`ICropHarvestModule`、`IHydroreedFilterModule`、`IHydroponicPerformanceModule`）须以 `IHydroponicModule` 契约键挂载才能被收获管线收集。

## 营养液与健康扣血公式

健康度 `HealthPoints` 以 **0.01%** 为单位（`10000` 表示 `100%`）：

1. **浓度换算**：相对纯水万分比 `min(1_000_000, part * 10000 / pureWater)`（纯水为 `0` 且 `part > 0` 时记 `1_000_000`）。
2. **矿物质偏离**：每步低于 `NutrientLevel - NutrientRange` 扣 `100` 点（`1%`），高于 `NutrientLevel + NutrientRange` 扣 `50` 点（`0.5%`）；每步消耗 `MineralUsePerStep` 微升矿物质（最低扣到 `0`）。
3. **污染物伤害**：`effective = min(1_000_000, round(concentration * crop.ContaminantSensitivity))`，每步累加 `HydroponicWater.Damage(effective) * crop.ContaminantEffect`：

| `effective` | `<=10` | `<=15` | `<=20` | `<=25` | `<=30` | `<=40` | `<=60` | `<=100` | `<=200` | `>200` |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| 每步基础扣点 | `0` | `15` | `20` | `30` | `40` | `60` | `80` | `160` | `320` | `640` |

4. 随后按比例从副本抽出 `crop.WaterPerNight` µL，执行种子的 `IPlantWaterTreatment.Treat`（如 `purifying` / `polluting` 基因），并通过 `water.SetContents(prepared, () => power.TrySupply(powerUse))` 原子提交。

## 收获生成与内置专用模块

存在尚未放入收获盘的溢出物品（`slot == -1`）时周期返回 `OutputBlocked`。成熟后按顺序执行：返还种子按 `seedCopiesMult` 伯努利取整缩放 → `factory.Create` → 继承基因 → `InitializeItem` → 应用 `IHarvestInfusionTreatment` → 调用 `IPlantProduceGene.ApplyToProduce`；多年生种子调用 `Refruit()`，其余销毁原种子。

| 模块 RID | 占格 / 价 | 效果摘要 |
| :--- | :---: | :--- |
| `ps::item/farm_module_smuggler` | 1×2 / 100 | 移除生长中种子的 `contraband` 分类 |
| `ps::item/farm_module_nutrifruit` | 1×4 / 150 | 性能 `-10`、效率 `-10`；营养果 `Count + 1` |
| `ps::item/farm_module_kotton_loom` | 1×4 / 200 | 性能 `-50`、效率 `-100`；棉花改产 `kotton_fabric` |
| `ps::item/farm_module_dream_cap` | 1×4 / 150 | 性能 `+15`、效率 `+15`；梦菇 `Count + 2` 并中和为可食用（去违禁） |
| `ps::item/farm_module_nightmare_cap` | 1×2 / 150 | 性能 `-33`、效率 `-50`、违禁 `3`；梦菇改产 `nightmare_cap` |
| `ps::item/farm_module_fillerweed_production` | 1×4 / 115 | 效率 `-25`；填充草 `Count = max(Count, BaseCount + 4)` 且不返还种子 |
| `ps::item/farm_module_hydroreed_filter` | 1×4 / 105 | 效率 `-15`；每块提供 `FilterYield = 1` 根水苇滤芯产出 |

`HydroponicDefinition` 开放 `AcceptManual`、`HarvestCountHandler` 与 `PrepareWaterCycleHandler` 三个 `HandlerSlot`。

## 编写自定义作物收获模块

<<< @/../examples/AgricultureGuide/CustomHarvestModule.cs

## 持久化

`HydroponicMachine` 持久化键为 `probablystolen::component/hydroponic`（版本 `1`），字段 `contents`（`slot == -1` 表示收获溢出暂存）与 `bayLevel`（`0..2`）。

## 相关页面

- [水培作物](/guide/agriculture/crops)
- [植物基因](/guide/agriculture/plant-genes)
- [查看 HydroponicDefinition 定义](/reference/api/probablyoverhaul-machines#hydroponicdefinition)
