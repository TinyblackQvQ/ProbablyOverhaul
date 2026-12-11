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

    var issue = new MarketEventDefinition(
        id: id,
        title: texts.Bind(id, "title", "工具需求激增"),
        description: texts.Bind(id, "desc", "工具类物品市场价格上涨 25%"),
        duration: 3,
        weight: 10,
        cooldown: 5)
    {
        PriceDirection = 1
    };
    events.Register(issue);
    events.ReplaceMain(issue.CategoryPricePercent, cat => cat.Equals(toolCategory) ? 25 : 0);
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
| 来访与交易 | `CurrentCustomer`、`CurrentVisit`、`Get<ShopVisitQueue>().Enqueue(visit, next)`、`TryWelcomeCustomer(id)`、`Get<ShopVisitQueue>().TryCallNext()`、`TryDismissCustomer()` |
| 放置策略 | `IInventoryPlacementPolicy InventoryPlacement { get; set; }`、`bool FollowStorageLayout { get; set; }`、`InvalidatePlacementPolicy()` |
| 交互与确认 | `RequestConfirmation(DialogueText, Func<bool>)`、`PickItems(source, select, ended)` |

**按所有者查询玩法。** 房价由 `shop.Get<ShopTenancy>().PropertyPrice` 计算，租约可用 `shop.GetLease()` 查询。调查、订单、网络升级和发放文书分别通过 `ShopInvestigation`、`ShopOrderBoard`、`NetworkAccount` 和 `ShopDocuments` 组件访问。可选提供者用 `TryGet<T>` 查询。同一世界中的店铺通过 `GetMarketPrices()`、`GetMarketEvents()` 和 `GetOutingEvents()` 使用共享日历提供的能力。

**注册和存读。** 在内容流中用 `writer.OnShopCreated(shop => shop.Set(new MyComponent()))` 装配每店实例。需要存档的组件实现 `IHostStateComponent`，以自己的规范资源 ID 标识状态段。店铺在装配后把对应段交给该组件读取。在顾客流用 `RegisterVisitState` 提供可选组件的构造函数。加载时只有快照内存在该组件的数据段才会构造它。等候队列和当前来访者走同一入口。

店铺一天的营业与来访流程：

```mermaid
flowchart LR
    Open["开店: SetShutterOpen(true) 触发 ShutterOpened"] --> Queue["ShopVisitQueue.Enqueue / TryCallNext 接待来访"]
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
public sealed class MarketEventDefinition : FunctionDefinition
{
    public ResourceId Id { get; }
    public TextRef Title { get; }
    public TextRef Description { get; }
    public int Duration { get; }
    public int Cooldown { get; }
    public int Weight { get; }
    public bool Cosmetic { get; }
    public bool DrawRandomly { get; set; } = true;
    public HandlerSlot<Func<int, bool, bool>> StartsOnDay { get; }
    public bool ClosesTransit { get; set; }
    public HandlerSlot<Func<ShopSession, bool>> RetiresWhen { get; }
    public bool StartsLockdown { get; set; }
    public bool BlockedDuringLockdown { get; set; }
    public bool InterruptsGridPower { get; set; }
    public FactionOperation Operation { get; }
    public IReadOnlyList<ResourceId> OfferedOrders { get; set; }
    public int PriceDirection { get; set; }
    public bool PublishInNewspaper { get; set; } = true;
    public HandlerSlot<Func<ResourceId, int>> CategoryPricePercent { get; }
    public HandlerSlot<Func<IGameItem, int>> PricePercent { get; }
    public HandlerSlot<Action<ShopSession, GenerateShopCustomers>> GenerateVisitors { get; }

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

### 独立世界日历

在 `BuiltInFlows.StartingScenarios` 中用 `SetWorldCalendar` 注册 `IRunWorldCalendar` 工厂。每个世界的日历实例负责推进日期和读写自己的存档。店铺按需读取该实例提供的能力。

| 店铺入口 | 接口 | 用途 |
| --- | --- | --- |
| `GetMarketPrices()` | `IMarketPrices` | 报价和委托使用当前实例的物品及类别行情，显示明细时传入回调收集各项调整。 |
| `GetMarketEvents()` | `IMarketEventCalendar` | 提供 `MarketOccurrence` 的定义和起止日期，供报纸、店铺日历和订单使用。也接收传闻排期、市场访客生成及封路停电查询。 |
| `GetOutingEvents()` | `IOutingEventCalendar` | 按店铺和目的地查询生效事件、剩余天数。修改条件的模组调用 `NotifyOutingConditionsChanged()` 通知日历，各店按自己的条件更新拾荒修正。 |

三个接口可以单独实现。已有存档首次安装日历时，框架将空状态和存档日期传给 `Restore`，日历据此初始化自己的数据。新店在同一世界共享日历，各店分别保存当天是否已经补货和发放订单。恢复同一天的店铺不会再次发放当日订单。营业日通知通过 `OpeningMarketDay.Events` 和 `OpenedMarketDay.Events` 提供可选市场事件。兼容入口 `GetMarket()` 可用于显式读取内置日历。

### 网络升级的持续权益

在 `BuiltInFlows.NetworkUpgrades` 中注册或编辑 `NetworkUpgradeDefinition.WhileHeld`。该回调取得本店的 `NetworkBenefitBinding`，可用 `Contribute(property, modifier)` 挂载独立修饰，用 `OnRelease` 登记清理。消费升级、移除账户或读回另一组权益时自动撤回。开局授予与读档都能重建持有期间的效果。一笔购买才发放的物品放在 `Rewards`，一次性店铺变更放在 `ApplyToShop`。回调若自行操作其他对象，应自行保证异常时能撤回其写入。

---

## 四、掉落表注册与扩展（`ShopLoot.Tables`）

`ShopLoot.Tables`（`src/gameplay/shop/ItemLootTable.cs`）在 `BuiltInFlows.Items` 之后、`BuiltInFlows.OutsideDestinations` 之前执行，向外部模组公开原版加权掉落池与货箱有序掉落表。

- **新增掉落表**：在 `plan.OnRegister(ShopLoot.Tables, writer => writer.Register(...))` 中注册自定义的 `WeightedItemLootTable`、`CrateLootTable` 或 `IItemLootTable`。
- **扩展已有加权池（`WeightedItemLootTable`）**：在 `plan.OnPostRegister(ShopLoot.Tables, writer => writer.Edit<WeightedItemLootTable>(ShopLoot.Material, pool => ...))` 中读取 `Entries` 与 `TotalWeight`，并调用 `Add`、`AddRelative`、`Replace`、`SetWeight` 或 `RemoveAt`。修改会直接反映到引用该子池的父级掉落表（如 `ShopLoot.DumpingGround` 与 `ShopLoot.DumpingGroundNonJunk`）。
- **扩展已有货箱表（`CrateLootTable`）**：使用 `writer.Edit<CrateLootTable>(ShopLoot.CrateMedical, crate => ...)` 读取 `Entries`，并用 `InsertBefore` / `InsertAfter` / `Insert` / `Add` / `Replace` / `RemoveAt` 按锚点键（如 `ps::item/surgery_tool`）定序调整条目，同时保留原有随机顺序、幸运加成与开启重掷行为。
- **冻结约束**：`ShopLoot.Tables` 完成发布后，所有已注册的 `WeightedItemLootTable` 与 `CrateLootTable` 自动冻结，之后修改会抛出 `InvalidOperationException`。
