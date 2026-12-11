# 掉落表与货箱

`ShopLoot.Tables` 在 `BuiltInFlows.Items` 之后、`BuiltInFlows.OutsideDestinations` 之前执行，公开原版的加权随机掉落池与货箱有序掉落表。发布完成后所有内置掉落表自动冻结，运行期修改会抛出 `InvalidOperationException`。

## 两种内置掉落表

| 类型 | 适用场景 | `OnPostRegister` 编辑方法 |
| :--- | :--- | :--- |
| `WeightedItemLootTable` | 垃圾场、废料分类等按权重随机抽取的物品池 | `Entries`、`TotalWeight`、`Add`、`AddRelative`、`Replace`、`SetWeight`、`RemoveAt` |
| `CrateLootTable` | 按锚点键定序抽取并保留幸运加成与开启重掷的货箱 | `Entries`、`InsertBefore`、`InsertAfter`、`Insert`、`Add`、`Replace`、`RemoveAt` |

对基础子池（如 `ShopLoot.Material`）的修改会自动反映到引用该子池的上级表（如 `ShopLoot.DumpingGround` 与 `ShopLoot.DumpingGroundNonJunk`）。

## 新增与扩展掉落表

```csharp
using ProbablyOverhaul.Shop;

// 注册自定义掉落表（实现 IItemLootTable、WeightedItemLootTable 或 CrateLootTable）
plan.OnRegister(ShopLoot.Tables, writer =>
{
    writer.Register(myCustomPool);
});

// 扩展既有加权池
plan.OnPostRegister(ShopLoot.Tables, writer =>
{
    writer.Edit<WeightedItemLootTable>(ShopLoot.Material, pool =>
    {
        pool.Add(myPartId, weight: 10);
    });

    // 在医疗箱指定锚点前插入条目
    writer.Edit<CrateLootTable>(ShopLoot.CrateMedical, crate =>
    {
        crate.InsertBefore(new ResourceId("ps", "item", "surgery_tool"), myMedEntry);
    });
});
```

## 相关页面

- [外出事件与拾荒](/guide/player-shop/outing-events)
- [废旧机器打捞](/guide/manufacturing/recycling/salvage)
- [查看公共底座注册流](/reference/flows/foundation/)
