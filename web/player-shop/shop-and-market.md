# 玩家与店铺：店铺、市场与随身物品

店铺会话（`ShopSession`）持有店面区域、在场顾客、库存和柜台交易。网络账户、租约和调查由玩法装配到各店，市场日历由本局提供。窗口可以通过 `IShopWindowScene.Session` 获取当前店铺。

---

## 一、基本用法

### 1. 给物品加右键动作与多选批量动作

```csharp
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;

// 单件右键动作：在组件上实现 IItemContextActions
public sealed class SealCheckAction : ItemComponent, IItemContextActions
{
    public void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions)
    {
        actions.Add(new ItemContextAction("检查封装", () => { /* ... */ }));
    }
}

// 多选右键菜单与容器工具栏：在 BuiltInFlows.Scenes 扩展 ps::scene/shop
sceneDef.Extend(scene =>
{
    if (scene is UnityShopScene shopScene)
    {
        shopScene.SelectionMenu += (selected, actions) =>
        {
            if (selected.Count > 1)
                actions.Add(new ItemContextAction("统计总重量", () => { /* ... */ }));
        };

        shopScene.InventoryWindowToolbar += (item, mount) =>
        {
            // 使用 WindowUI.* 挂载进窗口右上角工具栏
        };
    }
});
```

### 2. 注册一条市场事件（`MarketEventDefinition`）

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

plan.OnRegister(BuiltInFlows.MarketEvents, events =>
{
    var id = new ResourceId("myfirstmod", "market_event", "tool_rush");
    var texts = events.Texts.ForSource(Source);
    var toolCategory = new ResourceId("ps", "category", "tool");

    events.Register(new MarketEventDefinition(
        id: id,
        title: texts.Bind(id, "title", "工具需求激增"),
        description: texts.Bind(id, "desc", "工具类物品市场价格上涨 25%"),
        duration: 3,
        weight: 10,
        cooldown: 5)
    {
        PriceDirection = 1,
        CategoryPricePercent = cat => cat == toolCategory ? 25 : 0
    });
});
```

---

## 二、店铺会话与区域 API 参考（`ProbablyOverhaul.Shop`）

### `ShopArea` & `ShopPlacementRequest`

```csharp
public enum ShopArea
{
    Storage, Counter, FrontCounter, DisplayCase, HiddenStash,
    Trash, Dossier, CassetteStorage, CassetteDeck, Facilities
}

public readonly struct ShopPlacementRequest
{
    public ItemDefinition Item { get; }
    public int InstanceId { get; }
    public ShopArea Source { get; }
    public ShopArea Destination { get; }
    public int SourceX { get; }
    public int SourceY { get; }
    public int X { get; }
    public int Y { get; }
}
```

### `ShopSession` 常用成员清单（`src/hosts/shop/ShopSession*.cs`）

| 分类 | 成员签名 |
| --- | --- |
| 基本属性 | `Player`、`Catalog`、`Day`、`Attractiveness`、`GarbageLevel`、`IsShutterOpen`、`ClosedForDay`、`CanCloseShutter`、`WorldCalendar` |
| 网格与摆放 | `GetGrid(ShopArea)`、`AddPlacementRule(Func<ShopPlacementRequest, bool>)`、`RemovePlacementRule(...)`、`TryMove(...)`、`TryDropOn(...)`、`TryStow(...)`、`TryEject(...)` |
| 存放与归还 | `AddStartingItem(id, dest, prepare)`、`RestoreItem(item, target)`、`RestoreItems(items, target)`、`GiveCounterItem(id, counter, prepare, nearCenter)` |
| 开关与日结 | `SetShutterOpen(bool)`、`SetPosterRaised(bool)`、`EndDay()`、`FinishRun(ResourceId)`、`NightCompleted`、`ShutterOpened` |
| 来访与交易 | `CurrentCustomer`、`CurrentVisit`、`QueueCustomer(ShopVisit, next)`、`TryWelcomeCustomer(id)`、`TryCallNextCustomer()`、`TryDismissCustomer()` |
| 放置策略 | `IInventoryPlacementPolicy InventoryPlacement { get; set; }`、`bool FollowStorageLayout { get; set; }`、`InvalidatePlacementPolicy()` |
| 交互与确认 | `RequestConfirmation(DialogueText, Func<bool>)`、`PickItems(source, select, ended)` |

**按所有者查询玩法。** 房价由 `shop.Get<ShopTenancy>().PropertyPrice` 计算，租约可用 `shop.GetLease()` 查询。调查、订单、网络升级和发放文书分别通过 `ShopInvestigation`、`ShopOrderBoard`、`NetworkAccount` 和 `ShopDocuments` 组件访问。可选提供者用 `TryGet<T>` 查询。市场玩法提供 `shop.GetMarket()`，同一世界中的店铺共享这一实例。

**注册和存读。** 在内容流中调用 `writer.RegisterShopState(create, write, read)`。每个店铺独立执行一次 `create`，随后才读取该店快照。来访者自己的状态可以在顾客流的 `OnVisitSnapshot` 回调中写入和恢复。等候队列和当前来访者走同一入口。

店铺一天的营业与来访流程：

```mermaid
flowchart LR
    Open["开店: SetShutterOpen(true) 触发 ShutterOpened"] --> Queue["TryCallNextCustomer / QueueCustomer 接待来访"]
    Queue --> Visit["当前来访 ShopVisit: 交易、鉴定、委托或盘查"]
    Visit -->|"TryDismissCustomer / Depart"| Next{"当日仍有待接待或可拉客?"}
    Next -->|"是"| Queue
    Next -->|"否"| Close["打烊: SetShutterOpen(false) 触发 ClosedForDay"]
    Close --> Night["EndDay() 执行机器夜间结算与扣费，触发 NightCompleted"]
```

---

## 三、右键菜单、随身库存与市场 API 参考

### `ItemContextAction`、`IItemContextActions` & `UnityShopScene`

```csharp
// ProbablyOverhaul.Shop
public sealed class ItemContextAction
{
    public DialogueText Title { get; }
    public Func<bool> Available { get; }
    public Action Execute { get; }
    public ItemContextAction(DialogueText title, Action execute, Func<bool> available = null);
}

public interface IItemContextActions : IItemComponent
{
    void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions);
}

// ProbablyOverhaul.Unity
public sealed partial class UnityShopScene : IUnityWindowScene, ILanguageRoot, IUpdatable, IFixedUpdatable, ILateUpdatable
{
    public ShopSession Session { get; }
    public WindowHost Windows { get; }
    public IReadOnlyList<IGameItem> SelectedItems { get; }
    public event Action SelectionChanged;
    public event Action<IReadOnlyList<IGameItem>, IList<ItemContextAction>> SelectionMenu;
    public event Action<IGameItem, WindowMount> InventoryWindowToolbar;

    public bool OpenItemWindow(ShopArea area, IGameItem item, WindowPlacement? placement = null);
    public Button AddAction(string label, Action callback);
    public void ReplaceCounterDialogue(Func<CounterDialogueContext, ICounterDialogueView> build);
    public void OpenTravelMap(IGameItem backpack = null);
}
```

### `PlayerCarryInventory`（`ProbablyOverhaul.Players`，`PlayerCarryInventory.cs`）

```csharp
public enum CarrySlot { Backpack, LeftHand, RightHand }

public sealed class PlayerCarryInventory : ISocketStorage, IItemSlotAdmission, IHostStateComponent, IHostComponentLifetime, IItemPossessionSource, IInventoryTemperatureRoot
{
    public static readonly ResourceId BackpackCategory; // ps::category/backpack
    public event Action Changed;
    public bool HasPendingReturns { get; }
    public int PlacementVersion { get; }
    public IGameItem this[CarrySlot slot] { get; }

    public bool AwaitsReturn(CarrySlot slot);
    public bool CanEquip(CarrySlot slot, IGameItem item);
    public bool TryEquip(CarrySlot slot, IGameItem item);
    public bool TryUnequip(CarrySlot slot, out IGameItem item);
}
```

### `MarketEventDefinition` & `WorldMarketCalendar`（`ProbablyOverhaul.Shop`，`WorldMarketCalendar.cs`）

```csharp
public sealed class MarketEventDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public TextRef Title { get; }
    public TextRef Description { get; }
    public int Duration { get; }
    public int Cooldown { get; }
    public int Weight { get; }
    public bool Cosmetic { get; }
    public bool DrawRandomly { get; set; } = true;
    public Func<int, bool, bool> StartsOnDay { get; set; }
    public bool ClosesTransit { get; set; }
    public Func<ShopSession, bool> RetiresWhen { get; set; }
    public bool StartsLockdown { get; set; }
    public bool BlockedDuringLockdown { get; set; }
    public bool InterruptsGridPower { get; set; }
    public FactionOperation Operation { get; set; }
    public IReadOnlyList<ResourceId> OfferedOrders { get; set; }
    public int PriceDirection { get; set; }
    public bool PublishInNewspaper { get; set; } = true;
    public Func<ResourceId, int> CategoryPricePercent { get; set; }
    public Func<IGameItem, int> PricePercent { get; set; }
    public Action<ShopSession, GenerateShopCustomers> GenerateVisitors { get; set; }

    public MarketEventDefinition(ResourceId id, TextRef title, TextRef description,
        int duration, int weight, int cooldown = 3, bool cosmetic = false);
}

public sealed partial class WorldMarketCalendar
{
    public IReadOnlyList<Entry> Entries { get; }
    public bool TransitClosed { get; }
    public bool GridPowerInterrupted { get; }
    public int Day { get; }
    public WeeklyLottery Lottery { get; }

    public bool Schedule(MarketEventDefinition definition, int start, bool announced = true, params string[] descriptionArguments);
    public bool ScheduleFor(MarketEventDefinition definition, int start, int duration, bool announced = true, params string[] descriptionArguments);
    public bool IsActive(ResourceId id);
    public decimal PricePercent(IGameItem item);
    public int CategoryPricePercent(ResourceId category);
}
```
