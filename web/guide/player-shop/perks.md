# 特性

特性（`PerkDefinition`，位于 `ProbablyOverhaul.Perks`）是绑定在单个 `Player` 实例上的长期能力或限制，在 `BuiltInFlows.Perks` 阶段注册。

## 持续修正与开局一次性奖励

- **持续修正（`bindEffects`、`OnAttach` / `OnDetach`）**：在开局、读档及中途获得特性时自动挂载，失去特性时按来源自动撤回（通过 `PerkBinding.Modify(key, value)` 与 `PerkBinding.Own(IDisposable)`）。
- **一次性初始化（`initializeNew`、`beforeStartingItems`、`afterStartingItems`）**：只在创建新存档时执行一次，读档不会重复触发。

## 注册一个可选开局特性

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

public sealed class FairBrokerPerk : PerkDefinition
{
    public FairBrokerPerk(ResourceId id, TextRef title, TextRef desc)
        : base(
            id,
            bindEffects: b => b.Modify(WorkshopProperties.BonusSaleMultiplier, 1.15m),
            initializeNew: player => player.AddCredits(100),
            starting: new StartingPerkOption(cost: 2, title: title, description: desc)
            {
                Disposition = PerkDisposition.Positive
            })
    { }
}

plan.OnRegister(BuiltInFlows.Perks, perks =>
{
    var id = new ResourceId("mymod", "perk", "fair_broker");
    var texts = perks.Texts.ForSource(Source);
    perks.Register(new FairBrokerPerk(
        id,
        texts.Bind(id, "title", "Fair Broker"),
        texts.Bind(id, "desc", "Sell prices increased by 15%.")));
});
```

## 可配置项与扩展槽位

### `PerkDefinition`

| 成员 | 类型 | 说明 |
| :--- | :--- | :--- |
| `Id` | `ResourceId` | 特性标识，`Kind` 为 `"perk"` |
| `Starting` | `StartingPerkOption` | 为 `null` 时作为隐藏或局内授予特性，不在开局面板列出 |
| `Attach` / `Detach` | `HandlerSlot<Action<Player>>` | 挂载与卸下特性时执行的槽位 |
| `BindEffects` | `HandlerSlot<Action<PerkBinding>>` | 声明托管修饰器与 `IDisposable` 订阅 |
| `InitializeNew` | `HandlerSlot<Action<Player>>` | 新局初始化回调 |
| `BeforeStartingItems` / `AfterStartingItems` | `HandlerSlot<Action<GameRun>>` | 发放开局物资前后的回调 |

### `StartingPerkOption`

| 属性 / 参数 | 类型 | 说明 |
| :--- | :--- | :--- |
| `Cost` | `int` | 开局点数消耗（正数扣点，负数返点） |
| `ExtraSlots` | `int` | 额外提供的特性栏位 |
| `Disposition` | `PerkDisposition` | `Positive`、`Negative` 或 `Neutral` |
| `Icon` | `ResourceId?` | 面板图标精灵 ID |
| `MindEditable` | `bool` | 是否允许局内洗点编辑 |
| `incompatible` | `params ResourceId[]` | 互斥特性 ID 列表 |
| `WithDescriptionArguments(...)` | 方法 | 为本地化描述模板填充动态参数 |

## 相关页面

- [玩家属性](/guide/player-shop/player-properties)
- [开局剧本](/guide/player-shop/scenarios)
- [查看特性注册流](/reference/flows/run/perks)
- [查看 PerkDefinition 定义](/reference/api/probablyoverhaul-perks#perkdefinition)
