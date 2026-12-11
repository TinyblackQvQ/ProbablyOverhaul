# 工作台与槽位框架

绝大多数可插电池与模块的机器都构建在 **`ItemMachine` → `Workstation` → `ProcessingWorkstation`** 这条三层基类链（位于 `ProbablyOverhaul.Machines`）之上。

```mermaid
flowchart LR
    IM["ItemMachine\n槽位托管 · 音效 · 可扩展模块仓 · 生命周期"] --> WS["Workstation\nWorkstationDefinition 准入/导出槽位 · 原子存档"]
    WS --> PW["ProcessingWorkstation\n槽 0 电池 · 槽 1..35 模块仓 · 过夜/加速/充电"]
```

## 三层基类的分工

| 类型 | 适用场景 | 核心能力 |
| :--- | :--- | :--- |
| `ItemMachine` | 需要自定义槽位布局与存档格式的专用设备（如水培机、鼠笼） | `Storage`、`ExpandableModuleBay`、`IsBatterySocket` / `IsModuleSocket` 音效与锁模块校验（`IModuleFastening.Stuck`）、`RequireRuntimeMutation()` 主线程保护 |
| `Workstation` + `WorkstationDefinition` | 通用多区域容器或非标准供电机器（如充电池托盘、捕鼠器、3D 打印托盘） | `Locked` 动态锁槽委托、`PreferredOutput`、`InputPriority(item, slot)`、`FindInput` / `NextExport`、`AcceptsInputHandler` / `CanExportHandler` |
| `ProcessingWorkstation` | 标准“电池 + 7×5 模块仓 + 业务槽位”夜间/涡轮机器（如熔炉、解密器、回收机） | 固定槽 `0` 电池、固定 `Modules = SlotGrid(1, 7, 5)`；`Bind(builder, sections)` 一次性注册 `IItemMachine`、`IWorkstationAccess`、`IExpandableModuleBay`、`IItemProcessor`、`ITurboBoostTarget`、`IRechargeableMachine`、`IMachinePowerDraw`、`IMachineWorkProgress` 等契约；`Register(...)` 自动附加标准机器分类并绑定窗口 |

## 可扩展 7×5 模块仓（`IExpandableModuleBay`）

调用 `BindModuleBay(builder, grid)` 后，35 格模块仓按 `ExpansionLevel` 逐步解锁：

| `ExpansionLevel` | 可用格数 | 锁定位置（7×5 局部索引） |
| :---: | :---: | :--- |
| `0`（初始） | `26` | 四个角（`0, 6, 28, 34`）+ 中心十字（`10, 16, 17, 18, 24`） |
| `1` | `31` | 四个角（`0, 6, 28, 34`） |
| `2`（满级） | `35` | 无锁定 |

每次 `TryExpand()` 升 `1` 级，并将 `CustomUnitValue` 提升 `BaseUnitValue + 100`。

## 标准面板与机器说明书

- **`MachineServicePanel`**：封装 `4` 个标准分区（`0` 电源单槽、`1` 模块仓、`2` 业务处理区、`3` 说明书单槽），经 `IItemContentBinding` 从 `BuiltInFlows.MachineSectionTypes` 解析分区类型。
- **`BuiltInFlows.MachineManuals`**：通过 `MachineManualDefinition` 登记机器说明书模板，对应组件 `MachineInstructions` 持久化键为 `probablystolen::component/machine_instructions`（版本 `1`，字段 `template`）。

## 最小 `ProcessingWorkstation` 示例

<<< @/../examples/MachinesTradeGuide/SimpleWorkstation.cs

## 持久化

`Workstation` 及其子类默认共享 `StateKey = "probablystolen::component/workstation_slots"`（版本 `1`），格式为 `{ "contents": [{ "slot": originIndex, "item": savedItem }], "bayLevel": 0..2 }`（`bayLevel` 仅在调用 `BindModuleBay` 时读写）。读档先在草稿中校验重叠与摆放，失败则整体回滚。

## 相关页面

- [电力与供能](/guide/machines/power)
- [机器模块与词缀](/guide/machines/modules)
- [网格与槽位存储](/guide/foundation/storage)
- [查看机器注册流](/reference/flows/industry/machines)
