# 水培作物

水培作物配置由 **`HydroponicCrop`** 与 **`HydroponicCropDefinition`**（位于 `ProbablyOverhaul.Machines`）描述，在 **`AgricultureFlows.HydroponicCrops`**（`ps::flow/hydroponic_crops`，早于 `BuiltInFlows.Items`）注册，ID 的 `Kind` 固定为 `"hydroponic_crop"`。

## `HydroponicCrop` 可配置项

| 参数 / 属性 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `harvestItem` | `ResourceId` | 必填 | 默认收获物品 ID（`Kind == "item"`） |
| `growthRequired` | `int` | 必填 | 首次成熟所需生长进度（`> 0`） |
| `harvestCount` | `int` | 必填 | 标准产出数量（上限 `MaxStandardHarvestCount = 1024`） |
| `waterMillilitresPerNight` | `int` | 必填 | 每晚消耗液量（毫升），内部换算为 `WaterPerNight`（`µL`） |
| `harvest` | `Func<HydroponicHarvestContext, IReadOnlyList<HydroponicHarvestOutput>>` | `null` | 可选自定义收获回调，支持多产物与分级初始化 |
| `customHarvestLimit` | `int` | `54` | 自定义收获单次总件数与分组数硬上限 |
| `nutrientLevel` / `nutrientRange` | `int` | `50` / `50` | 理想矿物质浓度中心与容差带 `[Level - Range, Level + Range]`（相对纯水万分比） |
| `mineralUsePerStep` | `int` | `50` | 每个生长步长消耗的矿物质微升数 |
| `startingHealth` | `int` | `100` | 初始健康百分比（`1..100`） |
| `contaminantEffect` / `contaminantSensitivity` | `double` | `1` / `1` | 污染物扣血倍率与有效浓度敏感度 |
| `refruitRequired` | `int?` | `null` | 多年生再次结果所需进度（见下方基因表达说明） |
| `returnsSeeds` | `bool` | `false` | 是否返还种子（决定 `PlantGeneGroups.SeedYield` 基因能否写入） |
| `producesDurableGoods` | `bool` | `false` | 是否产出耐用品（决定 `IPlantDurabilityGene` 能否写入） |

::: tip 携带基因组时的多年生判定
当 `ItemHydroponicSeed` 绑定了 `IPlantGeneHost` 时，`Crop` 随 `genome.Revision` 惰性重算：`RefruitRequired` **仅取决于**基因组是否包含 `IPerennialPlantGene`。存在该基因时，若 `BaseCrop.RefruitRequired > 0` 则沿用并按 `1 / growthMult` 缩放，否则取 `max(1, Round_ToEven(GrowthRequired * 0.5))`；不存在时即使 `BaseCrop.RefruitRequired > 0` 也会输出 `0`。未绑定基因组的种子直接使用 `BaseCrop`。
:::

## 注册作物与种子

<<< @/../examples/AgricultureGuide/RegisterHydroponicCrop.cs

需要随生长阶段切换冠层贴图时，在种子定义上挂载共享组件 `new PlantCanopy(growingSprite, ripeningSprite)`（多年生作物在 `Progress >= TargetProgress * 4 / 5` 时切换至 `Ripening`）。

## 运行期修改物种与收获性状

- `IEditableHydroponicSeed.SetBaseCrop(crop)` 可替换单颗种子的基础物种；若包含新的自定义 `harvest` 委托，该 `HydroponicCrop` 实例必须按引用相等预先登记在 `AgricultureFlows.HydroponicCrops` 中，以便存档序列化。
- 收获成品的常用公开接口：`ISizedProduce`（`Small` / `Normal` / `Large` / `Huge`，放入容器前设置）、`IBloomberryFruit`（`SetGrade(condition, visualVariant)`）、`IMealCap`（`MakeEdible()` 转为食物并清零违禁）、`IHarvestFilterCapacity`（重设水苇滤芯容量）、`IHarvestBaseComposition` / `IHarvestCompositionModifiers`（修改注入底液）。
- **注入与效价结算**：各 `IPlantInfusionGene` 按 `Round(Microlitres * rank^0.75)` 加入对应化学成分（先经 `IHarvestInfusionTreatment` 转换或中和），再把底液与注入合计乘以 `potency = prod(max(0.0001, 1 + (Multiplier - 1) * rank^0.75))`；违禁等级取自身与未中和 `IRestrictedPlantInfusion` 的最大值。

## 内置 `7` 种作物对照

| 种子 RID | 占格 / 价 | 收获物 | 生长 / 再果 | 基础数 | 耗水（mL） | 矿物质带 | `ReturnsSeeds` | 初始基因 |
| :--- | :---: | :--- | :---: | ---: | ---: | :---: | :---: | :--- |
| `ps::item/bloomberry_seed` | 1×1 / 40 | `wine_berry` | 18 / 10 | 8 | 100 | 200 ± 75 | `100-rev13` 否 / `101-rev4` 是 | `perennial` 1、`edible` 1 |
| `ps::item/coffee_bean` | 1×1 / 28 | `coffee_bean` | 21 / — | 8 | 100 | 250 ± 75 | 否 | `production_caffeine` 1、`production_coffee_mush` 1、`potent` 1 |
| `ps::item/nutrifruit_seed` | 1×1 / 40 | `nutrifruit` | 23 / — | 5 | 100 | 150 ± 100 | 是 | `complex_genome` 2、`fast_grower` 2、`nutritious` 1、`bountiful` 2、`hardy` 1、`infertile` 10 |
| `ps::item/kotton_seed` | 1×1 / 20 | `kotton_fiber` | 32 / — | 9 | 176 | 350 ± 150 | 是 | `bountiful` 3、`thirsty` 2、`frail` 2、`slow_grower` 1 |
| `ps::item/dream_cap_seed` | 1×1 / 24 | `dream_cap` | 28 / — | 8 | 100 | 250 ± 75 | 是 | `production_dream_cap_mush` 1、`weak` 1、`fertile` 1 |
| `ps::item/fillerweed_seed` | 1×1 / 9 | `fillerweed` | 11 / — | 4 | 287 | 100 ± 100 | 是 | `simple_genome` 2、`edible` 1、`unappetizing` 1、`hardy` 3、`bountiful` 2、`fast_grower` 2、`thirsty` 3、`nutrient_poor` 2 |
| `ps::item/hydroreed_seed` | 1×1 / 20 | `hydroreed_filter` | 18 / — | 0 | 20 | 100 ± 100 | 是（耐用品） | `purifying` 4、`dense` 1、`hardy` 1 |

`bloomberry_seed` 在 `101-rev4` 收获时额外返还 `1` 颗 `ps::item/bloomberry_seed`（`100-rev13` 仅产出 `wine_berry`）。

## 持久化

- `ItemHydroponicSeed`：`probablystolen::component/hydroponic_seed`（版本 `1`），字段 `target`、`progress`、`established`、`health`，替换物种时附带 `species`（注册 RID）或内联 `crop`。
- 注入成分覆盖：`ps::component/harvest_infusion`（版本 `1`）；仅持久化 `SetBaseComposition` 与处理映射，运行期委托修改器不落盘。
- 尺寸化农作物：`probablystolen::component/crop_produce`（版本 `1`），字段 `form`、`rotation`。

## 相关页面

- [植物基因](/guide/agriculture/plant-genes)
- [水培机与营养液](/guide/agriculture/hydroponics-machine)
- [酒液与原料](/guide/agriculture/wine/ingredients)
- [查看水培注册流](/reference/flows/agriculture/hydroponics)
