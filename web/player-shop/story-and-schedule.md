# 剧情与日程

顾客与剧情分为三块协作：**顾客定义（`CustomerDefinition`）**、**单次到访实例（`ShopVisit`）** 与 **剧情事件（`StoryEventDefinition` / `IStoryEvent`）**。

剧情事件的激活、监听挂载与结束清理流转如下：

```mermaid
stateDiagram-v2
    [*] --> Inactive : "InitiallyActive = false"
    [*] --> Active : "InitiallyActive = true"
    Inactive --> Active : "scope.Activate(id) 或 After 条件触发"
    Active --> Active : "场景卸载并重新进入时重新 Mount(scope)"
    Active --> Finished : "scope.Finish() 触发，自动释放 On / Track 订阅"
    Finished --> Active : "Repeatable = true 且再次激活"
```

---

## 一、基本用法

### 1. 注册一个带交易能力的自定义顾客（`BuiltInFlows.Customers`）

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

plan.OnRegister(BuiltInFlows.Customers, customers =>
{
    var id = new ResourceId("myfirstmod", "customer", "night_collector");

    var def = new CustomerDefinition(
        id: id,
        name: "夜班收藏家",
        arrive: shop =>
        {
            // 到达柜台时发起对话、摆放货物等
        },
        depart: shop =>
        {
            // 离开时的清理或旗标写入
        },
        available: shop => shop.Day >= 3)
    {
        RevisitDays = 4,
        IsMinorVisitor = false
    };

    def.Extend((shop, visit) =>
    {
        // 在此向每次进店生成的 ShopVisit 装配 ICustomerInterests、ITradeAbility 或自定义治安规则
    });

    customers.Register(def);
});
```

### 2. 注册监听型与链式剧情事件（`BuiltInFlows.StoryEvents`）

```csharp
using ProbablyOverhaul.Story;

var storeScene = new ResourceId("ps", "scene", "store");
var introId = new ResourceId("myfirstmod", "story", "collector_intro");
var followUpId = new ResourceId("myfirstmod", "story", "collector_followup");

plan.OnRegister(BuiltInFlows.StoryEvents, stories =>
{
    stories.Register(StoryEventDefinition.Listen(
        id: introId,
        scene: storeScene,
        mount: scope =>
        {
            var shop = scope.Scene<ShopSession>();
            scope.On(shop.Events.GetEvent<OpeningShopCustomers>(), e =>
            {
                if (shop.Day == 5)
                {
                    e.Queue.Add(new ShopVisit(new ResourceId("myfirstmod", "customer", "night_collector")));
                    scope.Finish(); // 完成后会自动触发下方 After 链接的后续事件
                }
            });
        },
        initiallyActive: true));

    // 当 introId 完成后自动激活 followUpId
    stories.Register(StoryEventDefinition.After<IStoryEvent>(
        rule: new ResourceId("myfirstmod", "story_link", "intro_to_followup"),
        scene: storeScene,
        source: introId,
        target: followUpId));
});
```

---

## 二、核心 API 参考

### 1. 顾客模板与来访宿主（`ProbablyOverhaul.Shop`，`ShopServices.cs`、`ShopVisit.cs`）

```csharp
public sealed class CustomerDefinition : FunctionDefinition
{
    public ResourceId Id { get; }
    public string Name { get; }
    public DialogueText LocalizedName { get; set; }
    public bool RequiresInvitation { get; }
    public bool RequiresVisitBeforeClosing { get; set; }
    public int RevisitDays { get; set; }
    public IWritableBaseProperty<int> RevisitInterval { get; }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }
    public HandlerSlot<Action<ShopSession>> Arrive { get; }
    public HandlerSlot<Action<ShopSession>> Depart { get; }
    public bool IsMinorVisitor { get; set; }
    public ResourceId? RandomWarrant { get; set; }
    public CustomerTrade Trade { get; set; }
    public HandlerSlot<Action<ShopSession, ShopVisit>> Assemble { get; }

    public void Extend(Action<ShopVisit> configure);
    public void Extend(Action<ShopSession, ShopVisit> configure);

    public static CustomerDefinition Invited(ResourceId id, string name, Action<ShopSession> arrive,
        Action<ShopSession> depart = null, Func<ShopSession, bool> available = null);
    public CustomerDefinition(ResourceId id, string name, Action<ShopSession> arrive,
        Action<ShopSession> depart = null, Func<ShopSession, bool> available = null);
}

public sealed class ShopVisit : StatefulComponentHost
{
    public ResourceId Customer { get; }
    public ResourceId? Attraction { get; set; }
    public JObject Data { get; }
    public long? Budget { get; }
    public bool RequireVariety { get; set; }
    public bool RefusesContraband { get; set; }
    public CustomerPurchases Purchases { get; }

    public ShopVisit(ResourceId customer, JObject data = null);
}
```

香水作用于来访者的 `PerfumeInfluence` 组件。议价分析用 `visit.GetBargainBonus()` 读取，`visit.TryApplyBargainAnalysis(bonus, consume)` 在扣费成功后登记一次。举报剧情用 `visit.TryGet<IArrestConversation>(out var script)` 获取应答脚本。

- 通过 `CustomerDefinition.Invited(...)` 创建的角色标记 `RequiresInvitation = true`，不会出现在日常普通随机访客池，必须由剧情或排程主动放入队伍。

### 2. 剧情事件与作用域（`ProbablyOverhaul.Story`，`StoryDefinition.cs`、`StoryEventHost.cs`）

```csharp
public interface IStoryEvent
{
    void Mount(StoryEventScope scope);
}

public sealed class StoryEventDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId Scene { get; }
    public bool InitiallyActive { get; }
    public bool Repeatable { get; }
    public StoryLink Link { get; }

    public static StoryEventDefinition Create<T>(ResourceId id, ResourceId scene, Func<T> create,
        bool initiallyActive = false, bool repeatable = false) where T : class, IStoryEvent;
    public static StoryEventDefinition Listen(ResourceId id, ResourceId scene, Action<StoryEventScope> mount,
        bool initiallyActive = false, bool repeatable = false);
    public static StoryEventDefinition After<T>(ResourceId rule, ResourceId scene, ResourceId source, ResourceId target,
        Func<T, bool> when = null) where T : class, IStoryEvent;
}

public sealed class StoryEventScope
{
    public ResourceId Id { get; }
    public JObject State { get; }

    public T Scene<T>() where T : class;
    public StoryStatus Status(ResourceId id);
    public void On<T>(IEventSource<T> channel, Action<T> callback);
    public void OnFinished<T>(ResourceId source, Action<T> callback) where T : class, IStoryEvent;
    public void Track(IDisposable subscription);
    public bool Activate(ResourceId id);
    public void Finish();
}
```

- 在 `StoryEventScope` 内使用 `scope.On(...)` 或 `scope.Track(...)` 注册的事件监听会在剧情完成或场景卸载时自动销毁，不需要手动管理退订。
- 跨天持久状态建议写入 `scope.State`（`JObject`）或玩家持有的 `StoryFlags`。
