# 饲料设备

自动喂食器与饲料粉碎仓统一由 **`LivestockFeedDispenser`**（实现 `IFeedDispenser`、`IFeedReceiver`、`IFeedTarget`）、**`IFeedBlender`** 与 **`EquipmentGrid`**（均位于 `ProbablyOverhaul.Agriculture`）提供，陆生围栏与循环水养殖机共用同一套饲料仓契约。

## 分仓与最大余数抽取（`LivestockFeedDispenser`）

- 总容量常量 `LivestockFeedDispenser.Capacity = 40_000` kcal；默认饱食目标 `TargetPercent = 85`（`TargetRatio = 0.85f`）。
- 内部按 `(FoodKind { Pellets, Industrial, Other, Meat }, Species)` 聚合存储热量：
  - `Meat` 由 `allowMeat` 放行；
  - `Other` 由 `allowPlants` 放行；
  - `Pellets` 与 `Industrial` 由 `allowFishFeed` 放行。
- `Draw(requested, allowMeat, allowPlants, allowFishFeed, consumer)` 使用**最大余数分配法**（余数相同时优先热量更高的仓位）按比例抽出 `min(available, requested)` kcal，无舍入损耗；若抽到与 `consumer` 同物种的 `Meat` 仓，返回的 `FeedPortion` 会置位 `SameSpecies = true` 并汇总该物种仓的 `CarriesPrions`。
- `TryStoreCuts(portions)` 以原子方式登记整批肉块热量（由调用方负责销毁物品）；`TryLoad(food)` 兼容按份扣耗的 `IPortionedFishFeed` 与普通整件食物。

## 自动喂食器（`ps::item/livestock_feed_dispenser`）

- `3×3`，基础价 `300`，分类 `allowed_in_cage`、`machine`、`feed_dispenser`。
- 内置 `6×4` 进料网格（可通过 `HusbandryEquipmentDefinition.AcceptsInputHandler` 定制准入），接受 `IGridAccessory`、`IHarvestableStock` 或带 `IItemCalories.Calories` 的物品。
- 执行 `IFeedBlender.Blend()` 时，先依次按 `StockHabitat.Land` 与 `StockHabitat.Water` 调用 `StockProcessing.Cut(..., feedAll: true, ...)` 将可屠宰动物切块并直接入仓，再把剩余普通食物经 `TryLoad` 倒入；开启 `AutoBlend` 后放入物品会立即处理其余项并在下一帧刷完刚放入项。

## 内置鱼料与常见副产物 RID

| 物品 RID | 占格 / 价 | 热量 / 说明 |
| :--- | :---: | :--- |
| `ps::item/industrial_fish_feed` | 2×2 / 100 | `5,000` kcal，`IsIndustrial = true`，`UnitValue = left / 50` |
| `ps::item/gutterflow_pellet` | 2×2 / 40 | `4,000` kcal，`IsIndustrial = false`，`UnitValue = left / 100`，支持 `IPelletPortions`（最小拆分 `1,000` kcal）；**`101-rev4`** 新增 `IBlendableIngredient`（按 `20 kcal/mL` 回溶为 `organic_waste`） |
| 陆生肉块 | 3×2～1×1 | `raw_meat`（1200 kcal）、`small_raw_meat`（550）、`morsel`（275）、`small_morsel`（140），`RouteToFishFeed = false` |
| 水产鱼片 | 3×2～1×1 | `large_fish_fillet`（900）、`fish_fillet`（400）、`small_fish_fillet`（200）、`tiny_fish_fillet`（100）、`eel_fillet`（500）、`small_eel_fillet`（250），`RouteToFishFeed = true` |
| 鱼杂与鱼子 | 2×1～1×1 | `fish_scrap`（动态价 `max(1, Round(kcal * 0.04))`，无 `food` 分类）；`caviar`（240 / 225 kcal）、`sturgeon_roe`（120 / 225 kcal） |
| 医疗副产物 | 1×2 / 24 | `tilapia_skin_graft`（`IDressingMaterial`，强度 `2`） |

## 持久化（均为版本 `1`）

- `LivestockFeedDispenser`：`probablystolen::component/feed_dispenser`（`bins`、`target`）。
- 粉碎开关：`probablystolen::component/feed_blender`（`auto`）。
- 进料网格：`probablystolen::component/husbandry_equipment_grid`。
- 鱼料包：`probablystolen::component/fish_feed`（`left`，归零时销毁）。

## 相关页面

- [屠宰与收获处理](/guide/livestock/processing)
- [鱼种与鱼苗](/guide/livestock/aquaculture/species)
- [循环水养殖机](/guide/livestock/aquaculture/ras)
