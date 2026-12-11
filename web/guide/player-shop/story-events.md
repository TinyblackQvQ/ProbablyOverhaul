# 剧情事件与日程

剧情事件（`StoryEventDefinition` / `IStoryEvent`，位于 `ProbablyOverhaul.Story`）在 `BuiltInFlows.StoryEvents` 阶段注册，并通过 `StoryEventScope` 管理监听挂载、前置串联与自动清理。

## 生命周期状态机

```mermaid
stateDiagram-v2
    [*] --> Inactive : "InitiallyActive = false"
    [*] --> Active : "InitiallyActive = true"
    Inactive --> Active : "scope.Activate(id) 或 After 条件触发"
    Active --> Active : "重新进入场景时再次 Mount(scope)"
    Active --> Finished : "scope.Finish() 释放全部 On / Track 订阅"
    Finished --> Active : "Repeatable = true 且再次激活"
```

## 注册监听型与链式事件

```csharp
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

var storeScene = new ResourceId("ps", "scene", "store");
var introId = new ResourceId("mymod", "story", "collector_intro");
var followUpId = new ResourceId("mymod", "story", "collector_followup");

plan.OnRegister(BuiltInFlows.StoryEvents, stories =>
{
    stories.Register(StoryEventDefinition.Listen(
        id: introId,
        scene: storeScene,
        mount: scope =>
        {
            var shop = scope.Scene<ShopSession>();
            scope.On(shop.GeneratingOpeningCustomers, e =>
            {
                if (shop.Day != 5) return;
                e.Queue.Add(new ShopVisit(new ResourceId("mymod", "customer", "night_collector")));
                scope.Finish();
            });
        },
        initiallyActive: true));

    stories.Register(StoryEventDefinition.After<IStoryEvent>(
        rule: new ResourceId("mymod", "story_link", "intro_to_followup"),
        scene: storeScene,
        source: introId,
        target: followUpId));
});
```

## 工厂方法与 `StoryEventScope`

| 类型 | 成员 | 说明 |
| :--- | :--- | :--- |
| `StoryEventDefinition` | `Create<T>(id, scene, create, initiallyActive, repeatable)` | 绑定自定义 `IStoryEvent` 类 |
| `StoryEventDefinition` | `Listen(id, scene, mount, initiallyActive, repeatable)` | 用委托快速声明监听型事件 |
| `StoryEventDefinition` | `After<T>(rule, scene, source, target, when)` | 源事件完成且满足条件时自动激活目标事件 |
| `StoryEventScope` | `Id`、`State` | 事件 ID 与跨天持久化的 `JObject` 状态段 |
| `StoryEventScope` | `Scene<T>()` / `Status(id)` | 获取当前场景对象（如 `ShopSession`）与查询其他事件状态 |
| `StoryEventScope` | `On(channel, callback)` / `OnFinished<T>(source, cb)` / `Track(disposable)` | 托管订阅，事件完成或场景卸载时自动退订释放 |
| `StoryEventScope` | `Activate(id)` / `Finish()` | 显式激活下游事件或结束当前事件 |

全局跨事件旗标建议存入 `StoryFlags`，仅属于本事件的进度直接写入 `scope.State`。

## 相关页面

- [顾客定义与来访](/guide/player-shop/customers)
- [市场日历与事件](/guide/player-shop/market-calendar)
- [查看剧情与访客注册流](/reference/flows/world/story)
