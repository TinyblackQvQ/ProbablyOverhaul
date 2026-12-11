# 酒液与原料

酿酒作为农业的下游延伸，由**原料（`IWineIngredient`）**、**酵母（`IWineYeast`）**、**酒液合成规则**与**饮用契约（`IDrinkableAlcohol`）**组成。

## 核心契约

| 类型 | 命名空间 | 关键成员 | 说明 |
| :--- | :--- | :--- | :--- |
| `IWineIngredient` / `WineIngredient` | `ProbablyOverhaul.Machines` | `Condition`（任意 `int`） | 标记可投入酒瓶的酿造原料（如 `ps::item/wine_berry` 实现 `IBloomberryFruit : IWineIngredient`，品质档位为 `-2, -1, 1, 2`） |
| `IWineYeast` / `WineYeast` | `ProbablyOverhaul.Machines` | `Power`（`> 0`）、`Counterfeit`、`Reusable`、`OnFermentationCommit(bottle)` | 共享酵母组件，控制发酵速度、是否假酒以及发酵提交后是否保留 |
| `IDrinkableAlcohol` | `ProbablyOverhaul.Nutrition` | `TryDrink(out int strength)` | 供饮酒行为扣减份量并返回酒精强度 |
| `DrinkWine` | `ProbablyOverhaul.Gameplay` | 继承 `PlayerConsumable` | 当玩家存在 `ShopPlayerProperties.AlcoholDependence` 且 `AlcoholStrength > 0` 时可用，饮用后将 `DaysSinceAlcoholUse` 设为 `-strength` |

## 内置酵母与物品

| 物品 RID | 占格 / 价 | `Power` | 特性 |
| :--- | :---: | :---: | :--- |
| `ps::item/wine_yeast` | 1×2 / 10 | `2` | 标准酵母 |
| `ps::item/wine_superyeast` | 1×2 / 20 | `4` | 高速酵母 |
| `ps::item/wine_yeast_red` | 1×2 / 8 | `2` | `Counterfeit = true`，违禁等级 `1` |
| `ps::item/wine_yeast_infinite` | 2×2 / 250 | `2` | `Reusable = true`，发酵后保留 |

## 标准酒液化学构成

当酿酒配方未自定义 `WineBatch.Product` 时，框架按 `750,000 µL`（`750 mL`）生成默认酒液：

- `ps::chemical/alcohol`：`150,000 µL`
- `ps::chemical/wine_extract`：假酒固定 `6,000 µL`；真酒为 `3,000 * min(5, batch.QualityTier)` µL
- 假酒额外附加 `chemical_contaminant`：`6,000 µL`
- 其余稀释液按 `9800..9899` 万分比纯度拆分为 `water` 与杂质（杂质按 `10%` 微生物、`10%` 物理杂质、`30%` 化学杂质、`15%` 矿物质、`15%` 重金属、其余为有机废物分配）

## 代码示例

为自定义果实与酵母挂载契约：

<<< @/../examples/AgricultureGuide/CustomWineSupplies.cs

## 持久化

`WineIngredient` 持久化键为 `probablystolen::component/wine_ingredient`（版本 `1`），保存 `condition`（`wine_berry` 子类额外保存 `visualVariant`，范围 `0..2`）。

## 相关页面

- [酿酒配方](/guide/agriculture/wine/recipes)
- [酒瓶与酒架](/guide/agriculture/wine/bottles-and-racks)
- [水培作物](/guide/agriculture/crops)
- [查看酿酒注册流](/reference/flows/agriculture/wine)
