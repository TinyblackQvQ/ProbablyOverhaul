# 化学物质

`Chemical` 描述一种单一纯物质的全部物理参数、相变去向、液色权重与扫描效果。所有物质都在 `BuiltInFlows.Chemicals` 阶段通过 `ChemicalWriter` 注册；该阶段早于 `WaterTreatments`、`FinishingRecipe.Definitions`、`Items` 与 `ChemicalRecipes`，确保下游都能安全引用同一个 `Chemical` 实例。

注册 ID 的 `Kind` 固定为 `"chemical"`，例如 `chemguide::chemical/herbal_sap`。

## 全部可配置项

基础热物性既可以在 `RegisterChemical(...)` 参数中直接传入，也可以在 `Chemicals` 阶段结束前通过属性补设。

### 基础标识与热物性

| 配置项 | 类型 | 默认值 | 校验规则 | 作用 |
| :--- | :--- | :--- | :--- | :--- |
| `Id` | `ResourceId` | 必填 | `Kind == "chemical"`，名称非空 | 全局唯一化学物质标识 |
| `Density` | `double` | `1.0` | 有限正数 `> 0` | 密度（`g/mL`）；用于计算体积热容及相变时的质量守恒体积换算 |
| `SpecificHeatCapacity` | `double` | `1.0` | 有限正数 `> 0` | 比热容（`J/(g·K)`）；与密度相乘得到体积热容 `Density × SpecificHeatCapacity`（`mJ/(µL·K)`） |
| `BoilingPoint` | `double?` | `null` | 有限数或 `null` | 沸点（`°C`）；设值后会加入挥发物集合，参与加热沸腾、蒸发器抽取与成型机干燥判定 |
| `FreezingPoint` | `double?` | `null` | 有限数或 `null` | 冰点（`°C`）；设值后会加入凝固物集合，参与降温相变 |
| `DecompositionTemperature` | `double?` | `null` | 有限数或 `null` | 分解温度元数据（`°C`），供配方或工具查询 |

### 相变潜热与产物去向

| 配置项 | 类型 | 默认值 | 校验规则 | 作用 |
| :--- | :--- | :--- | :--- | :--- |
| `LatentHeatOfVaporization` | `double?` | `null` | `null` 或有限数 `>= 0` | 汽化潜热（`J/g`）；留空时按 `540.0 × SpecificHeatCapacity` 自动推导 |
| `LatentHeatOfFusion` | `double?` | `null` | `null` 或有限数 `>= 0` | 熔化潜热（`J/g`）；留空时按 `80.0 × SpecificHeatCapacity` 自动推导 |
| `BoilingProduct` | `Chemical` | `null` | 同目录且无转换环 | 沸腾时转化生成的目标物质；按 `源密度 / 目标密度` 保持质量守恒 |
| `FreezingProduct` | `Chemical` | `null` | 同目录且无转换环 | 凝固时转化生成的目标物质；同样按密度比换算体积 |
| `DisappearOnBoiling` | `bool` | `true` | — | 未设置 `BoilingProduct` 时，沸腾后直接汽化散失 |
| `DisappearOnFreezing` | `bool` | `false` | — | 未设置 `FreezingProduct` 时，凝固后直接移除 |

### 过滤、扫描效果与液色

| 配置项 / 方法 | 参数与默认值 | 校验规则 | 作用 |
| :--- | :--- | :--- | :--- |
| `ParticleSize` | `int? = null` | `>= 0` | 默认物质孔径；未在 `BuiltInFlows.WaterTreatments` 登记专属规则时回退使用该值 |
| `SetScannerEffects(euphoria, toxicity)` | 默认均为 `0` | 有限数 `>= 0` | 每微升贡献的欣快度与毒性系数，供 `ps::item/chem_scanner` 汇总判定 |
| `SetLiquidColor(rgb, weight = 1)` | 默认 `0x67aaa5`，权重 `1` | `rgb` 为 `0x000000..0xffffff`，`weight > 0` | 容器混合液色的 RGB 值与加权权重 |

::: tip 化学扫描仪的阈值参考
使用 `ps::item/chem_scanner` 扫描液体或干品时，系统按 `Sum(含量 × 系数)` 汇总并分级：
- **毒性**：`>= 750` 显示 `Toxic`，`>= 1000` 显示 `Lethal (×N)`。
- **欣快度**：`>= 750` 为 `Weak`，`>= 1000` 为 `Mild`，`>= 1600` 为 `Strong`，`>= 2200` 为 `Extreme`。
- **特定物质**：`ps::chemical/synaprest >= 1000 µL` 显示 `Anti-addiction`；`ps::chemical/contraceptive >= 50 µL` 显示 `Contraceptive`。
:::

## 基础样例

注册一种可沸腾的草本汁液 `chemguide::chemical/herbal_sap`，最少只需指定沸点、密度与液色：

<CodeMode>
<template #manual>

<<< @/../examples/ChemistryGuide/QuickChemical.cs

</template>
<template #entry>

<<< @/../examples/SupplyPackEntryStyle/HerbalSapEntry.cs

`ChemicalEntries` 是绑定到 `BuiltInFlows.Chemicals` 的自定义适配器，完整实现见 [特性生成注册](/guide/recipes/content-entries)。

</template>
</CodeMode>

### 进阶：相变产物与扫描属性

需要联动气化产物 `herbal_vapor`、显式潜热、默认孔径或扫描仪系数时，按上表补充对应属性即可（本例同时登记后续配方章节用到的 `herbal_resin`，资源 ID 常量统一存放在 `examples/ChemistryGuide/ChemIds.cs`）：

<<< @/../examples/ChemistryGuide/ChemicalPhaseAndEffects.cs

## 注册后的计算结果

以 `chemguide::chemical/herbal_sap` 为例，框架会根据上述参数得出以下运行时特性：

- **体积热容**：`0.92 × 2.4 = 2.208 mJ/(µL·K)`。把 `10,000 µL` 汁液从 `20 °C` 加热到 `85 °C` 需要 `10,000 × 2.208 × 65 = 1,435,200 mJ`。
- **体积汽化潜热**：`420 × 0.92 = 386.4 mJ/µL`。因为显式设置了 `BoilingProduct = herbal_vapor`，沸腾时不会白白蒸发掉，每沸腾 `1,000 µL` 的 `herbal_sap`（密度 `0.92`）会按 `0.92 / 0.5 = 1.84` 换算生成 `1,840 µL` 的 `herbal_vapor`。
- **挥发物身份**：`BoilingPoint = 85` 让 `herbal_sap` 自动进入 `ChemicalCatalog.VolatileChemicals`；[蒸发器](/guide/chemistry/machines/evaporator) 可抽取它，[成型机](/guide/chemistry/machines/finisher) 在 `requiresDry: true` 时也会把它计入残余湿度。
- **视觉与扫描**：与等量水（`ColorWeight = 1`）混合时，`herbal_sap`（`ColorWeight = 2`）在 RGB 加权平均中占 `2/3` 比重；容器内达到 `2,000 µL` 时欣快度总值为 `2,000 × 0.4 = 800`，扫描仪会判定为 `Weak`。

## 相关索引与定义

- [查看已有的全部化学物质](/reference/catalog/chemicals)
- [查看 Chemical 类 API 定义](/reference/api/probablyoverhaul-chemistry#chemical)
- [查看 ChemicalWriter 写入器定义](/reference/api/probablyoverhaul-content#chemicalwriter)
- [查看化学与液体注册流](/reference/flows/chemistry/)

下一节：[化学反应：物品转换](/guide/chemistry/reactions/item-conversion)
