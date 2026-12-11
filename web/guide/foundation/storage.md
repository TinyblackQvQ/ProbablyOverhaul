# 网格与槽位存储

这组接口管理物品的占格形状（`ShapeGrid` / `IItemShape`）、槽位放入与导出（`SlotStorage` / `IItemPutReceiver` / `IItemExportPolicy`）、多格整理（`IRearrangeableGrid` / `InventoryOrganization`）以及自定义实物库存交接（`IIndependentItemStorage`）。

## 放入预检与换装流程

```mermaid
flowchart TD
    Req["SlotPutRequest"] --> Preview["PreviewPut 预检占格与槽位"]
    Preview --> Locked{"目标槽位已锁定?"}
    Locked -->|"是"| Reject["返回 Reject"]
    Locked -->|"否"| Occupied{"目标格已有旧物品?"}
    Occupied -->|"否"| Place["校验 IItemSlotAdmission 后放入"]
    Occupied -->|"是"| Replace{"允许替换?"}
    Replace -->|"否"| Reject
    Replace -->|"是"| Swap["取出旧物、放入新物并返回 ReturnedItem"]
    Place --> Done["触发 ItemPlaced 与 LayoutChanged"]
    Swap --> Done
```

## 挂载标准网格容器

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

var pouchId = new ResourceId("mymod", "item", "parts_box");
var pouch = new ItemDefinition(pouchId, ShapeGrid.Rectangle(2, 2), builder =>
{
    var material = categories.Get(new ResourceId("ps", "category", "material"));
    builder.Add<ItemGridContainer>(new ItemGridContainer(
        factory: builder.Factory,
        width: 5,
        height: 4,
        accepts: item => item.Categories.Contains(material)));
});
```

## 锁定与自动整理

`InventoryOrganization` 提供物品锁定（避免被一键卸载带走）与带撤销记录的自动紧凑排序：

```csharp
using ProbablyOverhaul.Shop;

InventoryOrganization.SetPinned(shopSession, favoriteTool, true);

if (container.TryGet<IRearrangeableGrid>(out var grid) &&
    InventoryOrganization.TrySort(grid, grid.Grid, InventoryOrder.Top, rotate: true, out var undo))
{
    // 需要撤销时调用 grid.TryRearrange(undo)
}
```

## 核心契约速查

| 类型 / 接口 | 职责 |
| :--- | :--- |
| `ShapeGrid` / `IItemShape` | 物品占格掩码、旋转宽高查询、镜像（`Mirrored()`）与翻转（`IItemFlip`）；动态改形实现 `IDynamicItemShape` |
| `SlotGrid` / `SlotPlacement` | 矩形槽位区域坐标系（`Start`、`Width`、`Height`）与物品放置锚点 |
| `IItemSlotTransfer` / `IItemStorageAccess` | 按槽位索引读写（`TryPutItem`、`TryExportItem`、`FindInput`、`NextExport`） |
| `IItemSlotAdmission` / `IItemExportPolicy` / `IItemShapePolicy` | 放入准入、导出放行与格内改形校验策略 |
| `IItemPutReceiver` | 通过 `SlotPutRequest` / `SlotPutResult` 支持预检（`PreviewPut`）与原地替换（`AllowReplacement`） |
| `IItemContents` | 暴露 `ContainedItems`（可交互物品）与 `PhysicalChildren`（含锁定槽位内的全部实物） |
| `IRearrangeableGrid` | 支持 `TryRearrange(IReadOnlyList<GridMove>)` 原子批量重排；任一步失败全部回滚 |
| `SlotStorage` | 底层矩形网格与散槽实现，支持动态扩容与 `CanRefreshFootprint` / `TryChangeFootprint` / `TryShrinkFootprint` |
| `ItemGridContainer` | 物品内置可整理网格组件，集成存取、过滤、存档树与固定步长转发 |
| `ShopGrid` | 店铺台面与仓库主储藏网格，支持 `Expand(width, height)` 与 `GetItem(x, y)`，尺寸变更会通知养殖等订阅方 |
| `IInventoryPlacementPolicy` | 实现 `Suggest(destination, page, arriving)` 并赋给 `ShopSession.InventoryPlacement` 以定制自动摆放建议 |

## 实现自定义实物库存

自定义箱体可实现 `IIndependentItemStorage` 并通过 `builder.Add<IIndependentItemStorage>(box)` 注册，调用方统一经由 `item.Storage` 交接实物。框架默认交接管线会自动更新物品持有记录、防止重复收纳与循环嵌套，并在装卸箱体时同步装卸内部物品：

| 方法 | 职责 |
| :--- | :--- |
| `TryInsert` | 校验目标位置、锁状态、旋转与方向，将实物写入底层结构 |
| `PeekExport` | 返回允许取出的实物；锁定、越界或空位时返回 `null` |
| `IndexOf` | 按实例返回主格索引；移除后返回 `-1` |
| `RemoveStored` | 移除指定实例并递增库存版本；销毁与失败回滚时同样须移除锁内物品 |

若自写网格允许内部物品改变占格形状，再实现 `IItemFootprintStorage`。

## 相关页面

- [交互窗口](/guide/foundation/windows)
- [状态持久化](/guide/foundation/persistence)
- [工作台与槽位框架](/guide/machines/workstations)
