# 可编程打印芯片

> 本功能为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Manufacturing`）。

可编程打印芯片（`ps::item/programmable_printer_chip`，`3×1`，基础价 `400`）实现 `IProgrammablePrintChip`（继承 `IPrintProgram`），可无损扫描已持有的单枚芯片或另一枚可编程芯片，并在交互窗口中随时切换当前激活配方。

## 扫描与忙碌锁定规则

- **扫描前提**：目标与芯片须具有相同有效玩家归属且父容器均未锁定；跳过 `PrintProgramDefinition.Scannable == false` 的配方。
- **自动激活**：芯片空白且空闲时，首次扫入的配方自动成为当前激活配方。
- **忙碌锁定（`IsBusy`）**：位于 `ILockableStorage.IsLocked == true` 或 `IPrintJob.IsActive == true` 的容器内时为 `true`。忙碌期间允许删除**未激活**的条目，但会阻止切换激活配方或删除当前激活配方。
- **策略流 `BuiltInFlows.ProgrammableChipPolicies`**：默认规则为 `ProgrammableChipPolicyDefinition.DefaultId`（`ps::programmable_chip_policy/default`），可通过 `CanScanTarget`（`HandlerSlot<Func<IGameItem, IGameItem, bool>>`）追加扫描准入限制。

## `IProgrammablePrintChip` 常用成员

| 成员 | 说明 |
| :--- | :--- |
| `Memory` / `ActiveChipId` / `HasActiveProgram` / `IsBusy` | 已录入芯片 ID 列表、当前激活 ID 与忙碌状态 |
| `CanScan(target)` / `TryScan(target)` / `ScanAllOwned(player)` | 扫描单个目标或批量扫描玩家拥有的全部芯片 |
| `CanActivate(chipId)` / `TryActivate(chipId)` | 切换激活中的打印程序 |
| `CanDelete(chipId)` / `TryDelete(chipId)` | 移除已录入配方（已卸载 Mod 残留的未知条目也会保留在列表中供删除，读档时仅清空激活态） |

## 持久化

`ProgrammablePrintChip`：`ps::component/programmable_print_chip`（版本 `1`），字段 `memory`（ID 字符串数组）与可选 `active`。

## 相关页面

- [打印程序](/guide/manufacturing/printing/programs)
- [3D 打印机](/guide/manufacturing/printing/printer)
- [查看制造注册流](/reference/flows/industry/manufacturing)
