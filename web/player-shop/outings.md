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

    public override bool Available(ShopSession shop) => ProbablyOverhaul.Scavenging.ScavengingInjuries.Read(shop.Player).Severity <= 3;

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
        Discovered = _ => true,
        Activity = new ScrapYardActivity(),
        AllowsHazardousWaste = false,
        UsesCarriedInventory = true
    });
});
```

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
public sealed class OutsideDestinationDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public string Name { get; }
    public DialogueText Title { get; set; }
    public Func<ShopSession, bool> Discovered { get; set; }
    public ResourceId? SceneId { get; set; }
    public Action<Scenes.IScene, Players.Player> PrepareScene { get; set; }
    public ResourceId? Ambience { get; set; }
    public string ImageKey { get; set; }
    public string StageArtwork { get; set; }
    public OutingActivity Activity { get; set; }
    public DestinationMerchant Merchant { get; set; }
    public ResourceId? ActivityWindow { get; set; }
    public bool AllowsHazardousWaste { get; set; }
    public bool UsesCarriedInventory { get; set; } = true;

    public OutsideDestinationDefinition(ResourceId id, string name, Action<ShopSession> enter,
        Action<ShopSession> onReturn = null, Func<ShopSession, bool> available = null);
}
```

### 2. `OutingEventDefinition`、`OutingActivity` & `DestinationMerchant`

```csharp
public sealed class OutingEventDefinition : IContentDefinition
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
    public Func<ShopSession, bool> Applies { get; set; }
    public bool ClosesDestination { get; set; }
    public IReadOnlyDictionary<ResourceId, double> Effects { get; set; }

    public OutingEventDefinition(ResourceId id, ResourceId destination, DialogueText title,
        int duration = 1, DayOfWeek? weekday = null, double dailyChance = 0);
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

### 3. `ShopSession` 与地点/外出操作方法

- `CanOpenTransit` / `CanTravelTo(OutsideDestinationDefinition)` / `OutingRestNightsLeft`
- `TryTravelTo(ResourceId id)` / `TryTravelTo(ResourceId id, IGameItem backpack)`
- `TryReturnFromOutside()` / `TryReturnFromOutside(bool abandonGroundItems)`
- `CurrentDestination`、`IsOutside`、`HasMerchantCounters`、`OutingGround`、`OutingItems()`
- `TryDoOutingActivity()`、`DropOnOutingGround(IGameItem)`、`CanMoveOutingItem`、`TryMoveOutingItem`、`TryDropCarriedItem`、`TryCollectGroundItem`
- `WorldMarketCalendar` 上提供 `StartOutingEvent`、`RemainingOutingDays`、`ActiveOutings` 与 `OutingModifier`
