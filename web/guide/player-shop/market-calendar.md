# 市场日历与事件

同一世界中的店铺共享一份市场日历（`WorldMarketCalendar`），统一管理随机与定时市场事件、物品/分类价格波动、停电封路状态以及每周彩票。

## 注册市场事件

在 `BuiltInFlows.MarketEvents` 中注册 `MarketEventDefinition`，通过 `HandlerSlot` 声明分类或单品调价幅度：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

plan.OnRegister(BuiltInFlows.MarketEvents, events =>
{
    var id = new ResourceId("mymod", "market_event", "tool_rush");
    var texts = events.Texts.ForSource(Source);
    var toolCategory = new ResourceId("ps", "category", "tool");

    var entry = new MarketEventDefinition(
        id: id,
        title: texts.Bind(id, "title", "Tool Demand Surge"),
        description: texts.Bind(id, "desc", "Tool prices rise by 25%."),
        duration: 3,
        weight: 10,
        cooldown: 5)
    {
        PriceDirection = 1
    };

    events.Register(entry);
    events.ReplaceMain(entry.CategoryPricePercent, cat => cat.Equals(toolCategory) ? 25 : 0);
});
```

## `MarketEventDefinition` 关键成员

| 成员 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `Duration` / `Cooldown` / `Weight` | `int` | 必填 / `3` / 必填 | 持续天数、冷却天数与随机抽取权重 |
| `DrawRandomly` | `bool` | `true` | 是否参与每日随机事件抽取 |
| `PublishInNewspaper` | `bool` | `true` | 是否刊登到报纸 |
| `PriceDirection` | `int` | `0` | 行情方向指示（上涨 `1`、下跌 `-1`） |
| `ClosesTransit` / `StartsLockdown` / `BlockedDuringLockdown` / `InterruptsGridPower` | `bool` | `false` | 控制封路、宵禁封锁与市电中断 |
| `OfferedOrders` | `IReadOnlyList<ResourceId>` | `null` | 事件期间额外提供的订单 ID |
| `StartsOnDay` | `HandlerSlot<Func<int, bool, bool>>` | — | 按天数判定是否强制启动 |
| `RetiresWhen` | `HandlerSlot<Func<ShopSession, bool>>` | — | 提前结束条件 |
| `CategoryPricePercent` / `PricePercent` | `HandlerSlot` | — | 按分类或单件物品返回价格百分比调整 |
| `GenerateVisitors` | `HandlerSlot<Action<ShopSession, GenerateShopCustomers>>` | — | 事件期间追加专属访客 |

## 查询接口与自定义世界日历

店铺按能力接口读取共享日历，三个接口可独立实现并在 `BuiltInFlows.StartingScenarios` 通过 `SetWorldCalendar` 替换：

| 店铺方法 | 返回接口 | 职责 |
| :--- | :--- | :--- |
| `GetMarketPrices()` | `IMarketPrices` | 查询单品与分类当前行情百分比及明细 |
| `GetMarketEvents()` | `IMarketEventCalendar` | 查询生效中的 `MarketOccurrence`、排期传闻、封路与停电标志 |
| `GetOutingEvents()` | `IOutingEventCalendar` | 查询各店铺与目的地的生效外出事件与剩余天数；外部条件改变后调用 `NotifyOutingConditionsChanged()` 刷新 |

营业日切换通过 `OpeningMarketDay.Events` 与 `OpenedMarketDay.Events` 广播事件。需要访问内置日历的排期与彩票成员（`Schedule`、`ScheduleFor`、`IsActive`、`Lottery`）时可读取 `ShopSession.GetMarket()`。

## 相关页面

- [店铺会话与区域](/guide/player-shop/shop-session)
- [外出事件与拾荒](/guide/player-shop/outing-events)
- [查看交易与市场注册流](/reference/flows/commerce/trade)
