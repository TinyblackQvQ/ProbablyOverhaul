# 4. 编写物品组件与存档状态

在传统面向对象做法里，新增一种“可分次消耗的口粮”往往要继承一个庞大的 `BaseItem` 基类。ProbablyOverhaul 改用**组合式组件**：物品本身只是一个容器（`IGameItem`），它的每项能力都由挂在上面的独立组件提供。

## 显式能力契约 vs 被动钩子接口

写组件前，先记住这一条核心区分：

1. **显式能力契约**：别人要通过 `item.Get<T>()` 或 `item.TryGet<T>()` 查到的接口。框架采用**精确契约匹配**——注册时写了 `builder.Add<IRationCharge>(comp)`，查询时就必须写 `item.Get<IRationCharge>()`，写具体类 `item.Get<FieldRationCharge>()` 会查不到。
2. **被动钩子接口**：实现后只要组件实例通过**任意**一条 `Add<T>` 进入物品，框架就会自动识别并接入对应管线，无需重复调用 `Add`。常见的包括：
   - `IItemStateComponent`：存档读写
   - `IItemInfoProvider`：悬停提示渲染
   - `IItemComponentLifecycle` / `IItemRuntimeLifecycle`：创建、销毁与挂载回调（继承 `ItemComponent` 已内置前者与 `Owner` 属性）
   - `IUpdatable` / `IFixedUpdatable` / `ILateUpdatable`：帧更新

完整清单见 [IGameItem 物品组件能力](/reference/hosts/game-item)。

## 第一步：定义公开能力接口

把对外暴露的操作抽成独立接口，同时用 `IModifiableProperty<int, int>` 开放上限，让其他模组（例如“扩容背包”特性）可以安全地叠加加成而不会互相覆盖：

<<< @/../examples/SupplyPack/FieldRationCharge.cs#capability-contract

## 第二步：实现组件与持久化

继承 `ItemComponent` 并实现 `IRationCharge`、`IItemStateComponent`（以及下一章会讲的 `IItemInfoProvider`）：

<<< @/../examples/SupplyPack/FieldRationCharge.cs#component-and-state

几个值得留意的细节：

- **`StateKey` 带来源前缀**：写成 `"supplypack:ration_charge"`，确保即使多个模组同时扩展同一件原版物品，各自的存档块也互不冲突。
- **`SchemaVersion` 用于后续升级**：日后往 `SaveData()` 加字段或改结构时把版本号递增为 `2`，在 `ReadData(data, schemaVersion)` 中按旧版本号兼容读取即可。
- **`ReadData` 保持纯数据逻辑**：读档还原可能在后台线程中执行，且早于 `OnCreated()`，方法体里只解析 `JObject` 并写入自身私有字段。
- **`MarkDataChanged()`**：状态变更提交后调一次，通知悬停提示、交互窗口等订阅方刷新画面。
- **`ModifiableProperty<int, int>`**：构造函数接收基础值、归约函数 `(baseValue, current, modifier) => ...` 和校验回调；其他模组调用 `MaxCharges.SetModifier("othermod:perk", 2)` 与 `RemoveModifier("othermod:perk")` 即可无冲突地增减上限。

## 常见误区：用具体类 `TryGet<T>()`

```csharp
// 登记时：
builder.Add<IRationCharge>(new FieldRationCharge(4, remainingText));

// 正确：按登记时的接口类型查询
if (item.TryGet<IRationCharge>(out var charge))
    charge.TryConsume();

// 错误：FieldRationCharge 未作为独立契约键登记，会返回 false
if (item.TryGet<FieldRationCharge>(out var concrete)) { ... }
```

如果同一个组件实例确实要对外提供两个接口（例如 `IRationCharge` 和另一个业务接口），把同一个局部变量分别 `builder.Add<InterfaceA>(comp)` 与 `builder.Add<InterfaceB>(comp)` 即可。

## 下一章

组件已经能可靠扣减份数并随存档保存，接下来到 [5. 悬浮提示与交互窗口](/guide/getting-started/tooltips-and-windows) 把剩余份数画到玩家眼前，并加上可点击的“取用一份”面板。
