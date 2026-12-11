# 围栏与移动规则

陆生畜牧通过 **`AnimalEnclosure`**（封装底层 `SlotStorage` 与 `SlotGrid`）、**`AnimalShape`**（多体型阶段占格）以及扩展流 **`AgricultureFlows.EnclosureMovement`**（`ps::flow/enclosure_movement`，早于 `BuiltInFlows.Items`）管理动物的成长变大、漫游与越狱溢出。

## 关键类型与漫游世界

| 类型 | 职责 |
| :--- | :--- |
| `AnimalEnclosure` | 提供 `Residents()`、`Contains`、`TryGetHost<T>`、`GrowOrMove`、`GrowOrMoveCore`、`Wander`、`TryPlace`、`TryPlaceAt`、`TryTransfer`、`RoamingWorld()`、`PlaceWithOverflow` 与 `AnimalEnclosure.Of(item)` |
| `IAnimalBreedMachine` | 暴露设备内部 `AnimalEnclosure` |
| `ShopAnimalAreas` | 在 `BuiltInFlows.Items` 的 `OnShopCreated` 挂载到 `ShopSession`；`RoamingAreas` 依次为 `[Storage, Counter, DisplayCase]`，`OverflowAreas` 为 `[Counter, Storage, DisplayCase, FrontCounter]`，随店铺网格扩容自动刷新 |
| `AnimalShape`（`IAnimalGrowthShape`） | 持有多个生长阶段的 `ShapeGrid` 列表；`GrowOrMoveCore` 在阶段变化时调用 `Storage.TryChangeFootprint(..., allowRelocation: true)` 改形并停止本次漫游；否则按 `wanderChance%` 随机尝试最多 `8` 个新起点 |
| `ILivestockAnimal` / `ILivestockCrowdingTarget` | 暴露存活状态、拥挤标记与被咬杀回调 `ReceiveCrowdingAttack()` |

## 覆写围栏移动规则

在 `OnPostRegister(AgricultureFlows.EnclosureMovement, ...)` 中可替换 `AgricultureFlows.EnclosureGrowOrMove` 的主处理器：

<<< @/../examples/LivestockGuide/OverrideEnclosureMove.cs

## 内置鼠类（`ps::item/rat`）与每晚结算

`Rat` 具有 `5` 个体型阶段（按体重 `<180 / >=180 / >=400 / >=600 / >=1000` 对应 `2×1`、`3×1`、`3×1`、`3×2`、`4×2`），对未绝育活鼠使用剪线钳可绝育。过夜 `ProcessOnce` 依次执行：衰老死亡（`Age >= 14 * Longevity` 时 `75%`）→ 饥饿扣减（`HungerRate`）→ 越狱或漫游 → 进食（`Hunger < 375` 时优先喂食器 `target = 500 * TargetRatio`，不足则吃散落非鱼料非罐头食物；同类相食有 `100 - Round(Immunity)`% 几率染朊病毒，永久 `Growth / Immunity / Longevity` 各 `-20%`）→ 连续饿死判定 → 拥挤度与脏污致病（占格率 `>55% / >70% / >90%` 对应 `1 / 2 / 3` 档）→ 低免疫自发疾病（`immune < 50`）→ 生命恢复与扣血 → 拥挤攻击（`crowd >= 2` 有 `5% / 15%` 咬死严格更轻目标）→ 生育率衰减 → 生长（分段断点年龄 `{0,1,3,5,11,14}`、体重 `{5,50,200,350,450,400}`；增量 `>= 30` 生成 `feces_small / medium / large`）→ 调用 `LivestockMating.Pair` 与推进妊娠 → `IAnimalIngester.AdvanceDay()`。

## 内置围栏与清理工具

| 物品 RID | 占格 / 价 | 槽位与核心规则 |
| :--- | :---: | :--- |
| `ps::item/animal_cage`（`RatCage`） | 4×3 / 250 | `0` 喂食器、`1` 自动屠宰器、`2..` 为 `10×Rows` 围栏（`Rows` 默认 `3`，投入 `metal_ingot` 扩容至多 `8`，每次 `+40` 价值、`MaxHealth = 100 + (Rows - 3) * 20`）；投入 `scrap_metal` 修复 `MaxHealth / 2`；`EscapeChance = Health >= 20 ? 0 : 25 - Health` |
| `ps::item/mouse_trap` | 3×1 / 50 | 单槽；空置每晚 `1%` 捕鼠，放置 `processed_cheese` 提升至 `50%`（未捕获时 `25%` 损毁诱饵），生成 `3..7` 日龄鼠 |
| `ps::item/marking_pen`（`IMarkingPen`） | 2×1 / 50 | 为挂载 `IAnimalMark` 的动物切换 `AnimalInk` 标记色（`Red / Purple / Green / Blue / Orange` 或 `null` 擦除） |
| `ps::item/vacuum_robot`（`IVacuumRobot`） | 3×2 / 250 | `8×4` 粪便仓，手动或深夜收集同围栏内的 `IAnimalWaste`；投入 `common_electronic` 解锁 `upgrade/vacuum_incinerator` 并可右键开关焚毁 |

## 持久化（均为版本 `1`）

- `AnimalShape`：`probablystolen::component/animal_shape`（`stage`、`rotation`）。
- `Rat`：`probablystolen::component/rat`（完整 `RatState` JSON）。
- `RatCage`：`probablystolen::component/rat_cage`（`rows`、`health`、`contents`）。
- `MarkingPen`：`ps::component/marking_pen`（`ink`）；`VacuumRobot`：`ps::component/vacuum_robot`（`upgradeValue`、`incinerating`）。

## 相关页面

- [动物基因](/guide/livestock/animal-genes)
- [繁殖与血清](/guide/livestock/breeding)
- [饲料设备](/guide/livestock/feeding)
- [查看畜牧业注册流](/reference/flows/agriculture/husbandry)
