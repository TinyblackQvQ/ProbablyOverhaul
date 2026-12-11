# 配方反应

除了沸腾与凝固，物质之间的化学转化由 `ChemicalScheduler` 按轮次调度执行。所有配方在 `BuiltInFlows.ChemicalRecipes` 阶段注册（排在 `Items` 之后）。

## 调度节拍与匹配规则

| 调度属性（`ChemicalScheduler`） | 默认值 | 说明 |
| :--- | :--- | :--- |
| `BaseDuration` | `1.0` s | 单轮反应的基础时间间隔 |
| `Speed` | `1.0` | 全局模拟倍率；实际间隔为 `BaseDuration / Speed` |
| `MaximumRoundsPerUpdate` | `1` | 单次更新最多连续执行的轮数（范围 `1..64`） |

每一轮 `CalculateNext` 都会按 **`Order` 从小到大**（相同 `Order` 保持注册顺序）**依次遍历全部配方**，命中前一条后仍会继续评估下一条。单个配方在满足以下两个条件时触发：

1. **温度匹配**：`EntryTemperature` 为 `null`，或满足设定的比较关系（`Less`、`LessOrEqual`、`Equal`、`MoreOrEqual`、`More`；`Equal` 容差为 `0.0001 °C`）。
2. **成分匹配**：`EntryComponents` 中的每一种化学物质当前含量都大于 `0`（空数组表示始终通过成分检查）。

若整轮遍历没有任何写入发生，容器的 `NeedsReaction` 标记会置为 `false` 暂停轮询，直到下次成分或温度变化时重新激活。

## 两种注册写法

### 1. 声明式定量配方（`ReactionFormula`）

适合固定化学计量比的合成反应，支持配置单轮最大批次数和每批次热效应：

| 参数 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `inputs` | `ChemicalAmount[]` | 必填 | 单批次消耗的原料数组（每项数量 `> 0`） |
| `outputs` | `ChemicalAmount[]` | 必填 | 单批次生成的产物数组（每项数量 `> 0`） |
| `maximumBatchesPerRound` | `int` | `1` | 每轮最多执行多少个整批次 |
| `energyMillijoulesPerBatch` | `long` | `0` | 每批次附加的热能变化（正值放热升温，负值吸热降温） |

每轮实际批次数为 `min(maximumBatchesPerRound, floor(现有量_i / 需求量_i))`。

<<< @/../examples/ChemistryGuide/ChemistryGuideContent.cs#recipe-formula

### 2. 回调式动态配方（`ChemicalRecipe`）

适合按比例衰减、受溶剂浓度影响产率，或需要按温度分档处理（如高温瞬间杀菌）的反应。回调参数 `LiquidReaction` 提供 `GetAmount`、`SetAmount`、`AddAmount`、`TryConsume`、`TryConvert` 与 `AddEnergyMillijoules` 等写入方法：

<<< @/../examples/ChemistryGuide/ChemistryGuideContent.cs#recipe-callback

已有配方在 `OnPostRegister(BuiltInFlows.ChemicalRecipes, ...)` 阶段可通过 `Order`、`EntryTemperature`、`SetEntryComponents(...)` 与 `Handler` 槽位进行调整，也可以调用 `RemoveChemicalRecipe(id)` 移除。

## 预期运行结果

假设容器在 `75 °C` 下装有 `10,000 µL` `herbal_sap` 与 `3,000 µL` `alcohol`：

1. 因为 `SapConcentrate` 的 `Order = 45` 小于 `ResinSynthesis` 的 `Order = 60`，先执行 `SapConcentrate`：消耗 `10,000 / 10 = 1,000 µL` `herbal_sap`，生成 `400 µL` `herbal_resin`。此时剩余 `9,000 µL` `herbal_sap`、`3,000 µL` `alcohol`、`400 µL` `herbal_resin`。
2. 同轮继续执行 `ResinSynthesis`（要求 `>= 60 °C`）：原料足够 `min(5, floor(9000 / 1000), floor(3000 / 500)) = 5` 批，消耗 `5,000 µL` `herbal_sap` 与 `2,500 µL` `alcohol`，生成 `3,000 µL` `herbal_resin`，并吸收 `5 × 12,000 = 60,000 mJ` 热量使溶液略微降温。
3. 第一轮结束后容器内为 `4,000 µL` `herbal_sap`、`500 µL` `alcohol` 与 `3,400 µL` `herbal_resin`。

## 部分内置反应顺序示例

| `Order` | 配方 RID | 温度条件 | 行为摘要 |
| ---: | :--- | :--- | :--- |
| `0` | `ps::chemical_recipe/microbe_heat` | `>= 70 °C` | `>= 100 °C` 清零微生物；否则每轮保留 `80%` |
| `20` | `ps::chemical_recipe/organic_waste_heat` | `>= 80 °C` | `>= 100 °C` 全量转化，否则每轮消耗 `ceil(15%)`，其中 `33%` 转为 `physical_contaminant` |
| `30` | `ps::chemical_recipe/dream_cap_mush_reaction` | `>= 40 °C` | 需 `alcohol` 参与；每轮处理 `max(2000, round(10%))`，按酒精比例计算产率（最高 `50%`） |
| `200` | `ps::chemical_recipe/chlorine` | 无 | 每轮投加至多 `15,000 µL` 氯，按 `5.1×` 预算清除化学污染物（至 `0.7%` 稳态底线）与微生物 |

## 相关索引与定义

- [查看已有的全部化学反应](/reference/catalog/chemicals#reactions)
- [查看 ChemicalRecipe 定义](/reference/api/probablyoverhaul-chemistry#chemicalrecipe)
- [查看 ReactionFormula 定义](/reference/api/probablyoverhaul-chemistry#reactionformula)
- [查看 LiquidReaction 上下文方法](/reference/api/probablyoverhaul-chemistry#liquidreaction)
- [查看化学与液体注册流](/reference/flows/chemistry/)

下一节：[化学机器：搅拌机](/guide/chemistry/machines/blender)
