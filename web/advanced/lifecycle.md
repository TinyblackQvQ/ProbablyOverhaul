# 生命周期管理

本章说明对象组件宿主、物品、场景与窗口从创建、挂载、每帧更新到卸载和销毁的完整调用链与生命周期。

## 生命周期总览

框架中的四类核心对象各自遵循明确的创建、挂载与清理顺序：物品实例区分为数据生命周期（`ItemLifecycle`）与运行时挂载状态（`ItemMountState`）；非物品对象（`ShopVisit`、`Player`）通过 `StatefulComponentHost` 管理永久绑定与临时效果层；场景与窗口由 `SceneHost` 与 `WindowHost` 严格在主线程驱动。

### 1. 物品数据生命周期与挂载状态

```mermaid
flowchart LR
    Def["ItemDefinition 组装 (ItemBuilder.Add)"] --> Create["ItemFactory.Create / Restore"]
    Create --> C["Constructing: Attach + OnCreated()"]
    C -->|"仅 Create 执行"| Init["InitializeNew() + definition initializers"]
    C -->|"Restore 恢复"| Alive["Alive 状态"]
    Init --> Alive
    Alive -->|"Mount(context)"| Mounted["Mounted: OnMount + OnFixedUpdate"]
    Mounted -->|"Unmount()"| Alive
    Alive -->|"Destroy()"| Destroyed["Destroyed: OnDestroyed() + Destroyed 事件"]
    Mounted -->|"Destroy()"| Destroyed
```

```mermaid
stateDiagram-v2
    [*] --> Unmounted
    Unmounted --> Mounting : "Mount(context)"
    Mounting --> Mounted : "全部 IItemRuntimeLifecycle.OnMount 成功"
    Mounting --> Unmounting : "中途异常时回滚"
    Mounted --> Unmounting : "Unmount() 或 Destroy()"
    Unmounting --> Unmounted : "逆序 OnUnmount 完成"
    Unmounting --> Faulted : "OnUnmount 抛出异常"
```

---

## API 参考

### 一、组件与持久化宿主：`IComponentHost`、`ComponentHost`、`StatefulComponentHost`

命名空间：`ProbablyOverhaul.Components`

```csharp
public interface IComponent { }

public interface IComponentHost
{
    T Get<T>() where T : class, IComponent;
    bool TryGet<T>(out T component) where T : class, IComponent;
}

public class ComponentHost : IComponentHost
{
    public virtual void Set<T>(T component) where T : class, IComponent;
    protected bool RemoveBinding<T>(T expected) where T : class, IComponent;
    protected void ClearBindings();
    public virtual bool TryGet<T>(out T component) where T : class, IComponent;
    public virtual T Get<T>() where T : class, IComponent;
}
```

对于支持临时覆盖层和 JSON 读写的宿主（如 `ShopVisit`），使用 `StatefulComponentHost`：

```csharp
public interface IHostStateComponent : IComponent
{
    ResourceId StateId { get; }
    JObject SaveState(IItemFactory factory);
    void RestoreState(JObject state, IItemFactory factory);
}

public interface IHostComponentLifetime : IComponent
{
    void OnRemoved();
}

public class StatefulComponentHost : ComponentHost, IDisposable
{
    public override void Set<T>(T component);
    public bool Remove<T>(T expected) where T : class, IComponent;
    public IDisposable Override<T>(T component) where T : class, IComponent;
    public override bool TryGet<T>(out T component);
    protected virtual void RequireComponentChange();
    protected void WriteComponentState(JObject snapshot, IItemFactory factory);
    protected void ReadComponentState(JToken sections, IItemFactory factory,
        Dictionary<string, IHostStateComponent> alreadyRead = null);
    public virtual void Dispose();
}
```

- `Set<T>` 写入永久组件绑定；若被替换的旧实例不再被该宿主上的任何接口或覆盖层引用，触发 `IHostComponentLifetime.OnRemoved()`。
- `Override<T>(component)` 压入一个临时效果层并返回一个 `IDisposable` 句柄；多个覆盖层可以以任意顺序 `Dispose()` 释放，栈顶生效且**不会被序列化**。
- `WriteComponentState` / `ReadComponentState` 只读写 `IHostStateComponent` 的永久绑定，遇到未识别的 `StateId.FullId`（例如已卸载模组写入的字段）会原样保留在内存中，下次保存时原样写回。

```mermaid
flowchart TD
    Query["host.TryGet(out T)"] --> CheckLayer{"layers 存在该接口的覆盖层?"}
    CheckLayer -->|"是"| Top["返回栈顶 Override 实例"]
    CheckLayer -->|"否"| Base["返回 Set 写入的永久绑定"]
    Base --> Persist["WriteComponentState / ReadComponentState 读写 IHostStateComponent"]
    DisposeHandle["Override 返回的 IDisposable.Dispose()"] --> Pop["从栈中移除对应层"]
    Pop --> Removed{"旧实例已无任何绑定或覆盖引用?"}
    Removed -->|"是"| Callback["触发 IHostComponentLifetime.OnRemoved()"]
```

---

### 二、物品生命周期与装配：`IGameItem`、`ItemBuilder`、`ItemFactory`、`ItemComponent`

命名空间：`ProbablyOverhaul.Items`

```csharp
public enum ItemLifecycle { Constructing, Alive, Destroyed }
public enum ItemMountState { Unmounted, Mounting, Mounted, Unmounting, Faulted }

public interface IGameItem : IComponentHost, IDisposable, IFixedUpdatable
{
    int InstanceId { get; }
    ItemDefinition Definition { get; }
    long BaseUnitValue { get; }
    long UnitValue { get; }
    string DisplayName { get; }
    string Description { get; }
    string CustomName { get; set; }
    string CustomDescription { get; set; }
    IItemShape Shape { get; }
    IItemStorageAccess Storage { get; }
    ItemCategories Categories { get; }
    ItemComponents Components { get; }
    ItemLifecycle Lifecycle { get; }
    ItemMountState MountState { get; }
    ItemRuntimeContext Runtime { get; }
    bool IsMounted { get; }
    void Mount(ItemRuntimeContext context);
    void Unmount();
    event Action<IGameItem> Destroyed;
    void Destroy();
}
```

#### 组件生命周期接口与基类

```csharp
public interface IItemComponent : IComponent { }

public interface IItemOwnedComponent : IItemComponent
{
    IGameItem Owner { get; }
}

public interface IStatelessComponent : IItemComponent { }
public interface ISharableComponent : IStatelessComponent { }

public interface IItemNewInstanceInitializer : IItemOwnedComponent
{
    void InitializeNew();
}

public interface IItemComponentLifecycle : IItemComponent
{
    void OnCreated();
    void OnDestroyed();
}

public interface IItemRuntimeLifecycle : IItemComponent
{
    void OnMount(ItemRuntimeContext context);
    void OnUnmount();
}

public abstract class ItemComponent : IItemOwnedComponent, IItemComponentLifecycle
{
    public IGameItem Owner { get; }
    protected void MarkDataChanged();
    protected virtual void OnCreated() { }
    protected virtual void OnDestroyed() { }
}
```

| 阶段 | 回调 / 条件 | 注意事项 |
| :--- | :--- | :--- |
| 构造装配 | `ItemBuilder.Add<T>` -> `Attach(owner)` | 每个 `ItemComponent` 实例只能附着一次；`ISharableComponent` 禁止带状态、拥有者或帧更新 |
| 数据就绪 | `IItemComponentLifecycle.OnCreated()` | 后台批量创建（`PrepareCreateManyAsync`）时可能在工作线程运行，不要在此访问 Unity 对象或全局事件总线 |
| 新物品初始化 | `IItemNewInstanceInitializer.InitializeNew()` | 仅在首次创建时运行；从存档反序列化恢复时跳过 |
| 挂载运行时 | `IGameItem.Mount(context)` -> `IItemRuntimeLifecycle.OnMount(context)` | 严格要求在主线程调用，挂载异常时会自动逆序卸载已挂载组件 |
| 固定步长更新 | `IGameItem.OnFixedUpdate(elapsedSeconds)` | 店铺、容器按持有关系逐层分发，每个 PO Tick 推进一次 |
| 卸载与销毁 | `Unmount()` -> `Destroy()` -> `OnDestroyed()` | `Unmount()` 按挂载逆序调用 `OnUnmount()`；`Destroy()` 触发 `Destroyed` 事件并清空 `Owner` |

#### 本局、玩家与物品的装配

`StartingScenarios` 的 `writer.OnRunCreated(run => ...)` 对新局和恢复各执行一次。此时玩家已创建，店铺随后装配。通过 `run.Set<T>(...)` 挂载的永久 `IHostStateComponent` 与玩家和柜台共用一次物品快照。只在开局发给玩家的奖励仍走 `OnStartingRun`。剧情宿主登记每局的 `StoryProgress` 和每个玩家的 `StoryFlags`。

物品定义由所属玩法登记。另一玩法可以在 Items 的后处理阶段读取该定义，再挂载使用能力。医疗提供绷带和 `IDressingMaterial`，拾荒提供玩家属性 `ScavengingInjuries.Condition`，以及医疗用品的 `IPlayerItemUse`。物品扩展在同一注册批次中通过 `writer.Items.TryGetShared<DressingUseRules>(id, out var rules)` 取得 `CanUse`、`TryUse` 两个函数槽，通过 `writer.Edit(...)` 安装前后回调或替换。玩家伤势用 `player.Get<PlayerProperties>().GetProperty(ScavengingInjuries.Condition)` 取得可修饰属性，基础值随玩家保存，临时修饰由其提供者管理。

在 Items 注册阶段声明共享敷料能力即可自动接入。按实例装配敷料时，可在定义上声明 `ps::category/wound_dressing`。在拾荒后处理完成后才新增敷料时，用 `DressingUseRules.Attach(writer, definition)` 显式接入。已有的物品使用行为优先。能力发现只在注册阶段遍历目录一次。

伤势由严重程度、是否稳定及是否刚受伤组成。拾荒读取生效的刚受伤标志。外部治疗可调用 `player.Get<IScavengingInjuries>().TryTreat(healing)`。临时伤势修饰会覆盖整个状态，覆盖期间敷料不可使用。每晚结算基础伤势，撤销修饰后即可看到恢复结果。

#### PO 固定时钟

在店铺按反引号打开控制台。`/tick set 20` 设为每游戏秒 20 Tick，每步推进 0.05 秒。`/tick pause` 暂停固定模拟，`/tick step` 推进一步，`/tick step 12` 跨帧完成十二步后保持暂停。`/tick resume` 恢复自动推进。暂停时输入、窗口和绘制仍可用，恢复时从当前状态继续。根场景切换或恢复自动推进时会取消剩余手动步数。

调试图层默认关闭。按住 F3 再按 F 或 T，分别切换 FPS、TPS 图表。F5 保留快速保存。在控制台输入 `/debug show stats FPS,TPS` 或 `/debug hide stats TPS` 可分别开启或隐藏指定指标，省略指标时作用于两项。关闭控制台后图表继续显示。两张图分别记录最近 60 个采样窗口，每个窗口至少一秒；FPS 是帧数除以实际时长，TPS 是完成的固定步数除以同一时长。TPS 旁显示目标值。

模组可以在注册期提供启动默认值，也可以在运行中读取或修改当前时钟。

```csharp
plan.OnRegister(BuiltInFlows.Settings, writer => writer.SetDefaultTickRate(30));

// runtime 是挂载时收到的 ItemRuntimeContext。
runtime.Loop.SetTickRate(20);
double target = runtime.Loop.TargetTicksPerSecond;
double? actual = runtime.Loop.ActualTicksPerSecond;
```

Unity 接入在启动时取其固定步长作为缺省值。随后每帧将游戏时间和未缩放时间交给 Core。Core 在主线程依次派发固定步逻辑与渲染状态，再派发一次普通帧更新。调频保留尚未推进的游戏秒数，运行时修改随本次应用结束。过夜模拟继续由相应玩法按跳过的游戏时长执行。

长帧每帧最多补 8 Tick，另留最多 8 Tick 供后续帧追赶，超出这两个预算的旧时间会舍弃。根场景关闭时清除余量。每 Tick 的主要成本取决于活跃场景的固定更新接收者、已挂载物品及可见渲染状态。时钟通过预绑定引用派发，统计每帧只累计时间和完成数。开启图层后才创建视图并订阅采样。每个可见图表使用一个有界网格和固定数组，在主线程每次采样后更新。Unity 实机帧耗时尚未测量。

#### `ItemBuilder` 与 `IItemFactory` / `ItemFactory`

```csharp
public sealed class ItemBuilder
{
    public IItemFactory Factory { get; }
    public ItemBuilder(IItemFactory factory = null);
    public void Add<T>(IItemComponent component) where T : class, IComponent;
    public bool TryGet<T>(out T component) where T : class, IComponent;
    public bool Remove<T>() where T : class, IComponent;
}

public interface IItemFactory
{
    ItemDataDocument Document { get; }
    TResult WithSharedReferences<TResult>(Func<IItemFactory, TResult> operation);
    JToken WriteReference(IGameItem target);
    ItemReference ReadReference(JToken reference);

    IGameItem Create(string itemID);
    IGameItem Create(ResourceId itemID);
    IGameItem Create(ItemDefinition definition);
    IGameItem Create(ItemDefinition definition, Action<IGameItem> initialize);

    JObject Save(IGameItem item);
    JObject SaveMany(IEnumerable<IGameItem> items);
    string SaveToString(IGameItem item);
    IGameItem Restore(JObject data);
    IGameItem Restore(string data);
    IReadOnlyList<IGameItem> RestoreMany(JObject data);

    Task<PreparedItemBatch> PrepareCreateManyAsync(IReadOnlyList<ItemDefinition> definitions,
        int maximumConcurrency = 0, CancellationToken cancellationToken = default);
    Task<PreparedItemBatch> PrepareRestoreManyAsync(JObject data,
        int maximumConcurrency = 0, CancellationToken cancellationToken = default);
    IReadOnlyList<IGameItem> Complete(PreparedItemBatch batch);

    void ApplyData(IGameItem item, JObject data);
    void ApplyData(IGameItem item, string data);
    void ApplyData(IGameItem item, IGameItem source);
}
```

- `WithSharedReferences` / `WriteReference` / `ReadReference`：当一个包裹文档需要跨多个独立物品根节点建立引用关系时，使用该作用域统一编号。

---

### 三、场景与窗口宿主：`SceneDefinition`、`SceneHost`、`WindowHost`

命名空间：`ProbablyOverhaul.Scenes`

```csharp
public interface IScene
{
    void Mount(ItemRuntimeContext runtime);
    void Unmount();
}

public interface ISceneExtension
{
    void Mount();
    void Unmount();
}

public abstract class SceneDefinition : IContentDefinition
{
    public ResourceId Id { get; }
}

public sealed class SceneDefinition<TScene> : SceneDefinition where TScene : class, IScene
{
    public HandlerSlot<Func<TScene>> Factory { get; }
    public SceneDefinition(ResourceId id, Func<TScene> factory);
    public void Extend(Action<TScene> extension);
    public void Extend(Func<TScene, ISceneExtension> create);
}

public sealed class SceneHost : IUpdatable, IFixedUpdatable, ILateUpdatable, IDisposable
{
    public ItemRuntimeContext Runtime { get; }
    public IScene Active { get; }
    public SceneDefinition ActiveDefinition { get; }

    public SceneHost(SceneRegistry registry, ItemRuntimeContext runtime, Action<IScene> prepare = null);
    public void BeginLoading(ResourceId destination);
    public void Open(SceneDefinition definition);
    public void Close();
    public void Dispose();
}
```

- 切换到新场景时，`SceneHost.Open` 先按逆序卸载旧场景的所有 `ISceneExtension` 和旧 `IScene`，再创建新场景、调用 `Mount(Runtime)` 并依次挂载新扩展；任何步骤抛出异常都会立刻执行回滚卸载并包装为 `AggregateException`。

```mermaid
sequenceDiagram
    participant Caller as 调用方
    participant Host as SceneHost
    participant Old as 旧 Scene 与 Extensions
    participant New as 新 Scene 与 Extensions

    Caller->>Host: Open(definition)
    Host->>Old: 逆序执行 Extension.Unmount() 与 OldScene.Unmount()
    Host->>New: Factory.Create() 创建新场景实例
    Host->>New: prepare(New) 并调用 NewScene.Mount(Runtime)
    Host->>New: 顺序执行 Extension.Mount() 并绑定 Update/FixedUpdate/LateUpdate
    alt 挂载期间任一步骤抛出异常
        Host->>New: 立即逆序执行清理 Unmount()
        Host-->>Caller: 抛出原始异常或 AggregateException
    end
```

#### 窗口宿主：`IWindow`、`IWindowFocus`、`IWindowScene`、`WindowHost`

```csharp
public interface IWindow
{
    void Mount(WindowHost host);
    void Unmount();
}

public interface IWindowFocus
{
    void BringToFront();
}

public interface IWindowScene : IScene
{
    WindowHost Windows { get; }
}

public sealed class WindowHost : IDisposable
{
    public IWindowScene Scene { get; }
    public IWindow Top { get; }
    public int Count { get; }
    public IWindow this[int index] { get; }
    public event Action<IWindow> Closed;

    public WindowHost(IWindowScene scene, Action raiseLayer = null);
    public void Register(ResourceId id, Func<IWindow> factory); // Id.Kind 必须为 "window"
    public bool IsRegistered(ResourceId id);
    public bool TryGetOpen(ResourceId id, out IWindow window);
    public bool IsOpen(ResourceId id);
    public bool IsMounted(IWindow window);

    public IWindow Open(ResourceId id);
    public void Mount(IWindow window);
    public bool Focus(IWindow window);
    public bool Close(ResourceId id);
    public bool CloseTop();
    public bool Close(IWindow window);
    public void Update(double elapsedSeconds);
    public void Dispose();
}
```

- 命名窗口（`Open(ResourceId)`）若已打开则直接调用 `Focus` 置顶；匿名多开窗口（如物品容器窗口）则每次实例化后通过 `Mount(IWindow)` 推入栈顶，并按后进先出顺序管理 `BringToFront` 与 `CloseTop`。
