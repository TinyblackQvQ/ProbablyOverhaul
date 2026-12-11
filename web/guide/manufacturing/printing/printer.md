# 3D 打印机

3D 打印机（`ps::item/printer`，`3×3`，基础价 `350`，分类 `container`，附带 `ShabbyItemCondition`，位于 `ProbablyOverhaul.Manufacturing`）按多周期扣除工时执行 [打印程序](/guide/manufacturing/printing/programs) 芯片。

## 槽位布局（`PrinterSlots`，共 `137` 格）

| 区域 | 索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 电池槽 `Battery` | `0` | 单槽 | `IItemPower` |
| 程序芯片槽 `Chip` | `1` | 单槽 | `IPrintProgram`（作业期间锁定） |
| 原料仓 `Input` | `2..55` | `9×6` | 非容器物品且非 `ITurboBooster` |
| 成品仓 `Output` | `56..100` | `9×5` | `IGridAccessory`（产出写入此区） |
| 模块仓 `Modules` | `101..135` | `7×5` | `IMachineModule` 或 `IPrinterModule`（仅在作业中且 `WorkPerCycle > 0` 时锁定，速率归零时允许更换模块脱困） |
| 便签槽 `Manual` | `136` | 单槽 | `ps::item/postit` |

## 核心公式与内置模块

- **单周期耗电**：`PowerDraw = Clamp(8 - 8 * efficiency / 100, 1, int.MaxValue)`（最低 `1`）。
- **单周期推进工时**：`WorkPerCycle = Clamp(24 + 24 * speed / 100, 0, int.MaxValue)`。
- **完工质量**：`CompletedQuality = Clamp(inputBonus + moduleQualityTotal / 4, int.MinValue, int.MaxValue)`，在 `remainingWork == 0` 结算且早于 `ModuleAffixes.AfterRun`。

| 内置模块 RID（`1×4`） | 基础价 | 效果 |
| :--- | ---: | :--- |
| `ps::item/printer_module_metal` | `300` | `Metal = true`，`EfficiencyPercent = -50` |
| `ps::item/printer_module_cnc` | `400` | `Cnc = true`，`SpeedPercent = -25`，`EfficiencyPercent = -25` |
| `ps::item/printer_module_melee_batch` | `250` | `ExtraMeleeOutputs = 1`，`SpeedPercent = -50`，`EfficiencyPercent = -50` |

`PrinterDefinition` 公开三个 `HandlerSlot`：`PowerCostHandler`、`WorkPerCycleHandler` 与 `CompletedQualityHandler`。产物实现 `IPrintedProduct.FinishPrint(int quality)` 即可在交付时接收完工质量。

`101-rev4` 额外支持 `IPrintJob.IsActive`、`Printer.UsesRemaining`、拒绝空置 `IProgrammablePrintChip`、按次数扣耗（`IUseCountItem`）、压缩材料包原子扣耗（`IMaterialUnitSource`）、次数型产出合并以及在成品上调用 `PrintMaterialRecord.StampShare`。

## 持久化（均为版本 `1`）

- `PrinterTrays`：`probablystolen::component/workstation_slots`。
- `Printer`：`probablystolen::component/print_job`（空闲为 `{}`，运行中保存 `work`、`count`、`product`、`quality`、`awaitingSpace`；`101-rev4` 增加 `uses`、`totalOutputs`、`deliveredOutputs`、`batchMaterials`）。

## 相关页面

- [打印程序](/guide/manufacturing/printing/programs)
- [可编程打印芯片](/guide/manufacturing/printing/programmable-chips)
- [瓶子打印机](/guide/manufacturing/printing/bottle-printer)
- [查看 PrinterDefinition 定义](/reference/api/probablyoverhaul-manufacturing#printerdefinition)
