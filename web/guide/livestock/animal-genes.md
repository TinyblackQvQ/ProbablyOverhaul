# 动物基因

与植物的单倍体等级不同，动物采用**二倍体数量性状**模型（`AnimalAlleles`：`A` 与 `B` 两条等位基因，表达值 `Expressed = (A + B) / 2`）。所有动物基因（`IAnimalGene` / `AnimalGene`，位于 `ProbablyOverhaul.Agriculture`）在 **`AgricultureFlows.AnimalGenes`**（`ps::flow/animal_genes`，早于 `BuiltInFlows.Items`）注册，ID 的 `Kind` 固定为 `"animal_gene"`。

## 注册动物基因

框架内置 `AnimalGeneEntries` 适配器，支持在**注册式**与**生成式**写法间自由切换：

<CodeMode>
<template #manual>

<<< @/../examples/LivestockGuide/RegisterAnimalGene.cs

</template>
<template #entry>

sealed 的 `AnimalGene` 没有单参构造函数，使用静态工厂方法标注 `[ContentEntry]`；自定义 `IQuantitativeAnimalGene` 类型可直接标注在类上：

<<< @/../examples/LivestockGuide/WoolYieldGene.cs

<<< @/../examples/LivestockGuide/CoatThicknessGene.cs

</template>
</CodeMode>

## `AnimalTrait` 与 `AnimalGenome` 公式

- **最终生效值**：`Value = (Expressed + Bonus) * (1 + BonusPercent + TemporaryPercent.Value)`。其中 `TemporaryPercent` 为惰性创建的 `IModifiableProperty<float>`（加法合并，不持久化，改动自动触发 `MarkDataChanged()`），[繁殖与血清](/guide/livestock/breeding) 中的 `AnimalIngester` 即写入此处。
- **新个体初始化（`AnimalGenome.Initialize`）**：每条等位基因按三角分布 `baseValue * (0.5 + (r1 + r2) * 0.5)` 抽样，落在 `[0.5 × base, 1.5 × base)`。
- **遗传（`Inherit(mother, father)`）**：从父母双方各以 `50%` 概率抽取 `A` 或 `B`，并分别传入 `AnimalGenome.Mutate(value, baseline)`。
- **突变（`Mutate`）**：`15%` 概率触发；偏离基准值越远阻力越大并带轻微回归趋势：
  - `resistance = 1 - 1 / (1 + 2 * |value - baseline| / baseline)`
  - `range = 0.08 * (1 - resistance) * (5% 概率取 3，否则取 1)`
  - `delta = Uniform(-1, 1) * range - sign(value - baseline) * range * 0.25 * resistance`
  - 结果为 `max(0.01, value * (1 + delta))`。
- **基因扫描高亮（`AnimalAlleleRow`）**：当查看者持有 `GeneScanner.Readout` 时在提示行末尾追加 `(a / b)`；高于基准 `+5%` 绿（`higherIsBetter == true`）或红（`false`），低于 `-5%` 反向，区间 `[0.95, 1.05]` 显示青色 `#9EE8E8`。

## 内置 `7` 个动物基因

| 常量 | RID | 基准值 `BaseValue` |
| :--- | :--- | ---: |
| `Rat.Growth` | `ps::animal_gene/growth_rate` | `1` |
| `Rat.HungerRate` | `ps::animal_gene/hunger_rate` | `65` |
| `Rat.Fertility` | `ps::animal_gene/fertility` | `50` |
| `Rat.Litter` | `ps::animal_gene/litter_size` | `3` |
| `Rat.Immunity` | `ps::animal_gene/immunity` | `30` |
| `Rat.MaxHealth` | `ps::animal_gene/max_health` | `100` |
| `Rat.Longevity` | `ps::animal_gene/longevity` | `1` |

## 持久化

`AnimalGenome`：`probablystolen::component/animal_genome`（版本 `1`），格式为 `{ "<geneFullId>": [A, B, Bonus, BonusPercent] }`。`TemporaryPercent` 不落盘，由运行期药物或效果重新施加。

## 相关页面

- [围栏与移动规则](/guide/livestock/enclosures)
- [繁殖与血清](/guide/livestock/breeding)
- [植物基因](/guide/agriculture/plant-genes)
- [查看基因与遗传注册流](/reference/flows/agriculture/genetics)
