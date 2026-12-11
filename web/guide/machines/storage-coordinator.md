# 仓储协调器

仓储协调器（`ps::item/storage_coordinator`，`3×3`，基础价 `400`，分类 `machine`、`protected_property`，位于 `ProbablyOverhaul.Machines`）用于把多个常用容器及其标签页编排为快捷键预设，一键切换打开。实现 `IItemDestinationRule`，禁止放进 `PlayerCarryInventory.BackpackCategory` 背包中。

## `IStorageCoordinator` 常用成员

| 成员 | 说明 |
| :--- | :--- |
| `Presets` | 当前保存的 `StoragePreset` 列表（每条包含 `Name`、`Key` 与 `Items` 绑定） |
| `AddPreset(name)` / `RemovePreset(preset)` / `Rename(preset, name)` | 增删改预设分组 |
| `TrySetKey(preset, key)` | 绑定触发快捷键（禁用 `Escape`、`Space`、`Return`、`KeypadEnter`、`Tab`、`Delete`、`O`；`101-rev4` 额外放开 `Mouse3..Mouse6`、`Alpha0`、`Keypad0` 及生产模式下的 `F9`、`D`、`G`、`H`） |
| `TryBind(preset, item, tabs)` / `RemoveItem(preset, binding)` | 将目标容器及其标签索引数组挂入或移出预设 |

在自定义物品上复用时调用 `StorageCoordinator.Attach(writer, definition)`。

## 持久化

`StorageCoordinator`：`probablystolen::component/storage_coordinator`（版本 `1`），格式 `{ "presets": [{ "name": string, "key": int, "items": [{ "tabs": int[], "item"?: ref }] }] }`。

## 相关页面

- [漏斗与物流路由](/guide/machines/hopper)
- [网格与槽位存储](/guide/foundation/storage)
- [查看 IStorageCoordinator 定义](/reference/api/probablyoverhaul-machines#istoragecoordinator)
