# 植物基因

植物采用单倍体等级列表 `(IPlantGene Gene, int Rank)`（`rank >= 1`；`0` 表示不携带）。所有植物基因在 **`AgricultureFlows.PlantGenes`**（`ps::flow/plant_genes`，位于 `Categories` 之后、`Items` 之前）注册，ID 的 `Kind` 固定为 `"plant_gene"`。

## 注册植物基因

框架内置 `PlantGeneEntries` 适配器（位于 `ProbablyOverhaul.Agriculture`），既可集中注册，也可通过 `[ContentEntry]` 按文件分散声明：

<CodeMode>
<template #manual>

<<< @/../examples/AgricultureGuide/RegisterPlantGene.cs

</template>
<template #entry>

<<< @/../examples/AgricultureGuide/SunburstGene.cs

别忘了在 `ContentMod.ConfigureRegistration` 中调用 `ContentEntries.AddTo(plan)`，详见 [生成式注册](/guide/recipes/content-entries)。

</template>
</CodeMode>

## 基因能力契约一览（`ProbablyOverhaul.Agriculture`）

所有基因继承 `IPlantGene : ICreatureGene`，公开只读 `int Complexity`：

| 接口 | 核心成员 | 作用 |
| :--- | :--- | :--- |
| `IPlantAttributeGene` | `Percent(PlantAttribute attribute, int rank)` | 返回属性百分比修正（`Growth`、`Yield`、`Water`、`Sensitivity`、`Calories`、`SeedCopies`、`Taste`） |
| `IPlantGenomeComplexity` | `OffsetPerRank` | 每级直接平移基因组复杂度（默认不可提取或写入） |
| `IPlantGrowthGene` | `GrowthSpeedMultiplier`、`HarvestQuantityMultiplier` | 同时按倍率影响生长周期与产量 |
| `IPerennialPlantGene` | 标记接口 | 启用收获后重新结果；`MaxRank` 默认 `1` |
| `IPlantProduceGene` / `IEdiblePlantGene` | `AppliesToSeedProduce`、`ApplyToProduce(product, rank)` | 对新收获成品执行后处理（`IEdiblePlantGene` 默认 `MaxRank = 1`） |
| `IPlantWaterGene` | `Bind(ChemicalCatalog catalog, int rank)` | 返回 `Action<LiquidReaction>`，在每次水培周期处理液体副本（随 `Revision` 变更重绑） |
| `IPlantDurabilityGene` | `DurabilityMultiplier` | 缩放耐用品作物（如水苇滤芯）的容量上限 |
| `IPlantResilienceGene` | `ContaminantSensitivity` | 缩放污染物敏感度 |
| `IPlantInfusionGene` / `IRestrictedPlantInfusion` | `Substance`、`Microlitres`（及 `ContrabandLevel`） | 向收获物注入化学成分并附带最高违禁等级 |
| `IPlantPotencyGene` | `Multiplier` | 倍增全部已注入化学成分（含基础底液中对应物质）的总量 |
| `IGroupedPlantGene` | `ConflictGroup` | 所属互斥分组；内置常量见 `PlantGeneGroups`（`growth`、`yield`、`taste`、`nutrition`、`resilience`、`seed_yield`、`water_use`、`potency`、`water_quality`） |
| `IPlantEditingRule` | `DiskColor`、`MaxRank`、`CanExtract`、`CanApply(seed)` | 覆写 DNA 光盘配色、等级上限与提取/写入条件 |

## 等级曲线、复杂度与冲突规则

- **内置等级曲线**：`Ranked(percent, rank) = max(-99.99, percent * rank^0.75)`。自定义 `IPlantAttributeGene.Percent` 返回值会直接参与连乘 `result *= 1 + percent / 100`（最低钳位 `0.000100016594`），需要递减曲线时请在实现内自行计算；`IPlantGrowthGene` 与 `IPlantResilienceGene` 由系统自动套用 `Ranked`。
- **基因组复杂度 `Complexity`**：对每个基因记 `delta = rank - initial`：降低或移除天生基因按 `|Complexity| * (-delta)` **增加**复杂度；提高或新增按 `Complexity * delta` 累加有符号值；再加上 `OffsetPerRank * rank`。未改动的种子复杂度等于 `sum(OffsetPerRank * rank)`。
- **兼容性强制校验**：同 `ConflictGroup` 互斥；`IPerennialPlantGene` 与任意降低 `SeedCopies` 的基因互斥；`IPlantPotencyGene` 要求种子已带 `IPlantInfusionGene`；`IPlantDurabilityGene` 要求 `ProducesDurableGoods == true`；`SeedYield` 组要求 `ReturnsSeeds == true`；自产种子作物（`HarvestItem == seedId`）禁止 `Taste`、`Nutrition` 与 `AppliesToSeedProduce == false` 的基因。

## 种子与成品绑定（`PlantGeneDefinition`）

- `BindSeed(builder, chemicals, crop)`：同时注册 `ICreatureGeneHost`、`IPlantGeneHost`、`IItemHydroponicSeed`、`IEditableHydroponicSeed` 及水处理钩子。
- `BindProduce(builder)`：只注册 `IHarvestedPlantTraits`，使成品保留基因显示与性状，但不被基因操纵仪当作种子接收。
- `IPlantGeneHost.Revision` 仅在基因列表或等级改动时递增，`SetHeat` 不递增它。

## 内置 `26` 个植物基因速览

`complex_genome`（`+4`）、`simple_genome`（`-4`）、`fast_grower` / `slow_grower`（`±25%`）、`bountiful` / `sparse`（`±20%`）、`delicious` / `unappetizing`（`±15%`）、`nutritious` / `nutrient_poor`（`±25%`）、`drought_resistant` / `thirsty`（`∓25%`）、`fertile` / `infertile`（`±25%`）、`frail`（`+30%` 敏感度）、`hardy`（`0.7×` 敏感度）、`perennial`（速度 `0.8×`、产量 `0.75×`）、`edible`（加 `food` 分类）、`potent` / `weak`（`1.25×` / `0.75×`）、`production_caffeine`（`2000 µL`）、`production_coffee_mush`（`10000 µL`）、`production_dream_cap_mush`（`2000 µL`，违禁 `2`）、`purifying`（按 `min(0.95, 0.1 * rank^0.75)` 净化非矿物质杂质为水）、`polluting`（按 `0.001 * rank^0.75` 将纯水污染为 `50%` 有机废物 / `35%` 微生物 / `15%` 物理杂质）、`dense`（`1.25×` 耐久容量）。

## 持久化

`PlantGenome` 持久化键为 `probablystolen::component/plant_genome`（版本 `1`），字段 `ranks`（`{ "<fullId>": rank }`）、`heat`，仅当初生性状与定义不同时写入 `initialRanks`。

## 相关页面

- [水培作物](/guide/agriculture/crops)
- [DNA 光盘与基因仪](/guide/agriculture/gene-tools)
- [查看基因与遗传注册流](/reference/flows/agriculture/genetics)
- [查看 IPlantGene 定义](/reference/api/probablyoverhaul-agriculture#iplantgene)
