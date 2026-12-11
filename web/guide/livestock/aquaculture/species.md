# 鱼种与鱼苗

水产养殖隶属畜牧业分支，鱼种定义 **`FishSpeciesDefinition`**（位于 `ProbablyOverhaul.Agriculture`）注册在 **`AgricultureFlows.FishSpecies`**（`ps::flow/fish_species`，早于 `BuiltInFlows.Items`），随后用 `FishItems.Define(species, form, category)` 一键生成鱼卵（`Roe`）、鱼苗（`Fry`）与成鱼（`Fish`）三类物品定义。

## `FishSpeciesDefinition` 关键配置与槽位

- 构造参数：`(fish, roe, fry, days, weights, water, createStock = null, harvest = null)`，其中 `days`、`weights`、`water` 长度均为 `6`（对应阶段 `0..5`），且 `roe.HasValue` 与 `fry.HasValue` 须一致。
- 常用默认值：`GroupCount = 6`、`OldAge = 27`、`Upkeep = 2`、`GrowthCost = 1.2f`、`Efficiency = 0.9f`、`MaxHunger = 700`、`MaxHealth = 100`、`Waste = 0.5f`、`WasteSensitivity = 1`、`Remediation = 0`、`IgnoresWaste = false`、`Diet = Omnivore`（`Omnivore` / `Carnivore` / `Herbivore`）、`MeatGrowthBonus = 0`、`BreedChance = 0`、`BreedHungerRatio = 0.5f`、`StagePower = null`、`EggGramsPerNight = 0`、`FemaleOnly = false`。
- 公开 `9` 个 `HandlerSlot`：`CreateStock`、`CreateHarvest`、`GrowHandler`、`FeedHandler`、`AcceptsFeedItemHandler`、`LayEggsHandler`、`MoveHandler`、`WaterConditionHandler` 与 `TankTreatHandler`。

## 注册鱼种与三态物品

<<< @/../examples/LivestockGuide/RegisterFishSpecies.cs

## 成长、进食与水质伤害公式（`FishStock`）

- 留在 `IAquaticHabitat` 之外过夜的活体鱼苗与成鱼会直接死亡；鱼卵与鱼苗死亡直接销毁，成鱼死亡把 `MeatCalories` 锁入 `CarcassKcal`。
- **体重与可食热量**：`WeightGrams = BodyWeight(max(0, Grown - EggGrams * 2.5))`；`MeatCalories = (int)Clamp((double)(max(0, Eaten - EggGrams * 2.5) * Efficiency), 0, int.MaxValue)`。
- **热量消耗**：`Drain(age, gain) = WeightAt(age) / 100 * Upkeep * (Stage == 5 ? 0.5 : 1) + max(0, gain) * GrowthCost`。
- **成长进度**：要求 `Hunger >= 0.375 * MaxHunger`，每晚推进 `1 - 0.25 * IndustrialDiet + MeatGrowthBonus * MeatDiet`；鱼卵受成年饱食雄鱼受精后于 `Days[1]` 孵化，鱼苗于 `Days[2]` 拆分为 `Count` 条成鱼并均分状态。
- **进食顺序**：低于 `0.75 * MaxHunger` 时先抽喂食器至 `TargetRatio`，再于水箱内觅食至 `0.85 * MaxHunger`（尸体 → 散落/分份鱼料 → 体重 `<= 0.2 * WeightGrams` 的最小活体猎物）；连续两晚 `Hunger <= 0` 死亡。
- **断电与水质**：断电扣血 `0.34 * MaxHealth`；记 `s = max(0.01, WasteSensitivity)`、`harmful = 3 / s`、`lethal = 8 / s`，水量比 `< 0.5` 或（非 `IgnoresWaste` 且）废物率 `>= lethal` 直接死亡；无伤害且通电（且为鱼卵或 `Hunger >= 0.5 * MaxHunger`）恢复 `+0.1 * MaxHealth`。
- **分份颗粒接口**：`IPelletPortions : IRefillableFishFeed : IPortionedFishFeed` 配合 `PelletPortionActions` 支持对半拆分（`>= MinimumSplitCalories`）与合并整包。

## 内置 `6` 个鱼种对照

| 鱼种 RID（`ps::item/...`） | 卵 / 苗（卵价） | `Days` | `Weights`（g） | 需水量 `WaterNeeds`（mL） | 食性与关键参数 | 收获定制 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `tilapia` | `_roe` / `_fry`（30） | `0,1,3,5,8,13` | `0,0,50,200,450,600` | `100,100,100,350,750,1000` | 杂食，`BreedChance = 15`，`MeatGrowthBonus = 0.25` | 默认鱼片 |
| `gutter_tilapia` | `_roe` / `_fry`（15） | `0,1,3,6,10,16` | 同上 | 同上 | 同上 + `OldAge = 33`，`Eff = 0.85`，`Rem = 0.5`，`IgnoresWaste` | `pelletProof: true` |
| `graft_tilapia` | `_roe` / `_fry`（60） | `0,1,3,5,8,13` | 同上 | 同上 | 同上 + `Eff = 0.7`，`Waste = 1`，`WasteSens = 2`（未受精卵可作医疗敷料，强度 `3`） | `gramsPerGraft: 200` |
| `eel` | 无 | `0,0,0,5,10,18` | `0,0,150,600,1400,2400` | `0,0,200,600,1200,2000` | 肉食，`OldAge = 36`，`Upkeep = 3`，`HP = 120`，`Hunger = 800`，`Waste = 2` | `eelCuts: true` |
| `electric_eel` | 无 | 同上 | 同上 | 同上 | 同上 + `Upkeep = 5.25`，`Hunger = 1200`，`Eff = 0.75`，`StagePower = [0,0,1,2,3,3]` | `eelCuts: true` |
| `sturgeon` | 无 | `0,0,0,10,18,34` | `0,0,500,1500,3500,5000` | `0,0,500,1500,3000,4000` | 肉食，`OldAge = 80`，`HP = 150`，`FemaleOnly`，`EggGramsPerNight = 40` | 鱼子酱 + 鱼片 |

## 持久化

`FishStock`：`probablystolen::component/fish`（版本 `1`，完整 `FishState` JSON，读档要求 `Health != null`）。

## 相关页面

- [循环水养殖机](/guide/livestock/aquaculture/ras)
- [屠宰与收获处理](/guide/livestock/processing)
- [饲料设备](/guide/livestock/feeding)
- [查看水产养殖注册流](/reference/flows/agriculture/aquaculture)
