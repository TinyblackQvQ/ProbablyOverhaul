# 机器模块与词缀

机器通用模块围绕三维数值 **`ModuleStats(Performance, Efficiency, Quality)`**（加法饱和钳位）、契约 **`IMachineModule`**、词缀注册流 **`ModuleAffixes.Definitions`**（`ps::flow/module_affixes`）与专用读数器 **`ModuleStatReader.Definitions`**（`ps::flow/module_stat_readers`）组织，均位于 `ProbablyOverhaul.Machines`。`101-rev4` 新增模块词缀重编程设备 **`ModuleProgrammer`**。

## 读数器与 `UniversalModule`

- 机器读取模块三维时，`IMachineModule` 始终优先于专用读数器；未实现 `IMachineModule` 的专用模块可通过 `ModuleStatReader.Register<T>(plan, id, read, priority)` 接入。内置 `8` 个读数器：`plant_dna`、`hydroponic`、`chemistry`、`solvent_recovery`、`furnace`、`printer`、`purifier`、`alarm_transmitter`。
- `UniversalModule.Attach(...)` 为通用系统模块装配 `4` 种随机形状（`0` = `2×2`、`1` = `3×2` L、`2` = `2×3` T、`3` = `2×2` 缺角，缺角基础数值 `×0.75`；价值倍率 `1.0 / 0.92 / 0.92 / 0.85`）以及至多 `2` 条词缀。内置 `system_module_performance`、`system_module_efficiancy`（注意原 ID 拼写）、`system_module_quality`、`node_medium`、`overclock`、`eco`、`fineness`、`corrupt`、`ruined`，以及超科技神经核 `system_uncapped_neural_core` / `system_capped_neural_core`。
- 配套辅助设备：`ps::item/mirage_projector`（`3×3`，价 `400`，过夜耗电 `Clamp(16 - 16 * Eff / 100, 0, max)`，向宿主 `ProjectorDisplay` 贡献吸引力 `max(0, 100 + Perf / 4 + Qual / 2)`）与 `ps::item/toolbox`（`4×3`，价 `150`，初始 `3` 槽、投 `scrap_metal` 扩至 `MaxSlots = 9`，定义类型 `ToolboxDefinition`）。

## 注册自定义模块词缀

<<< @/../examples/MachinesTradeGuide/RegisterModuleAffix.cs

在 `101-rev4` 中，`IModuleAffixes` 新增 `CanRemoveAffix`、`TryRemoveAffix`、`TryReplaceAffix`；自定义词缀设置 `def.Reversible = true` 并绑定 `def.Remove` 后即可被模块编程器安全洗写（可借助 `ModuleAffixes.UndoScale` 还原倍率）。

### 内置 `10` 条词缀（`ps::module_affix/*`，`101-rev4` 均设为可逆）

| 词缀 ID | 目标 | 效果摘要 |
| :--- | :--- | :--- |
| `premium` / `inferior` | `Module` | `×1.2`（`+40 × tier` 价） / `×0.8`（`-40 × tier` 价），互斥 |
| `receiver` | `Module` | 每个相邻 `IModuleNode` 追加 `+0.1` 比例加成 |
| `top_mount` / `side_mount` | `Module` | 贴顶边（`y == 0`）/ 贴左边（`x == 0`）追加 `+0.2` 比例加成 |
| `overvolted` | `Module` | `×2`；每次 `AfterRun` 有 `10%` 损坏并替换为 `ruinedProduct` |
| `degrading` | `Module` | `×2`；每次 `AfterRun` 正向三维各 `-1` |
| `learning_algorithm` | `Module` | 初始正值清零并把 `2×` 记入上限 `Data["limits"]`，每次运行 `+1` 直至上限 |
| `negative_feedback` | `Module` | 平摊相邻模块负向基础三维的 `1/4` |
| `support_node` | `Node` | 平摊相邻非节点模块基础三维的 `1/5` |

## 模块编程器（`101-rev4`）

注册流 `BuiltInFlows.ModuleProgrammerDefinitions`（`ps::flow/module_programmer_definitions`），内置两个单电池 + 单模块双槽型号：

- `ps::item/module_programmer`（`3×3`，价 `500`，`RewriteCost = 24`，每晚充能 `24`，上限 `6` 次即 `144` 能量，附带破旧状态）。
- `ps::item/module_programmer_hypertech`（`4×3`，价 `18000`，`IsHypertech = true`，无充能上限，可调用 `TryAbsorbStandard` 吞并空置的同主标准编程器使每晚充能速率 `+24`）。

默认白名单见 `ModuleProgrammerDefinition.DefaultProgrammableModuleIds`，可通过 `CanProgramModule` 与 `PickReplacementAffix` 槽位扩展。

## 持久化

- `UniversalModule`：`ps::component/system_module`（**v2**，`form`、`rotation`、`flipped`、`stats`、`stuck`、`priceAdjustment`、`affixes`）。
- `ModuleProgrammer`（`101-rev4`）：`ps::component/module_programmer`（v1，扩展工作台快照并附 `energy` / `rate`）。
- `ProjectorDisplay`：`probablystolen::component/projector_display`（宿主状态，`bonus`）。
- `Toolbox`：`probablystolen::component/workstation_slots`（v1，附加 `unlocked`、`addedValue`）。

## 相关页面

- [工作台与槽位框架](/guide/machines/workstations)
- [漏斗与物流路由](/guide/machines/hopper)
- [查看机器注册流](/reference/flows/industry/machines)
