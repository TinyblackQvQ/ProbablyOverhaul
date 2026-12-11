# 废旧机器打捞

> 本系统为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Salvage`）。

废旧机器（`IRuinedMachine`）由**外层（External）**、**内层（Internal）**与**加密暗格（Cache）**三个谜题网格构成；玩家用螺丝刀、剪线钳、焊机与一次性门禁卡逐层拆除外壳与电路陷阱，取出战利品或整台投入 [自动拆解机](/guide/manufacturing/recycling/deconstructor)。

通过网络升级 `ps::network_upgrade/ruined_machine1..3`（费用 `350 / 400 / 600`）解锁并提升访客 `ps::customer/rm_scav`（冷却 `3` 天）的供货档位；摆放 `ps::item/sign_ruined_machine`（`3×3`，价 `100`）提供 `45%` 招揽概率。

## 内置三个尺寸档位（`BuiltInFlows.RuinedMachineTiers`）

| 档位 RID | `Size` | 物品 RID / 占格 / 基础价 | 外层 / 内层 / 暗格尺寸（总槽数） | 垃圾场基础掉落率 |
| :--- | :---: | :--- | :---: | :---: |
| `ps::ruined_machine_tier/small` | `0` | `ruined_machine_small`（`3×2` / `150`） | `9×7` / `9×7` / `2×7`（`140`） | `3%` |
| `ps::ruined_machine_tier/medium` | `1` | `ruined_machine_medium`（`3×3` / `300`） | `10×8` / `10×8` / `3×8`（`184`） | `1%` |
| `ps::ruined_machine_tier/large` | `2` | `ruined_machine_large`（`3×4` / `500`） | `11×9` / `11×9` / `4×9`（`234`） | `0.5%` |

## 谜题部件与暗格锁权重

| 部件 RID | 占格 | 处理方式 | 成功产出 |
| :--- | :---: | :--- | :--- |
| `rm_screw_set` | `1×1` | `screwdriver` | `25%` `nuts_metal` |
| `rm_access_panel` / `rm_access_panel_small` | `3×3` / `2×2` | 解除固定后撬开 | `100%` `scrap_metal`，揭开内层与暗格 |
| `rm_card_swiper` | `1×2` | 一次性匹配门禁卡或 `Command` 卡（`ICrateKeycard`） | 解锁对应区域 |
| `rm_wire_set` | `1×1` | `wire_cutter` | `35%` `wire` |
| `rm_structural_panel` | `3×2` | `welder` | `100%` `scrap_metal` |
| `rm_reinforced_panel` | `1×1` | 不可移除障碍 | — |
| `rm_anti_tamper_powered` | `3×2` | `screwdriver` | 断电/解除后 `100%` `common_electronic`；带电触发将销毁相连的非加固存活物品 |

暗格锁（`RuinedMachineLocks`）权重与分值：`ser`（权重 `33`，分值 `1`）、`eng`（`21`，`2`）、`med`（`21`，`2`）、`sec`（`15`，`3`）、`command`（`10`，`4`）；暗格总分 = `1 + Size + lockScore`。

## 布局生成、自动剥离与拆壳

- **惰性生成**：首次打开外层时生成内容（顾客待售库存除外）；`small` 档先按 `StoryFlags` 中的 `"salvage.ruinedMachineIntroOpened"` 顺序发放引导布局；其余情况 `20%` 概率从 `BuiltInFlows.RuinedMachineLayouts`（`RuinedMachineLayoutDefinition`）抽取匹配的手工布局（独立 `50%` X/Y 镜像），其余由 `RuinedMachineGenerator` 程序化生成。
- **自动剥离顺序（`StripNextPart`）**：依次扫描 `External → Internal → Cache`，默认优先级（可通过 `IAutoStrippablePart` 覆写，负值跳过）：`Screw(0)` → `StructuralPanel(1)` → `Wire(2)` → `AntiTamper(3)` → 已锁定 `CardSwiper(4)` → 战利品`(5)` → 其他谜题件`(6)` → `AccessPanel(7)`。
- **拆壳（`TryDismantle`）**：使用 `welder` 或 `scrap_compactor` 拆除，返还 `(1 + Size) × (2 junk + 1 scrap_metal + 1 wire)`；内部残留价值 `>= 50` 或存在未开启区域时弹出确认。

## 持久化（均为版本 `1`）

| 组件 | `StateKey` | 附加字段 |
| :--- | :--- | :--- |
| `RuinedMachineTrays` | `probablystolen::component/workstation_slots` | `sealed`、`backdrop`（`'0'` / `'1'` 位串） |
| `RuinedMachineState` | `ps::component/ruined_machine` | `sprite`、`populated`、`internalRevealed`、`cacheRevealed`、`tampered`、`introStep`、`cacheLock` |
| `RuinedMachinePart` | `ps::component/ruined_part` | `removed`、`links` |
| `RuinedAntiTamper` | `ps::component/ruined_anti_tamper` | `disarmed` |
| `RuinedCardSwiper` | `ps::component/ruined_card_swiper` | `lock`、`locked` |

## 相关页面

- [自动拆解机](/guide/manufacturing/recycling/deconstructor)
- [材料压块工具](/guide/manufacturing/recycling/compactors)
- [回收机](/guide/manufacturing/recycling/recycler)
- [外出事件与拾荒](/guide/player-shop/outing-events)
- [查看注册流总览（`101-rev4` 含残骸拆解子板块）](/reference/flows/)
