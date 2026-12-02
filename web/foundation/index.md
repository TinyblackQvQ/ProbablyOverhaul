# 通用基础能力概览

这里说的“基础能力”，指的是**不绑定具体玩法、任何物品或容器都能复用的通用功能**：
- 让鼠标指上去能看到数值、进度条或文字提示；
- 让双击能打开普通面板、书页或带格子的机器窗口；
- 让物品能存放子物品、控制谁能放进去/取出来、响应右键整理或换装；
- 让物品上的自定义数值能跟着存档保存和读取。

| 你想实现的能力 | 主要使用的接口或类 | 说明 |
| --- | --- | --- |
| 鼠标悬浮提示 | `IItemInfoProvider`、`ItemInformation.SetInfoBuilder` | 往物品提示框写入一行或多行信息 |
| 双击打开窗口 | `IItemWindow`、`ItemWindows.SetWindowBuilder` | 返回 `ItemPanelWindow`、`ItemInventoryWindow`、`ItemPageWindow` 或 `ItemDocumentWindow` |
| 组合机器面板区块 | `MachineSection`、`IInventoryWindowControls` | 把槽位区、命令按钮和自定义声明排进机器窗口 |
| 存储物品与多格占位 | `ItemGridContainer`、`SlotStorage`、`IItemGridStorage` | 管理网格占格、槽位放入导出与多页存储 |
| 控制放入、换装与取出 | `IItemPutReceiver`、`IItemSlotAdmission`、`IItemExportPolicy` | 检查能否放入、替换已有电池/模块、是否锁定不能导出 |
| 整理、锁定与排列策略 | `IRearrangeableGrid`、`InventoryOrganization`、`IInventoryPlacementPolicy` | 批量移动、互补模块合并与按已有布局放入 |
| 保存与读取状态 | `IItemStateComponent`、`IOptionalItemStateComponent` | 将组件数据写入存档并在读档时恢复 |

接下来三节按各自主题展开具体用法与内部接口结构。
