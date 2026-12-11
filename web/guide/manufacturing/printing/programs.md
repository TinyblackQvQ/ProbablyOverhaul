# 打印程序

3D 打印机的可制造配方统一注册在 **`BuiltInFlows.PrintPrograms`**（`ps::flow/print_programs`）。框架会为每条 `PrintProgramDefinition` 自动生成一枚 `1×1` 的程序芯片物品（ID 为 `ChipItemId`，若已手工注册则沿用手工定义），并挂载共享组件 `StockPrintProgram`（实现 `IPrintProgram`）。

## `PrintProgramDefinition` 可配置项

| 属性 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `Target` | `ResourceId` | 必填 | 产出物品 ID |
| `ChipItemId` / `ChipName` | `ResourceId` / `string` | 必填 | 自动生成的芯片物品 ID 与默认名 |
| `Count` | `int` | 必填 | 基础产出数量（启用 `OutputInUses` 时为总使用次数） |
| `Price` | `int` | 必填 | 芯片基础售价 |
| `Work` | `int` | 必填 | 完成单批打印所需的总工时 |
| `Sprite` | `string` | 必填 | `Items/items_tool` 图集内的芯片精灵键 |
| `Kind` | `PrintKind` | 必填 | `Standard`、`Melee`、`Frame` 或 `Parts` |
| `RequiresMetal` | `bool` | 必填 | 需要金属打印模块（`IPrinterModule.Metal`） |
| `RequiresCnc` | `bool` | `Frame` 或 `Parts` 时为 `true` | 需要 CNC 模块（`IPrinterModule.Cnc`）；`101-rev4` 起支持单独设 `set` |
| `AttachesShabbyCondition` | `bool` | `false` | 自动给芯片附带 `ShabbyItemCondition` |
| `Materials` | `List<PrintMaterialSpec>` | 构造传入 | 原料清单（`101-rev4` 新增 `CountedInUses` 标记按次扣耗） |
| `MetalQualityBonuses` | `int[]` | `{-30,-20,0,20,30,100}` | 按金属纯度查表的输入质量加成 |
| `MetalYieldCounts` | `int[]` | `{2,3,3,4,4,5}` | `Kind == Parts` 时按金属纯度决定的零件产量 |
| `OutputInUses` | `bool` | `false` | `101-rev4` 新增：将 `Count` 输出为 `IUseCountItem` 总次数并优先合并到输出区已有同类物品 |
| `IngotUnitsPercent` | `int[]` | `null` | `101-rev4` 新增：按首个金属原料纯度百分比缩放产出次数（内置复装芯片为 `{70,80,100,120,140,225}`） |
| `Scannable` | `bool` | `true` | `101-rev4` 新增：是否允许被 [可编程打印芯片](/guide/manufacturing/printing/programmable-chips) 扫描录入 |

冻结前可通过两个 `HandlerSlot` 定制规则：`AcceptsModulesHandler`（校验模块组合）与 `MakeBatchHandler`（动态覆盖产出 `PrintBatch`）。

## 批次产量与质量公式（`StockPrintProgram.MakeBatch`）

1. 读取首个带 `IMetalMaterial` 的投入物品纯度：若设置了 `IngotUnitsPercent`（`101-rev4`），产量为 `max(1, Round_ToEven(Count * percent / 100.0))`；否则若 `Kind == Parts`，产量取 `MetalYieldCounts[purity]`。
2. 当 `Kind == Melee` 时，加上所有已安装 `IPrinterModule.ExtraMeleeOutputs` 之和。
3. 输入质量加成 `materialQuality`：仅 `Melee` 与 `Frame` 取投入金属锭 `MetalQualityBonuses[purity]` 的整数均值，其余为 `0`（最终完工质量还会由 [3D 打印机](/guide/manufacturing/printing/printer) 叠加 `moduleQualityTotal / 4`）。

## 代码示例

<<< @/../examples/ManufacturingGuide/RegisterPrintProgram.cs

若需要为自定义打印程序跳过 `PrintProgramDefinition`，直接实现 `IPrintProgram` 并将共享组件挂到任意芯片物品上即可。

## 内置程序芯片规模

- 基础内置 `24` 枚（覆盖手枪、红点/激光/消音等配件、`.22` / `10mm` 弹匣、小瓶、冷兵器、手枪机匣与枪械零件）。
- `101-rev4` 额外新增 `10` 枚枪械与配件芯片（含 `scope_variable`、`sight_ar_reflex` 两枚纯 CNC 芯片、`stinger_smg_frame`、`decker_smg_frame`、`double_barrel_shotgun` 等）、`2` 枚玻璃碎料再生瓶芯片（`empty_beer_bottle`、`wine_bottle`）以及 `18` 枚按次数输出的弹药复装零件芯片（RID 以 `printer_chip_` 为前缀）。

## 相关页面

- [3D 打印机](/guide/manufacturing/printing/printer)
- [可编程打印芯片](/guide/manufacturing/printing/programmable-chips)
- [配件打印与装配编辑器](/guide/manufacturing/printing/gun-mods)
- [查看制造注册流](/reference/flows/industry/manufacturing)
- [查看 PrintProgramDefinition 定义](/reference/api/probablyoverhaul-manufacturing#printprogramdefinition)
