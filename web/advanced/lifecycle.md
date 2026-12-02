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
    string StateKey { get; }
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
- `WriteComponentState` / `ReadComponentState` 只读写 `IHostStateComponent` 的永久绑定，遇到未识别的 `StateKey`（例如已卸载模组写入的字段）会原样保留在内存中，下次保存时原样写回。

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
| 固定步长更新 | `IGameItem.OnFixedUpdate(elapsedSeconds)` | 由逻辑持有者（容器、店铺等）每帧驱动一次，不建议 UI 视图层重复调用 |
| 卸载与销毁 | `Unmount()` -> `Destroy()` -> `OnDestroyed()` | `Unmount()` 按挂载逆序调用 `OnUnmount()`；`Destroy()` 触发 `Destroyed` 事件并清空 `Owner` |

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
