# 玩家属性

`Player` 宿主上的自定义数值、枚举与状态对象通过强类型键 **`PlayerPropertyKey<T>`** 声明，在 `BuiltInFlows.PlayerProperties` 阶段登记默认值、多源合并规则与可选存档编解码器。

## `Player` 宿主常用成员

| 成员 | 类型 | 说明 |
| :--- | :--- | :--- |
| `HeldItems` | `ItemPossession` | 当前玩家手头持有的物品集合 |
| `Inventory` | `ShopGrid` | 玩家关联的主库存网格 |
| `Carry` | `PlayerCarryInventory` | 随身背包与左右手槽位（见 [随身背包与手持槽](/guide/player-shop/inventory)） |
| `Credits` / `AddCredits(long)` | `long` / `void` | 资金余额与增减入口 |
| `Perks` / `TryAddPerk` / `TryRemovePerk` | 特性列表与操作 | 玩家当前持有的特性（见 [特性](/guide/player-shop/perks)） |
| `Properties` | `PlayerProperties` | 类型化属性存储与多来源修正表 |
| `Reputation` | `PlayerReputation` | 各派系声望记录 |
| `DayAdvanced` | `event Action<Player>` | 跨天结算完成通知 |

例如：拾荒系统登记 `ScavengingInjuries.Condition` 保存伤势，养殖系统登记 `HarvestLedger.Total` 与 `IAnimalHarvestLedger` 记录玩家收获计数。

## 注册与读取属性键

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

public static class WorkshopProperties
{
    public static readonly PlayerPropertyKey<decimal> BonusSaleMultiplier =
        new(new ResourceId("mymod", "player_property", "bonus_sale"));
}

plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
{
    writer.Define(
        key: WorkshopProperties.BonusSaleMultiplier,
        defaultValue: 1.0m,
        combine: (acc, next) => acc * next);

    writer.OnPlayerCreated(player =>
    {
        // 为新建玩家挂载独立宿主组件
    });
});

// 运行时读取合并后的最终值
decimal rate = player.Properties.GetOrDefault(WorkshopProperties.BonusSaleMultiplier);
```

## `PlayerProperties` 操作表

| 方法 | 说明 |
| :--- | :--- |
| `TryGet<T>(key, out value)` | 查询已定义或已赋值的属性 |
| `GetOrDefault<T>(key)` | 读取当前最终值，缺失时回退默认值 |
| `Get<T>(key)` | 读取当前最终值，未定义时抛出异常 |
| `Set<T>(key, baseValue)` | 写入基础值 |
| `SetModifier<T>(key, source, value)` | 按来源对象叠加修正项（`combine` 负责归约多个来源） |
| `RemoveModifier<T>(key, source)` | 移除指定来源挂载的修正项 |

## 相关页面

- [特性](/guide/player-shop/perks)
- [开局剧本](/guide/player-shop/scenarios)
- [难度系统](/guide/player-shop/difficulty)
- [查看玩家与派系注册流](/reference/flows/run/player)
- [查看 Player 宿主契约](/reference/hosts/player)
