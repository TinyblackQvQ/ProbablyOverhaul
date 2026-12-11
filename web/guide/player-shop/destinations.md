# 外出地点

外出目的地（`OutsideDestinationDefinition`，位于 `ProbablyOverhaul.Shop`）在 `BuiltInFlows.OutsideDestinations` 阶段注册，每个地点可挂载一段交互活动（`OutingActivity`）或驻点商人（`DestinationMerchant`）。

## 定义活动并注册目的地

```csharp
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Shop;

public sealed class ScrapYardActivity : OutingActivity
{
    public override DialogueText ActionName => "Search scrap";

    public override IEnumerable<DialogueText> Describe(ShopSession shop)
    {
        yield return "Spend energy searching nearby scrap metal.";
    }

    public override bool Available(ShopSession shop)
        => shop.Player.Properties.GetOrDefault(ScavengingInjuries.Condition).Severity <= 3;

    public override void Perform(ShopSession shop)
    {
        var scrap = shop.ItemFactory.Create(new ResourceId("ps", "item", "scrap_metal"));
        shop.DropOnOutingGround(scrap);
    }
}

plan.OnRegister(BuiltInFlows.OutsideDestinations, destinations =>
{
    var id = new ResourceId("mymod", "outside_destination", "scrap_yard");
    destinations.Register(new OutsideDestinationDefinition(
        id: id,
        name: "Scrap Yard",
        enter: shop => { },
        onReturn: shop => { },
        available: shop => shop.Day >= 2)
    {
        Title = destinations.Texts.Bind(id, "title", "Old Scrap Yard"),
        Activity = new ScrapYardActivity(),
        UsesCarriedInventory = true
    });
});
```

## `OutsideDestinationDefinition` 关键属性

| 属性 / 槽位 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `Id` / `Name` / `Title` | `ResourceId` / `string` / `DialogueText` | 必填 / 必填 / `null` | 目的地标识与展示标题 |
| `Activity` | `OutingActivity` | `null` | 抵达后可重复执行的活动逻辑 |
| `Merchant` | `DestinationMerchant` | `null` | 驻点商人（`customer`、`stockWidth`、`stockHeight`） |
| `SceneId` / `ActivityWindow` | `ResourceId?` | `null` | 关联自定义场景或活动窗口 ID |
| `PreviewSprite` / `StageBackdropSprite` | 资源引用 | — | 经 `AssetCatalog` 解析的地图预览图与舞台背景 |
| `ImageKey` / `StageArtwork` / `Ambience` | `string` / `ResourceId?` | `null` | 图集键与环境音 |
| `UsesCarriedInventory` | `bool` | `true` | 是否携带玩家随身槽位外出 |
| `AllowsHazardousWaste` | `bool` | `false` | 是否允许带入/处置危险废弃物 |
| `Discovered` | `HandlerSlot<Func<ShopSession, bool>>` | — | 地图上是否已解锁可见 |
| `PrepareScene` | `HandlerSlot<Action<IScene, Player>>` | — | 切换到目的地场景前的初始化槽位 |

## `ShopSession` 外出控制方法

- 出发与返店：`CanOpenTransit`、`CanTravelTo(def)`、`OutingRestNightsLeft`、`TryTravelTo(id, backpack)`、`TryReturnFromOutside(abandonGroundItems)`
- 地面与物品：`CurrentDestination`、`IsOutside`、`HasMerchantCounters`、`OutingGround`、`OutingItems()`、`TryDoOutingActivity()`、`DropOnOutingGround(item)`、`CanMoveOutingItem`、`TryMoveOutingItem`、`TryDropCarriedItem`、`TryCollectGroundItem`

## 相关页面

- [外出事件与拾荒](/guide/player-shop/outing-events)
- [随身背包与手持槽](/guide/player-shop/inventory)
- [查看外出与拾荒注册流](/reference/flows/world/scavenging)
