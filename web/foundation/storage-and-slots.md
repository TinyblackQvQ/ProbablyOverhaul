# 容器、槽位与整理

这组接口管理物品占格形状（`ShapeGrid` / `IItemShape`）、槽位转移与准入规则（`SlotStorage` / `IItemPutReceiver` / `IItemExportPolicy`）、多格容器整理（`IRearrangeableGrid` / `InventoryOrganization`）以及放入建议（`IInventoryPlacementPolicy`）。

---

## 一、基本用法

### 1. 挂载标准可整理网格容器（`ItemGridContainer`）

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

var pouchDef = new ItemDefinition(new ResourceId("myfirstmod", "item", "parts_box"), ShapeGrid.Rectangle(2, 2), builder =>
{
    var partCategory = categories.Get(new ResourceId("ps", "category", "material"));
    builder.Add<ItemGridContainer>(new ItemGridContainer(
        factory: builder.Factory,
        width: 5,
        height: 4,
        accepts: item => item.Categories.Contains(partCategory)
    ));
});
```

### 2. 调用整理与锁定工具（`InventoryOrganization`）

```csharp
using ProbablyOverhaul.Shop;

// 1. 锁定或解锁物品，防止被 Unload 带走
InventoryOrganization.SetPinned(shopSession, favoriteTool, true);
bool pinned = InventoryOrganization.IsPinned(favoriteTool);

// 2. 自动紧凑排布容器（并自动合并形状互补的模块，输出撤回步数 undo）
if (container.TryGet<IRearrangeableGrid>(out var grid) &&
    InventoryOrganization.TrySort(grid, grid.Grid, InventoryOrder.Top, rotate: true, out var undo))
{
    // 如果玩家点“撤销排序”，可调用 grid.TryRearrange(undo) 还原
}
```

---

## 二、占格与槽位基础 API 参考（`ProbablyOverhaul.Items`）

### 1. 占格形状（`src/base/item/ItemShape.cs`）

```csharp
public sealed class ShapeGrid
{
    public static ShapeGrid SingleCell { get; }
    public int Width { get; }
    public int Height { get; }
    public int OccupiedCount { get; }

    public ShapeGrid(int width, int height, byte[] cells);
    public ShapeGrid Mirrored();
    public static ShapeGrid Rectangle(int width, int height);
    public ShapeGrid WithRectangle(int x, int y, int width, int height);
    public int GetWidth(int rotation);
    public int GetHeight(int rotation);
    public bool Contains(int x, int y, int rotation = 0);
}

public interface IItemShape : IItemComponent
{
    ShapeGrid Grid { get; }
    IItemFlip Flip { get; }
    int Rotation { get; set; }
}

public interface IDynamicItemShape : IItemShape, IItemStateComponent { }
public interface IItemFlip { bool Flipped { get; set; } }
```

### 2. 槽位与存储能力接口（`src/base/item/Slots.cs`、`SlotPut.cs`、`GridArrangement.cs`）

```csharp
public interface ISlotBase
{
    IGameItem Item { get; }
    bool IsEmpty { get; }
}

public readonly struct SlotGrid
{
    public int Start { get; }
    public int Width { get; }
    public int Height { get; }
    public SlotGrid(int start, int width, int height);
    public bool Contains(int x, int y);
    public int Index(int x, int y);
    public bool ContainsIndex(int index);
}

public readonly struct SlotPlacement
{
    public IGameItem Item { get; }
    public int MainIndex { get; }
    public int OriginIndex { get; }
    public bool IsGrid { get; }
}

public interface IItemSlotTransfer : IItemComponent
{
    ISlotBase GetSlot(int index);
    bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    bool TryExportItem(int index, out IGameItem item, string side = null);
}

public interface IItemSlotAdmission { bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null); }
public interface IItemExportPolicy { bool CanExportItem(IGameItem item); }
public interface IItemShapePolicy { bool CanChangeItemShape(IGameItem item); }

public interface IItemStorageAccess : IItemSlotTransfer
{
    int FindInput(IGameItem item);
    int NextExport();
}

public interface ILockableStorage : IItemStorageAccess { bool IsLocked { get; } }
public interface ISocketStorage : IItemStorageAccess { bool IsSocketSlot(int index); }

public interface IItemGridStorage : IItemStorageAccess
{
    SlotGrid Grid { get; }
    int Revision { get; }
    bool TryGetPlacement(IGameItem item, out SlotPlacement placement);
}

public interface IItemContents : IItemComponent
{
    IEnumerable<IGameItem> ContainedItems { get; }
    IEnumerable<IGameItem> PhysicalChildren { get; }
}

public readonly struct GridMove
{
    public IGameItem Item { get; }
    public int Origin { get; }
    public int Rotation { get; }
    public bool Flipped { get; }
    public GridMove(IGameItem item, int origin, int rotation, bool flipped);
}

public interface IRearrangeableGrid : IItemGridStorage, IItemContents
{
    bool TryRearrange(IReadOnlyList<GridMove> moves);
}
```

### 3. 支持换装与预检的放入接口（`SlotPut.cs`）

```csharp
public readonly struct SlotPutRequest
{
    public IGameItem Item { get; }
    public int Index { get; }
    public int? Rotation { get; }
    public ShapeGrid PreviewFootprint { get; }
    public bool AllowReplacement { get; }
    public SlotPutRequest(IGameItem item, int index, int? rotation = null, bool allowReplacement = true, ShapeGrid previewFootprint = null);
}

public enum SlotPutStatus { Rejected, Accepted, InsufficientSpace }

public readonly struct SlotPutResult
{
    public SlotPutStatus Status { get; }
    public bool Accepted { get; }
    public string Reason { get; }
    public IGameItem ReturnedItem { get; }
    public static SlotPutResult Accept(IGameItem returned = null);
    public static SlotPutResult Reject(string reason);
    public static SlotPutResult InsufficientSpace(string reason = "no_space");
}

public interface IItemPutReceiver : IItemStorageAccess
{
    SlotPutResult PreviewPut(SlotPutRequest request, IGameItem vacating = null);
    SlotPutResult TryPut(SlotPutRequest request);
}
```

---

## 三、`SlotStorage`、`ItemGridContainer` 与店铺网格

### `SlotStorage`（`src/base/item/Slots.cs`、`GridArrangement.cs`）

底层矩形网格与散槽存储实现：
- 事件：`event Action<IGameItem, int> ItemPlaced`、`event Action LayoutChanged`
- 单槽操作：`CanPutSingle`、`TryPutSingle`、`TryExport`、`SetLocked`
- 矩形网格操作：`CanPutGrid`、`TryPutGrid`（严格按 `SlotGrid` 局部坐标校验占格是否越界或碰撞，不同矩形区域不会越界挤占）
- 生长与动态改形：`CanRefreshFootprint`、`TryChangeFootprint`、`TryRefreshFootprint`、`TryShrinkFootprint`
- 批量原子重排：`TryRearrange(IReadOnlyList<GridMove> moves)`（任何一步碰撞、越界或被准入规则拒绝，全部回滚至初始位置、旋转角与镜像状态）

支持换装与预检的 `TryPut(SlotPutRequest)` 处理流程如下：

```mermaid
flowchart TD
    Req["SlotPutRequest (Item, Index, Rotation, AllowReplacement)"] --> Preview["PreviewPut 预检占格与目标槽位"]
    Preview --> Locked{"目标槽位已锁定或不可写入?"}
    Locked -->|"是"| Reject["返回 SlotPutResult.Reject"]
    Locked -->|"否"| Occupied{"目标位置存在旧物品?"}
    Occupied -->|"否"| Place["校验 IItemSlotAdmission 后直接放入"]
    Occupied -->|"是"| Replace{"AllowReplacement = true 且允许替换?"}
    Replace -->|"否"| Reject
    Replace -->|"是"| Swap["取出旧物、写入新物并返回 ReturnedItem"]
    Place --> Done["触发 ItemPlaced / LayoutChanged"]
    Swap --> Done
```

### 自写库存如何交接实物

自写的箱子可以实现 `IIndependentItemStorage`，并在物品装配时调用 `builder.Add<IIndependentItemStorage>(box)`。调用方通过 `item.Storage` 放入、取出物品。一次成功的交接会更新物品已有的持有记录，并把归属传给箱内的物品。店铺可以直接定位箱中的实物。

| 库存实现的方法 | 职责 |
| --- | --- |
| `TryInsert` | 检查目标位置、锁、朝向和方向，将实物写入自己的格子或列表。 |
| `PeekExport` | 返回当前位置允许取出的实物。锁住、越界或空位时返回 `null`。 |
| `IndexOf` | 按实例返回主格编号。移除后返回 `-1`。 |
| `RemoveStored` | 从本地数据移除指定实例，更新库存版本。销毁和失败回滚也会调用，此时仍须能移除锁内物品。 |

`ContainedItems` 提供可交互的物品，`PhysicalChildren` 包括锁内的实物。默认交接负责防止重复收纳和循环嵌套，在装卸箱子时同步装卸其内容。库存负责保存布局、恢复内容、按需驱动内部物品的周期更新，并在自身销毁时处置剩余实物。自写网格若支持物品在格内改变形状，可以实现 `IItemFootprintStorage`，由网格检查空间并提交占格变化。

外部调用示例中，`box` 是装配后的箱子，`part` 是待交接的同一件物品。

```csharp
var storage = box.Storage;
int slot = storage.FindInput(part);
if (slot >= 0 && storage.TryPutItem(part, slot))
{
    storage.TryExportItem(slot, out var original);
}
```

### `ShopGrid`、`ItemGridContainer` 与摆放策略（`ProbablyOverhaul.Shop`）

- **`ItemGridContainer`**（`src/gameplay/shop/ItemStorage.cs`）：实现 `IRearrangeableGrid`、`IItemPutReceiver`、`IItemSlotAdmission`、`IStorageInputFilter`、`ITradeContents`、`IItemExportPolicy`、`IItemShapePolicy`、`IItemDocumentStateComponent`、`IItemRuntimeLifecycle`、`IFixedUpdatable`。
- **`ShopGrid`**（`src/hosts/shop/ShopGrid.cs`）：店铺台面与仓库等主储藏网格，实现了 `IRearrangeableGrid` 并发布库存尺寸变化，养殖玩法据此更新活动范围，支持 `Expand(width, height)`、`GetItem(x, y)`、`TryGetPlacement`、`TryRearrange`。
- **`IInventoryPlacementPolicy`**（`src/hosts/shop/InventoryPlacement.cs`）：`IReadOnlyList<GridMove> Suggest(IRearrangeableGrid destination, SlotGrid page, IReadOnlyList<IGameItem> arriving)`；供外部模组替换 `ShopSession.InventoryPlacement`。
