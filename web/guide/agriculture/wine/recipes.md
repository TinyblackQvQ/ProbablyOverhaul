# 酿酒配方

所有酿酒配方（`WineRecipe`，位于 `ProbablyOverhaul.Machines`）注册在 **`BuiltInFlows.WineRecipes`**（`ps::flow/wine_recipes`，紧随 `BuiltInFlows.ChemicalRecipes` 之后执行）。`WineRecipeWriter` 提供 `Register(recipe)`（同 ID 原位替换）、`RemoveWineRecipe(id)` 与快捷方法 `RegisterWineRecipe(id, order, matches, resolve)`。

## 匹配与解析顺序

1. 配方按 `Order` **稳定升序**排列（同 `Order` 保持注册顺序）。
2. `Matches` 中列出的每个物品 RID（`Kind == "item"`，不重复）都必须出现在 `input.Ingredients` 中，否则跳过记为 `MissingIngredients`。
3. 回调只能返回 `(WineStartResult.Started, 非空 WineBatch)`，或 `(MissingIngredients | InsufficientLiquid | RecipeDeclined, null)`。
4. **首个 `Started` 生效**；返回 `RecipeDeclined` 立即中止；否则任一候选返回过 `InsufficientLiquid` 即回报 `InsufficientLiquid`，否则回报 `MissingIngredients`。

## 核心类型

| 类型 | 关键成员 / 参数 | 说明 |
| :--- | :--- | :--- |
| `WineRecipeInput` | `Ingredients`、`Volume`、`Temperature`、`Chemicals`、`GetAmount(chemical)` | 传入解析回调的酒瓶当前状态只读快照 |
| `WineFermentation` | `(duration, power, initialScore, finishedScore, qualityTier, alcoholStrength, baseValue, ageValuePerDay = null, emptyValueAfterDiscard = null, isCounterfeit = false)` | 不可变发酵参数；提供 `With(...)` 复制微调 |
| `WineBatch` | `(wineId, fermentation, ingredientUse, product = null, onCommit = null)` | 单次发酵产出描述符（`wineId.Kind == "wine"`；`ingredientUse` 返回 `Keep`、`Consume` 或 `Return`） |
| `WineRecipeCatalog` | `Recipes`、`IsRequiredIngredient(itemId)` | 冻结后的只读配方表 |

## 原版评分与分档公式（`ProbablyOverhaul.Gameplay.WineRecipes`）

内置两条配方：`WineRecipes.CounterfeitRecipe`（`ps::wine_recipe/counterfeit`，`order = 0`，产 `ps::wine/gloomberry`）与 `WineRecipes.OrdinaryRecipe`（`ps::wine_recipe/vanilla`，`order = 65535`，产 `ps::wine/bloomberry`）。调用 `TryEvaluateVanilla(input, counterfeit, out fermentation)` 可复用原版算法：

1. 遍历 `IWineIngredient` 累计 `berries` 与分数：`c < 0 ? c + 1 : c`（`-2 → -1`、`-1 → 0`、`1 → +1`、`2 → +2`）。
2. 遍历 `IWineYeast` 读取 `power = yeast.Power`（以**最后一包**酵母为准，默认 `1`），记录 `hasYeast` 与 `hasIllegalYeast`。
3. 假酒要求 `hasIllegalYeast`，真酒要求 `berries > 0`；总液量须 **`>= 749,000 µL`**。
4. 水纯度加分 `EvaluateWaterScore(purityBp)`：`>=9900` 得 `+1`、`>=9800` 得 `0`、`>=9600` 得 `-1`、`>=9000` 得 `-2`、`<9000` 得 `-3`。
5. 总分 `score += (berries >= 2 ? 1 : 0) + (hasYeast ? 1 : 0) + waterScore`。
6. `CreateVanillaFermentation(counterfeit, score, power)`：`duration = 4`；假酒固定 `finishedScore = 3`、`alcoholStrength = 6`、`baseValue = 44`、`ageValuePerDay = null`（不可陈酿）；真酒 `baseValue = 100`、`ageValuePerDay = 3`，分档如下：

| `finishedScore` | `QualityTier` | 对应酒质档位 | 酒精强度 `alcoholStrength` | 倒空后瓶值 |
| :---: | :---: | :--- | :---: | :---: |
| `<= 0` | `0` | Undrinkable | `0` | `15` |
| `1` | `1` | Bucket Brew | `5` | 默认（`15`） |
| `2` | `2` | Homebrew | `6` | 默认 |
| `3..4` | `3` | Production Wine | `7` | 默认 |
| `5` | `4` | Reserve | `8` | 默认 |
| `>= 6` | `5` | Master Vintage | `9` | 默认 |

## 代码示例

<<< @/../examples/AgricultureGuide/RegisterWineRecipe.cs

## 相关页面

- [酒液与原料](/guide/agriculture/wine/ingredients)
- [酒瓶与酒架](/guide/agriculture/wine/bottles-and-racks)
- [查看酿酒注册流](/reference/flows/agriculture/wine)
- [查看 WineRecipe 定义](/reference/api/probablyoverhaul-machines#winerecipe)
