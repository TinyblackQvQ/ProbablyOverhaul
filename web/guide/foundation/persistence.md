# 状态持久化

物品组件的存档数据以 `JObject` 形式按 **`StateKey`** 分段保存，每段独立携带 **`SchemaVersion`** 便于后续升级。只要组件通过任意 `builder.Add<T>` 挂载到物品上，框架就会自动识别以下三个接口。

## 三类状态组件接口

| 接口 | 适用场景 | 额外成员 |
| :--- | :--- | :--- |
| `IItemStateComponent` | 常规标量或结构化字段存档 | `StateKey`、`SchemaVersion`、`SaveData()`、`ReadData(data, schemaVersion)` |
| `IOptionalItemStateComponent` | 仅在触发后才产生状态的数据 | `HasStoredState`（为 `false` 时跳过写入）、`ResetState()`（快照缺失该键时清回默认状态） |
| `IItemDocumentStateComponent` | 内部持有子 `IGameItem` 的容器或卡槽 | `SaveData(IItemFactory)`、`ReadData(data, schemaVersion, IItemFactory)` |

## 保存与恢复基础字段

```csharp
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;

public sealed class ChargeState : ItemComponent, IItemStateComponent
{
    public int Charge { get; private set; } = 10;

    public string StateKey => "mymod::component/charge_state";
    public int SchemaVersion => 1;

    public void UseOne()
    {
        Charge--;
        MarkDataChanged();
    }

    public JObject SaveData() => new() { ["charge"] = Charge };

    public void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion == 1 && data != null)
            Charge = data.Value<int?>("charge") ?? 0;
    }
}
```

## 子物品与宿主持久化

- **子物品引用**：实现 `IItemDocumentStateComponent`，通过传入的 `operationFactory.WriteReference` / `ReadReference`（或 `Save` / `Restore`）序列化子 `IGameItem`，让整棵物品树由同一工厂恢复。
- **宿主组件存档**：挂载在 `GameRun`、`Player`、`ShopSession` 或 `ShopVisit` 上的组件实现 `IHostStateComponent`，以规范 `ResourceId` 标识状态段。对 `ShopVisit` 的可选状态组件，在顾客流通过 `RegisterVisitState` 登记工厂，读档时仅在快照包含该键时实例化。
- **纯数据约束**：`ReadData` 可能早于 `OnCreated()` 且在后台线程执行，方法内只解析 `JObject` 并写入自身字段。

## 相关页面

- [变化通知](/guide/foundation/notifications)
- [4. 编写物品组件与存档状态](/guide/getting-started/components-and-state)
- [查看 IItemStateComponent 定义](/reference/api/probablyoverhaul-items#iitemstatecomponent)
