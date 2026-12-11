# 外出与地点事件

外出系统由 **目的地定义（`OutsideDestinationDefinition`）**、**活动或商人（`OutingActivity` / `DestinationMerchant`）** 以及 **地点事件（`OutingEventDefinition`）** 组成。

---

## 一、基本用法

### 1. 注册一个自定义外出地点（`OutsideDestinationDefinition`）

```csharp
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

public sealed class ScrapYardActivity : OutingActivity
{
    public override DialogueText ActionName => "翻找废料";

    public override IEnumerable<DialogueText> Describe(ShopSession shop)
    {
        yield return "消耗体力搜索周围废金属。";
    }

    public override bool Available(ShopSession shop) => shop.Player.Get<PlayerProperties>().GetOrDefault(ProbablyOverhaul.Scavenging.ScavengingInjuries.Condition).Severity <= 3;

    public override void Perform(ShopSession shop)
    {
        var scrap = shop.ItemFactory.Create(new ResourceId("ps", "item", "scrap_metal"));
        shop.DropOnOutingGround(scrap);
    }
}

// 在 BuiltInFlows.OutsideDestinations 注册：
plan.OnRegister(BuiltInFlows.OutsideDestinations, destinations =>
{
    var id = new ResourceId("myfirstmod", "outside_destination", "scrap_yard");
    destinations.Register(new OutsideDestinationDefinition(
        id: id,
        name: "废料场",
        enter: shop => { /* 进入地点时的回调 */ },
        onReturn: shop => { /* 返店前的结算逻辑 */ },
        available: shop => shop.Day >= 2)
    {
        Title = destinations.Texts.Bind(id, "title", "老废料场"),
        Activity = new ScrapYardActivity(),
        AllowsHazardousWaste = false,
        UsesCarriedInventory = true
    });
});
```

替换垃圾场时，目的地定义可实现 `IScavengingToolDrops`，用 `DefineFunction<Action<SearchFind>>` 声明 `ToolDrops`。搜索成功后调用 `ToolDrops.Value(new SearchFind(shop, random, drop, roll))`，使用目的地自己的随机源、物品交付和额外抽取操作。原有随身工具及金属扫描仪规则会登记到这份定义。

### 2. 注册一个外出地点事件（`OutingEventDefinition`）

```csharp
plan.OnRegister(BuiltInFlows.OutingEvents, events =>
{
    var destId = new ResourceId("myfirstmod", "outside_destination", "scrap_yard");
    var eventId = new ResourceId("myfirstmod", "outing_event", "rainstorm");

    events.Register(new OutingEventDefinition(
        id: eventId,
        destination: destId,
        title: "暴雨泥泞",
        duration: 2,
        dailyChance: 0.25)
    {
        Description = "地面泥泞导致搜索难度加大。",
        Tone = -1
    });
});
```

---

## 二、核心 API 参考（`ProbablyOverhaul.Shop`）

### 1. `OutsideDestinationDefinition`（`ShopServices.cs`）

```csharp
public class OutsideDestinationDefinition : FunctionDefinition
{
    public ResourceId Id { get; }
    public string Name { get; }
    public DialogueText Title { get; set; }
    public HandlerSlot<Func<ShopSession, bool>> Discovered { get; }
    public ResourceId? SceneId { get; set; }
    public HandlerSlot<Action<Scenes.IScene, Players.Player>> PrepareScene { get; }
    public ResourceId? Ambience { get; set; }
    public string ImageKey { get; set; }
    public string StageArtwork { get; set; }
    public OutingActivity Activity { get; set; }
    public DestinationMerchant Merchant { get; set; }
    public ResourceId? ActivityWindow { get; set; }
    public bool AllowsHazardousWaste { get; set; }
    public bool UsesCarriedInventory { get; set; } = true;

    public OutsideDestinationDefinition(ResourceId id, string name, Action<ShopSession> enter,
        Action<ShopSession> onReturn = null, Func<ShopSession, bool> available = null, Func<ShopSession, bool> discovered = null,
        Action<Scenes.IScene, Players.Player> prepareScene = null);
}
```

### 2. `OutingEventDefinition`、`OutingActivity` & `DestinationMerchant`

```csharp
public sealed class OutingEventDefinition : FunctionDefinition
{
    public ResourceId Id { get; }
    public ResourceId Destination { get; }
    public DialogueText Title { get; }
    public DialogueText Description { get; set; }
    public IReadOnlyList<(DialogueText Text, int Polarity)> Details { get; set; }
    public int Tone { get; set; }
    public int Duration { get; }
    public DayOfWeek? Weekday { get; }
    public double DailyChance { get; }
    public HandlerSlot<Func<ShopSession, bool>> Applies { get; }
    public bool ClosesDestination { get; set; }
    public IReadOnlyDictionary<ResourceId, double> Effects { get; }
    public void SetEffects(DefinitionWriter<OutingEventDefinition> writer, IReadOnlyDictionary<ResourceId, double> values);

    public OutingEventDefinition(ResourceId id, ResourceId destination, DialogueText title,
        int duration = 1, DayOfWeek? weekday = null, double dailyChance = 0,
        IReadOnlyDictionary<ResourceId, double> effects = null);
}

public abstract class OutingActivity
{
    public abstract DialogueText ActionName { get; }
    public abstract IEnumerable<DialogueText> Describe(ShopSession shop);
    public abstract bool Available(ShopSession shop);
    public abstract void Perform(ShopSession shop);
}

public sealed class DestinationMerchant
{
    public ResourceId Customer { get; }
    public int StockWidth { get; }
    public int StockHeight { get; }
    public DestinationMerchant(ResourceId customer, int stockWidth, int stockHeight);
}
```

### 3. `ShopTravel` 与地点及外出操作

通过 `shop.Get<ShopTravel>()` 访问以下操作。

- `CanOpenTransit` / `CanTravelTo(OutsideDestinationDefinition)` / `OutingRestNightsLeft`
- `TryTravelTo(ResourceId id)` / `TryTravelTo(ResourceId id, IGameItem backpack)`
- `TryReturnFromOutside()` / `TryReturnFromOutside(bool abandonGroundItems)`
- `CurrentDestination`、`IsOutside`、`HasMerchantCounters`、`OutingGround`、`OutingItems()`
- `TryDoOutingActivity()`、`DropOnOutingGround(IGameItem)`、`CanMoveOutingItem`、`TryMoveOutingItem`、`TryDropCarriedItem`、`TryCollectGroundItem`
- `WorldMarketCalendar` 上提供 `StartOutingEvent`、`RemainingOutingDays`、`ActiveOutings` 与 `OutingModifier`

### 拾荒次数与受伤概率

垃圾场的 `ScavengingDestination.Preview` 同时供界面和实际搜索调用。特性在玩家的 `ScavengingRisk.AdjustLimit` 和 `CanSearch` 上挂载规则，移除时按来源撤销。个人次数通过准入后才加入店铺的 `ScavengingConditions.ExtraAttempts`，最后扣去本次已经搜索的次数。玩家和地点分别持有风险倍率。给工具装配 `OutingTool(kind)`，其中 kind 是 `outing_tool` 类型的 RID。调用玩家的 `BindRiskTool(kind, multiplier)` 注册风险倍率，释放返回的句柄即可撤销。同类工具有任意一件在随身槽、外出地面或其未锁定的容器中就会生效。地点事件按世界排期，由各店分别判断适用条件。外部条件变化时调用世界日历的 `NotifyOutingConditionsChanged()`。

第三方可在目的地注册阶段编辑 `ScavengingDestination.ToolDrops`。它只在本次搜到物品后执行，回调通过 `SearchFind.Random` 使用本次随机序列，通过 `DropItem` 或 `RollItem` 生成战利品。螺丝刀、剪线钳、焊机和扫描仪按该顺序结算。相同种类的工具只进行一次额外掉落判定。
