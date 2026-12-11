# 繁殖与血清

畜牧繁殖（`ILivestockBreeder`、`INewbornLivestock`、`LivestockMating`）与注射型临时药剂（`AnimalDrug`、`AnimalIngester`、`ILivestockSerum`）均位于 `ProbablyOverhaul.Agriculture`。

## 交配与妊娠流程

1. 调用 `LivestockMating.Pair(owner, area)`（须在主线程执行）：要求 `owner` 实现 `ILivestockBreeder` 且 `CanMate == true`。
2. 收集同围栏内同物种（`Species`）、异性且 `CanMate == true` 的居民，洗牌后逐一尝试配对，直到 `RemainingMatings` 归零（`Rat` 每晚最多 `3` 次，`Age >= 3` 且未死亡、未饥饿、未绝育、未怀孕）。
3. 受孕概率为 `min(animal.Fertility, mate.Fertility)`%（向整数截断）；成功时调用雌性的 `Conceive(male)`，无论成败双方都调用 `RecordMating()`。
4. **鼠类妊娠**：饥饿状态下每晚 `75%` 流产（`Miscarried = true`）；妊娠期 **`3` 晚**；胎数由 `genome[Rat.Litter].Value` 按小数概率向上进位后再加 `{-1, 0, +1}` 抖动（最低 `1`）；幼体经 `INewbornLivestock.InitializeOffspring(mother, sire)` 继承双亲等位基因并获初始饥饿值 `125`，通过 `area.PlaceWithOverflow(child)` 放置。

## 药物与临时基因修正（`AnimalIngester`）

`AnimalDrug(id, dailyLoss, name, params (ResourceId Gene, float Fraction)[] effects)` 定义一种可代谢药物。挂载在动物上的 `AnimalIngester` 按以下规则工作：

- **开关式幅度**：只要 `Amount(drug) > 0`，即向对应基因的 `trait.TemporaryPercent` 写入固定的 `effect.Fraction`；多次注射叠加的是剩余微升量，从而延长持续天数（`amount / dailyLoss` 天）。
- **日衰减**：每晚 `AdvanceDay()` 将每种活性药物扣除 `DailyLoss`（最低钳位到 `0`），归零时撤销对应 `TemporaryPercent` 修饰器。
- **引用匹配**：`Register(drug)` 须在挂载前（`Owner == null`）调用；`Accepts(drug)` 按注册时的 `AnimalDrug` 实例引用相等校验。

## 内置血清

两款内置血清均为 `1×2`、分类 `medical`、满瓶 `10` 剂、`UnitValue = 10 * Doses`（满瓶 `100`）、每剂注入 **`20 µL`**、`DailyLoss = 5 µL/天`（单剂持续 `4` 天）；对同类未满血清使用可转移剂量：

| 血清 RID | 药物 ID | 基因修正（`TemporaryPercent`） |
| :--- | :--- | :--- |
| `ps::item/serum_red` | `ps::chemical/livestock_steroid` | `Growth +0.20`、`Immunity -0.40`、`HungerRate +0.25` |
| `ps::item/serum_green` | `ps::chemical/livestock_immunity` | `Immunity +0.75`、`HungerRate +0.25` |

## 持久化（均为版本 `1`）

- `AnimalIngester`：`ps::component/ingester`（`{ "<drugFullId>": amount }`，读档校验未知药物 ID 与正整数）。
- 血清：`ps::component/serum`（`{ "doses": 0..10 }`）。

## 相关页面

- [动物基因](/guide/livestock/animal-genes)
- [围栏与移动规则](/guide/livestock/enclosures)
- [查看畜牧业注册流](/reference/flows/agriculture/husbandry)
