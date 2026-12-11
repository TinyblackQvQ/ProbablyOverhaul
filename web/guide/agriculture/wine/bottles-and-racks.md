# 酒瓶与酒架

本页说明发酵容器 **`WineBottle`** / **`WineBottleDefinition`**（`ps::item/wine_bottle`）与陈酿设备 **`WineRackDefinition`**（`ps::item/wine_rack`，均位于 `ProbablyOverhaul.Machines`）。

## 酒瓶生命周期（`WineStage`）

```mermaid
flowchart LR
    Prep["Preparing\n允许倒液与投入原料/酵母"] -->|"TryStartFermentation"| Ferm["Fermenting\n清空原液并封存 pendingProduct"]
    Ferm -->|"AdvanceNight 剩余进度归零"| Fin["Finished\n注入酒液，每晚自动陈酿 +1 天"]
    Fin -->|"饮尽 / 倒弃 / 整瓶倾倒"| Prep
```

- 内置 `ps::item/wine_bottle`（`1×4`，新瓶基础价 `12`，容量 `750,000 µL`，`6×2` 原料格）由 `WineRecipes.CreateBottle(id, shape, context, stageCategories)` 创建。
- **阶段分类**：`Preparing` 挂 `household_good`；`Finished` 且 `AlcoholStrength > 0` 挂 `substance`、`alcohol`；可饮用、非假酒且 `QualityTier >= 4` 挂 `luxury_item`；假酒成品挂 `contraband` 等级 `2`。
- **启动发酵回调顺序**：`MarkDataChanged` → `UpdateStageCategories` → `IWineYeast.OnFermentationCommit` → 归还 / 销毁原料 → `batch.OnCommit`。
- **过夜推进**：`Fermenting` 状态下每晚减去 `FermentationPower`（显示剩余天数 `1 + (FermentationRemaining - 1) / FermentationPower`）；归零时要求容器为空并注入 `pendingProduct`。`Finished` 且 `AgeValuePerDay.HasValue` 时自动调用 `AdvanceAge(1)`。
- **酒精度与倾倒**：`AcceptsPour` 仅在 `Preparing` 为 `true`；`RequiresWholePour` 在 `Finished` 为 `true`。`AlcoholStrength` 按剩余酒精占比线性缩放。饮尽、倒弃或整瓶倒出后重置为 `Preparing` 且空瓶价值变为 **`15`**（倒掉不可饮用酒使用 `EmptyValueAfterDiscard ?? 15`）。

### 陈酿与估值公式

- `BaseValue`：未完成时取 `reusedBottleValue ?? DefaultUnitValue`（新瓶 `12` / 复用瓶 `15`）；完成后为 `baseValue + AgeDays * max(0, AgeValuePerDay ?? 0)`（饱和上限 `long.MaxValue`）。
- `UnitValue`：完成后应用 `QualityValueModifier`（银行家舍入 `ToEven`），假酒修正为 `0`，真酒默认修正表 `DefaultQualityValueModifier`：

| `QualityTier` | `<= 0` | `1` | `2` | `3` | `4` | `>= 5` |
| :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| 价值修正 | `-100%` | `-15%` | `0%` | `+25%` | `+50%` | `+75%` |

`WineBottleDefinition` 公开 `IngredientInputHandler`、`DefaultProduct`、`UpdateStageCategories` 与 `QualityValueModifier` 四个 `HandlerSlot`。

## 陈酿酒架（`ps::item/wine_rack`）

`3×3`，基础价 `350`，`basePower = 24`，共 `61` 格：`0` 电池槽（`IItemPower`）、`1..35` 模块仓（`7×5`，仅 `IMachineModule`，仓位等级 `0..2`）、`36..59` 酒瓶区（`6×4`，最多放 `6` 瓶 `1×4` 酒瓶）、`60` 便签槽（内置接受 `ps::item/postit`）。

- **耗电**：`efficient = basePower - (basePower * stats.Efficiency / 2) / 100`，`PowerDraw = Clamp(efficient - basePower * stats.Performance / 2 / 100, 1, int.MaxValue)`。
- **每晚额外陈酿天数**：仅在过夜结算、至少含 `1` 瓶符合 `AcceptsBottle`（默认已完成且非假酒）且电量充足时触发，调用 `AgeBottle(bottle, days)`，其中 `days = 1 + max(0, stats.Quality) / 125`（与酒瓶自身的 `+1` 天叠加）。
- `WineRackDefinition` 公开 `AcceptsManual`、`AcceptsBottle` 与 `AgeBottle` 三个 `HandlerSlot`。

## 持久化

- `WineBottle`：`probablystolen::component/wine_bottle`（**版本 `5`**），字段 `stage`、`remaining`、`power`、`score`、`counterfeit`、`age`（`ulong`）、`emptyValue`、`recipe`、`resultWine`、`ingredients`、`originalAlcohol`、`pendingLiquid`、`fermentation`。
- 酒架：`probablystolen::component/workstation_slots`（版本 `1`）。

## 相关页面

- [酒液与原料](/guide/agriculture/wine/ingredients)
- [酿酒配方](/guide/agriculture/wine/recipes)
- [查看 WineBottleDefinition 定义](/reference/api/probablyoverhaul-machines#winebottledefinition)
