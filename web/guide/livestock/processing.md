# 屠宰与收获处理

动物保护标记、肉块切分、自动屠宰器、刀具与收获计数位于 `ProbablyOverhaul.Agriculture`，陆生与水产通过 `StockHabitat`（`Land` / `Water`）区分。

## 保护标记与切分契约

| 类型 | 关键成员 | 说明 |
| :--- | :--- | :--- |
| `AnimalIdentity`（`IAnimalMark`、`IHarvestProtection`） | `CustomName`、`Ink`（`Red / Purple / Green / Blue / Orange`）、`Protected` | 只要涂了色标或设置了自定义名称，`Protected` 即为 `true`，免受自动屠宰 |
| `IHarvestableStock` | `Habitat`、`Species`、`Weight`、`Age`、`Dead`、`Female`、`Kill()`、`CreateCuts(factory)` | `CreateCuts` 惰性产出新建的游离物品 |
| `ILandHarvestTraits` / `IAquaticHarvestTraits` / `IEggLayer` | 绝育/怀孕/生病/朊病毒 / `PelletProof` / `IsEggLayer` | 供自动屠宰器筛选与切分公式读取 |
| `MeatCut`（`IHarvestProduct`、`IHarvestProductState`） | `RouteToFishFeed`、`Species`、`CarriesPrions`、`PelletTainted`、`Calories`、`SetOrigin(...)` | 鱼料污染 `pelletTainted` 切换时自动移除或恢复 `food` 分类 |
| `StockBlade`（`IItemTargetTool`） | 构造 `(factory, clearsPlants = false)` | 击杀活体、把死体切分入原围栏与 `OverflowAreas` 并累加计数；`clearsPlants = true` 时（如 `hatchet`）可清除生长中水培种子 |
| `StockProcessing.Cut(...)` | 原子切分工具 | 当 `(feedAll || RouteToFishFeed) && 0 < kcal <= free` 时送入 `IFeedReceiver`，否则放 `tray` 或 `overflow`；失败回滚；仅 `Land` 累加 `HarvestLedger` |
| `HarvestLedger`（`IAnimalHarvestLedger`） | `HarvestLedger.Total`（`ps::player_property/husbandry/animals_butchered`） | 累计满 **`100`** 只后在开门时通过 `ps::story/husbandry/skinning_knife_reward` 发放 `ps::item/skinning_knife`（`4×1`，价 `100`） |

### 内置切分公式

- **`RatHarvest`（陆生）**：`w = max(0, Round(Weight))`（生病乘 `0.75`），贪心拆为 `raw_meat`（`400g`）、`small_raw_meat`（`200g`）、`morsel`（`100g`）、`small_morsel`（`50g`，余量 `> 0` 补 `1` 块）。
- **`FishHarvest`（水产）**：`tainted = !pelletProof && Eaten > 0 && PelletKcal / Eaten > 0.25f`；先产 `floor(EggGrams / 100)` 罐 `caviar` 与 `WeightGrams / gramsPerGraft` 份 `tilapia_skin_graft`；剩余热量（`Dead ? CarcassKcal : MeatCalories`）按标准鱼片（`900 / 400 / 200 / 100`）或鳗鱼片（`500 / 250 / 100`）贪心切分，余量 `>= 25` 补 `1` 份 `fish_scrap`。

## 自动屠宰器（`ps::item/auto_butcher`）

`3×3`，基础价 `400`，内置 `10×10` 托盘，支持 `IAutoButcher`、拖入切分与深夜结算（`ILateNightProcessor`）。装在 `IButcherSocket`（鼠笼或 RAS）上时针对该容器栖息地执行（仅 `CutsToDispenser && Water` 时把切块路由给 `FeedReceiver`）；散放网格时依次处理 `Land` 与 `Water`。

### 执行优先级与主要设置（`ButcherSettings` / `HarvestRange`）

1. 未受精鱼卵（水产且 `CollectRoe == true`）
2. 未受保护尸体（水产受 `FilletCarcasses` 控制）
3. 陆生强制淘汰（`CullSick`、`CullPrions`）
4. 按物种执行 `HarvestRange.Mode`（`Off` / `Carcasses` / `Weight` / `Age`），优先保留最年轻且可育的雌雄个体至 `KeepFemales`（默认 `2`）/ `KeepMales`（默认 `1`）；启用 `CountProtected` 时把受保护个体计入配额，并跳过受 `SparePregnant` / `SpareEggLayers` 保护的个体。启用 `StoreCarcasses` 时改为移入托盘后 `Kill()`。

## 持久化（均为版本 `1`，`AnimalIdentity` 为版本 `3`）

- `AnimalIdentity`：`probablystolen::component/animal_identity`（**v3**，`{ "ink": int? }`）。
- `MeatCut`：`probablystolen::component/meat_cut`（`species`、`prions`、`tainted`、`kcal`）。
- `AutoButcher`：`probablystolen::component/auto_butcher`（`settings`、`last`、`roe`）。

## 相关页面

- [饲料设备](/guide/livestock/feeding)
- [围栏与移动规则](/guide/livestock/enclosures)
- [鱼种与鱼苗](/guide/livestock/aquaculture/species)
