# 随身背包与手持槽

`PlayerCarryInventory`（位于 `ProbablyOverhaul.Players`，挂载于 `player.Carry`）管理玩家外出与店面操作时的三个随身装备槽位。

## 槽位枚举（`CarrySlot`）

| 槽位 | 说明 |
| :--- | :--- |
| `Backpack` | 背包槽；准入分类常量为 `PlayerCarryInventory.BackpackCategory`（`ps::category/backpack`） |
| `LeftHand` | 左手槽位 |
| `RightHand` | 右手槽位 |

## 常用成员

| 成员 | 类型 | 说明 |
| :--- | :--- | :--- |
| `this[CarrySlot slot]` | `IGameItem` | 读取指定槽位当前装备的物品 |
| `CanEquip(slot, item)` | `bool` | 检查物品是否满足槽位准入与空位条件 |
| `TryEquip(slot, item)` | `bool` | 装备物品到指定随身槽 |
| `TryUnequip(slot, out item)` | `bool` | 卸下并返回该槽位物品 |
| `HasPendingReturns` / `AwaitsReturn(slot)` | `bool` | 查询外出返店后是否仍有待归还原位的物品 |
| `PlacementVersion` | `int` | 随身槽位发生改动时递增的版本号 |
| `Changed` | `event Action` | 槽位变更通知事件 |

`PlayerCarryInventory` 同时实现 `ISocketStorage`、`IItemSlotAdmission`、`IHostStateComponent`、`IHostComponentLifetime`、`IItemPossessionSource` 与 `IInventoryTemperatureRoot`（背包内物品同样参与温度根节点传递）。

## 相关页面

- [玩家属性](/guide/player-shop/player-properties)
- [网格与槽位存储](/guide/foundation/storage)
- [外出地点](/guide/player-shop/destinations)
