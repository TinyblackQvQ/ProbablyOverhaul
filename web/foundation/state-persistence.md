# 状态持久化与变化通知

---

## 一、基本用法（组件持久化与变化通知）

### 1. 保存简单属性（`IItemStateComponent`）

```csharp
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;

public sealed class ChargeState : ItemComponent, IItemStateComponent
{
    public int Charge { get; private set; } = 10;

    public string StateKey => "myfirstmod::component/charge_state";
    public int SchemaVersion => 1;

    public void UseOne()
    {
        Charge--;
        MarkDataChanged(); // 通知挂载在当前物品上的悬浮提示或窗口刷新
    }

    public JObject SaveData() => new() { ["charge"] = Charge };

    public void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion == 1 && data != null)
            Charge = data.Value<int?>("charge") ?? 0;
    }
}
```

### 2. 可选状态与父子物品引用

- **只有触发后才需要存档（`IOptionalItemStateComponent`）**：实现后，当 `HasStoredState == false` 时存档会略过该节点；从缺少该键的快照恢复时自动调用 `ResetState()` 清回默认状态。
- **内部包含子 `IGameItem`（`IItemDocumentStateComponent`）**：不要直接存对象引用，利用参数里的 `operationFactory.WriteReference` / `ReadReference`（或 `Save` / `Restore`）处理子物品，让同一份工厂来管理整棵物品树。

---

## 二、持久化与通知 API 参考（`ProbablyOverhaul.Items`）

### 1. 状态组件接口（`src/base/item/IItemStateComponent.cs`）

```csharp
public interface IItemStateComponent : IItemComponent
{
    string StateKey { get; }
    int SchemaVersion { get; }
    JObject SaveData();
    void ReadData(JObject data, int schemaVersion);
}

public interface IOptionalItemStateComponent : IItemStateComponent
{
    bool HasStoredState { get; }
    void ResetState();
}

public interface IItemDocumentStateComponent : IItemStateComponent
{
    JObject SaveData(IItemFactory operationFactory);
    void ReadData(JObject data, int schemaVersion, IItemFactory operationFactory);
}
```

### 2. 物品组件列表与基类通知（`ItemComponents.cs`、`ItemComponent.cs`）

```csharp
public sealed partial class ItemComponents
{
    public ItemPossession Possession { get; internal set; }
    public IItemStorageAccess Storage { get; }
    public IItemContents Contents { get; }
    public int Count { get; }
    public int InformationVersion { get; }
    public event Action InformationChanged;
    public void NotifyInformationChanged();
    public bool TryGet<T>(out T component) where T : class, IComponent;
    public T Get<T>() where T : class, IComponent;
}

public abstract class ItemComponent : IItemOwnedComponent, IItemComponentLifecycle
{
    public IGameItem Owner { get; }
    protected void MarkDataChanged();
    protected virtual void OnCreated();
    protected virtual void OnDestroyed();
}
```

---

## 三、编写 `Changed` 回调的注意事项

1. **优先监听同一件物品内的变化**：由同一个物品上的另一个组件订阅 `InformationChanged` 或 `Changed` 来更新本物品自身的派生值（例如价格或视觉层）。
2. **避免在相互交互的两端之间做跨物品链式订阅**：跨物品传输（比如 `LiquidTransfer.Pour` 倒液、或者从容器 A 移一件东西到容器 B）是按顺序逐端写入的。当来源端发出通知时，目标端很可能还没有写完。需要两端最终状态的逻辑，应当放在发起本次操作的方法返回之后读取。
3. **随毁随退订**：若窗体或外部对象订阅了组件的 `Changed` / `InformationChanged`，记得在 `mount.OnClose` 或 `OnDestroyed` 时退订。
