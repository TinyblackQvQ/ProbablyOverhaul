# 回收机

> 本系统为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Recycling`）。

回收机（`ps::item/recycler`，`3×3`，基础价 `225`）在过夜结算时将废料、打印成品、空瓶或旧弹壳折算为原料进度点（`10,000` 点 = 产出 `1` 件原料或 `1` 份耗材使用次数），攒满后输出。

## 槽位布局（共 `107` 格）

| 区域 | 索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 电池槽 `BatterySlot` | `0` | 单槽 | `IItemPower` |
| 模块仓 `Modules` | `1..35` | `7×5` | `IMachineModule` |
| 投入仓 `Input` | `36..70` | `7×5` | 玩家拥有的可回收物品或 `IGridAccessory` |
| 输出仓 `Output` | `71..105` | `7×5` | 产出写入区 |
| 便签槽 `ManualSlot` | `106` | 单槽 | `ps::machine_manual/recycler` |

## 耗电、速率与进度公式

- **耗电**：`PowerDraw = Clamp(6 - 6 * stats.Efficiency / 100, 1, int.MaxValue)`（本晚处理首件物品/单位时扣除一次）。
- **每晚处理数**：`ItemsPerNight = max(1, Round_AwayFromZero(4 * (100.0 + stats.Performance) / 100.0))`。
- **回收率**：`YieldPercent = Clamp(100 + stats.Quality, 25, int.MaxValue)`；界面显示的 `DisplayedYieldPercent` 钳位到目录上限 `HighestUsefulYieldPercent`。
- **由打印程序自动推导的收益**（基础返还率 `60%`；多枚芯片指向同一产物时取原料交集与最小比率；`Parts` 按 `count >= 5` 计；复装芯片按最高 `IngotUnitsPercent` 计）：
  - `progress = max(1, amount * 60 / (count * 100))`
  - `maxProgress = max(progress, (amount + count - 1) / count - 1)`
- **单件推进点数（`PayoutThreshold = 10,000`）**：`gain = min(maxProgress * 100, max(1, progress * yieldPercent))`，再按 `Part / Whole`（如剩余次数比例）缩放。

### 配方匹配顺序

1. 显式注册在 `BuiltInFlows.RecycleRecipes`（按 `(Order, Id.FullId)` 排序）的 `RecycleRecipeDefinition`
2. 压缩材料包 `IMaterialUnitSource`
3. 裸旧弹壳 `IUsedCasing`（按 `AmmoPressDefinition.CleanYieldHandler` 满速倍率换算，回退 `1.5×`）
4. 由 `BuiltInFlows.PrintPrograms` 自动推导的打印成品
5. 由 `IReloadProjectile` 自动推导的弹药
6. 裸化学瓶（每格 `8 / 12` 塑料进度）与水瓶（按 `small_bottled_water` 比例缩放）

## 注册流与内置条目

- **`BuiltInFlows.RecycleRecipes`**（`ps::flow/recycle_recipes`）：内置 `glass_shard`（`order = 10` → `ps::item/glass_cullet` `10/15`）与 `junk`（`order = 20` → `scrap_metal` `26/78`、`printer_plastic` `18/54`、`glass_cullet` `8/24`）。
- **`BuiltInFlows.RecycleRecoveryRules`**（`ps::flow/recycle_recovery_rules`）：声明哪些打印原料参与推导及每单位进度；内置 `scrap_metal`、`printer_plastic`、`glass_cullet`、`common_electronic`（均为 `100`）与 `metal_ingot → scrap_metal`（`150`，`ReloadChipsOnly = true`）。

```csharp
// 101-rev4
plan.OnRegister(BuiltInFlows.RecycleRecipes, recipes =>
{
    recipes.Register(new RecycleRecipeDefinition(
        id: new ResourceId("mymod", "recycle_recipe", "broken_lens"),
        accepts: item => item.Definition.Id.Equals(brokenLensId),
        yields: new[] { new RecycleYieldSpec(new ResourceId("ps", "item", "glass_cullet"), progress: 25, maxProgress: 50) },
        order: 30));
});
```

## 持久化

`RecyclerMachine` 沿用 `probablystolen::component/workstation_slots`（版本 `1`），附加可选字段 `lastNightCount`、`progress`（`{ "<itemFullId>": 0..10_000_000 }`）与 `waiting`。

## 相关页面

- [自动拆解机](/guide/manufacturing/recycling/deconstructor)
- [材料压块工具](/guide/manufacturing/recycling/compactors)
- [废旧机器打捞](/guide/manufacturing/recycling/salvage)
- [查看注册流总览（`101-rev4` 含回收与压缩子板块）](/reference/flows/)
