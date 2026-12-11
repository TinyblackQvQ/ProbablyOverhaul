# 物质孔径

净水体系中的所有过滤设备（进水滤芯与过夜净水器）都依赖 `BuiltInFlows.WaterTreatments`（`ps::flow/water_treatments`，顺序紧随 `Chemicals` 之后）发布的 `WaterTreatmentCatalog`。每条 `WaterTreatmentRule` 绑定一种化学物质，声明它的颗粒孔径、滤芯单步磨损以及在净水器中的去除规则。

查询孔径时，`WaterTreatmentCatalog.GetParticleSize(chemical)` 优先读取已注册的 `WaterTreatmentRule.ParticleSize`，找不到时回退到 `Chemical.ParticleSize`。

## `WaterTreatmentRule` 全部可配置项

所有属性均在 `WaterTreatments` 阶段冻结前可写：

| 参数 / 属性 | 类型 | 默认值 | 校验规则 | 作用 |
| :--- | :--- | :--- | :--- | :--- |
| `id` | `ResourceId` | 必填 | `Kind == "water_treatment"` | 规则唯一标识 |
| `chemicalId` | `ResourceId` | 必填 | `Kind == "chemical"` | 绑定的目标化学物质 |
| `ParticleSize` | `int` | 必填 | `>= 0` | 颗粒孔径；标准滤芯会筛出 `ParticleSize >= minimumParticleSize` 的物质 |
| `PurifierFloorBasisPoints` | `int` | `0` | `0..10000` | 净水器关联的纯度底线元数据（万分比） |
| `RemoveLast` | `bool` | `false` | — | 是否归为抗性/末尾去除物质；`GetResistantChemicals()` 与净水器 `PriorityGroups` 分组模式依据此字段延后处理 |
| `PurifierOnly` | `bool` | `false` | — | `101-rev4` 新增：在净水器 `OthersThenPurifierOnly` 模式下延后到主要污染物扣除完毕后再分配剩余预算 |
| `IncludedInPurifier` | `bool` | `true` | — | 是否进入 `CreatePurifierContaminants(...)` 默认净水器污染物列表 |
| `IncludedInStandardCartridges` | `bool` | `true` | — | 是否进入 `CreateCartridgeRules(...)` 默认标准滤芯规则列表 |
| `CartridgeStep` | `int` | `1000` | `> 0` | 滤芯每消耗一次耐久对应的过滤步长（`µL`） |
| `CartridgeCost` | `int` | `2` | `>= 0` | 每过滤一个步长扣除的滤芯耐久点数 |
| `CartridgeFloor` | `double` | `0` | `0..1` | 滤芯保留比例下限；可去除量为 `available - (int)(available × CartridgeFloor)` |
| `CartridgeStepHandler` | `HandlerSlot` | 默认步进算法 | — | 接收 `WaterCartridgeStepContext`，返回 `WaterCartridgeStepResult(requested, step, cost)`，用于自定义磨损曲线 |

## 默认滤芯步进公式

1. `removable = available - (int)(available × CartridgeFloor)`。
2. 当 `CartridgeCost == 0` 时，直接请求移除全部 `removable`。
3. 否则计算可执行步数：`steps = min(ceil(removable / CartridgeStep), ceil(remainingDurability / CartridgeCost))`，请求移除量为 `min(removable, steps × CartridgeStep)`。

## 代码示例

### 注册基础孔径规则

<<< @/../examples/ChemistryGuide/QuickWaterTreatment.cs

### 进阶：替换滤芯单步磨损逻辑

需要自定义消耗曲线时，在同一次 `WaterTreatments` 注册回调中替换 `rule.CartridgeStepHandler`：

<<< @/../examples/ChemistryGuide/CustomCartridgeStep.cs

## 常见内置物质孔径参考

内置规则注册在 `ps::water_treatment/<id>`，全部启用 `includedInPurifier: true`；唯独 `microbe` 设为 `includedInStandardCartridges: false`（物理滤芯不直接除菌，由紫外线灯或高温处理）。

| 化学物质 | 孔径 `ParticleSize` | `RemoveLast` | `101-rev4` `PurifierOnly` | 滤芯 `(Step, Cost, Floor)` |
| :--- | :---: | :---: | :---: | :--- |
| `physical_contaminant` | `100` | 否 | 否 | `(1500, 2, 0.0016)` |
| `microbe` | `50` | 否 | 否 | 不进入标准滤芯 |
| `organic_waste` | `40` | 否 | 否 | `(1000, 1, 0.0016)` |
| `mineral` | `30` | 是 | 否 | `(2000, 1, 0.0016)` |
| `microplastic` | `25` | 否 | 否 | `(1500, 2, 0.002)` |
| `heavy_metal` | `12` | 是 | 是 | `(1000, 2, 0)` |
| `alcohol` | `10` | 否 | 否 | `(1000, 2, 0)` |
| `chemical_contaminant` | `2` | 是 | 是 | `(1000, 2, 0)` |
| `plant_matter` / `dream_cap_mush` / `debris` | `200` | 否 | 否 | `(1000, 2, 0)` |
| 其余小分子提取物与药剂 | `5` | 否 | 否 | `(1000, 2, 0)` |

`101-rev4` 还补充了 `char`、`sulfur`、`black_powder`（孔径 `30`）以及 `saltpeter`、`catalytic_culture`（孔径 `5`）。

以标准滤芯 `minimumParticleSize = 22` 为例，结合上表可直接看出：它能拦下 `physical_contaminant`（`100`）、`organic_waste`（`40`）、`mineral`（`30`）与 `microplastic`（`25`），跳过 `microbe`（未纳入标准滤芯），同时放行 `heavy_metal`（`12`）与 `chemical_contaminant`（`2`）。

## 相关索引与定义

- [查看 BuiltInFlows.WaterTreatments 注册流](/reference/flows/chemistry/purifier)
- [查看 WaterTreatmentRule 定义](/reference/api/probablyoverhaul-gameplay#watertreatmentrule)
- [查看 WaterTreatmentCatalog 定义](/reference/api/probablyoverhaul-gameplay#watertreatmentcatalog)
- [查看已有的全部化学物质](/reference/catalog/chemicals)

下一节：[净水：过滤器](/guide/chemistry/purifier/filters)
