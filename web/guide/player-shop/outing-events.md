# 外出事件与拾荒

外出地点事件（`OutingEventDefinition`）在世界日历上排期，按各店铺条件生效并输出数值修正；垃圾场拾荒则围绕 `ScavengingDestination`、`ScavengingRisk` 与 `IScavengingToolDrops` 计算可搜索次数、受伤概率与随身工具额外掉落。

## 注册外出地点事件

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

plan.OnRegister(BuiltInFlows.OutingEvents, events =>
{
    var destId = new ResourceId("mymod", "outside_destination", "scrap_yard");
    var eventId = new ResourceId("mymod", "outing_event", "rainstorm");

    events.Register(new OutingEventDefinition(
        id: eventId,
        destination: destId,
        title: "Heavy Rain",
        duration: 2,
        dailyChance: 0.25)
    {
        Description = "Muddy ground makes scavenging harder.",
        Tone = -1
    });
});
```

| 成员 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `Destination` | `ResourceId` | 必填 | 作用的目标外出地点 |
| `Duration` / `Weekday` / `DailyChance` | `int` / `DayOfWeek?` / `double` | `1` / `null` / `0` | 持续天数、指定星期与每日随机触发概率 |
| `Tone` | `int` | `0` | 正负倾向标识（界面配色与排序依据） |
| `Details` | `IReadOnlyList<(DialogueText Text, int Polarity)>` | `null` | 逐条效果摘要 |
| `ClosesDestination` | `bool` | `false` | 事件期间关闭该目的地 |
| `Applies` | `HandlerSlot<Func<ShopSession, bool>>` | — | 按店铺判断事件是否适用 |
| `Effects` / `SetEffects(writer, values)` | `IReadOnlyDictionary<ResourceId, double>` | — | 绑定到事件键的数值修正表 |

世界日历提供 `StartOutingEvent`、`RemainingOutingDays`、`ActiveOutings`、`OutingModifier`；外部条件改变后调用 `NotifyOutingConditionsChanged()` 刷新各店拾荒修正。

## 拾荒次数与受伤风险

- `ScavengingDestination.Preview` 同时供界面预览与实际搜索调用，保证显示数值与结算一致。
- 特性通过玩家上的 `ScavengingRisk.AdjustLimit` 与 `CanSearch` 挂载规则（移除时按来源撤销）；额外次数加入 `ScavengingConditions.ExtraAttempts`。
- 随身防护工具挂载 `OutingTool(kind)`（`Kind` 为 `"outing_tool"`），并在玩家上调用 `BindRiskTool(kind, multiplier)` 登记风险倍率（释放返回句柄即可撤销）。同类工具只要有任意一件位于随身槽、外出地面或其中未锁定容器内即生效。
- 伤势状态保存在 `player.Properties.GetOrDefault(ScavengingInjuries.Condition)`。

## 工具额外掉落（`ToolDrops`）

- 在目的地注册阶段可编辑 `ScavengingDestination.ToolDrops`；该槽位仅在本次搜索成功产出物品后触发。
- 回调参数 `SearchFind` 提供 `Shop`、`Random`、`DropItem` 与 `RollItem`，应复用其中的随机源。
- 内置工具按 **螺丝刀 → 剪线钳 → 焊机 → 扫描仪** 顺序结算，同类工具每次搜索只触发一次额外掉落判定。
- 替换原版垃圾场目的地时，让新定义实现 `IScavengingToolDrops` 并在搜索成功后调用 `ToolDrops.Value(...)`，即可继承原版随身工具与金属扫描仪规则。

## 相关页面

- [外出地点](/guide/player-shop/destinations)
- [掉落表与货箱](/guide/player-shop/loot-tables)
- [查看外出与拾荒注册流](/reference/flows/world/scavenging)
