# 扩展与修改原版物品

很多模组并不只想新增物品，还希望调整原版物品的价格、分类，或者给一类既有物品追加组件能力。正确做法是在 `BuiltInFlows.Items` 的 **`OnPostRegister`** 阶段修改已注册的 `ItemDefinition`，避免覆写整份定义而破坏其他模组的改动。

## 修改既有物品定义

下面的示例在 `OnPostRegister` 中取出原版红啤 `ps::item/red_beer`，追加自定义分类、上调基础价值，并通过 `Extend` 挂入实例装配步骤：

<<< @/../examples/SupplyPack/SupplyPackContent.cs#patch-vanilla

- **`TryGet` 防御缺失**：原版版本调整或其他模组移除目标物品时，平滑跳过而不会在启动时抛异常。
- **`Extend(builder => ...)`**：追加一段装配回调，所有后续创建的该物品实例（包含读档还原）都会按顺序执行它。
- **`InitializeNew(item => ...)`**：如果你只想给**全新生成**的物品赋随机初始值（读档时跳过、保留存档数据），改用 `definition.InitializeNew(...)`。

## 挂入无状态共享标记

想给一批物品打上轻量的只读元数据或标记（跨实例复用同一对象），实现 `ISharableComponent` 后调用 `items.SetSharedComponent<TContract>(itemId, instance)`：

<<< @/../examples/SupplyPack/ShopSupplyLedger.cs#shared-marker

之后既可以在运行期用 `item.TryGet<IShiftSupplyTag>(out var tag)` 查询，也可以在注册期用 `items.ForShared<IShiftSupplyTag>(def => ...)` 批量遍历所有带该共享契约的物品定义。

## 替换既有贴图或复用别名

- **替换原版贴图**：在 `BuiltInFlows.Assets` 中使用相同的 `ResourceId` 再次调用 `assets.RegisterSprite(targetId, "assets/drawable/my_override.png")`，后注册的贴图会接管该 ID，相对路径依然以你的模组根目录为准。
- **多个 ID 复用同一张图**：调用 `assets.RegisterAlias(newId, existingId)` 共享已上传资源。

## 替换某个组件的悬停提示外观

只想调整已有组件在提示栏里的排版时，在 `BuiltInFlows.Items` 的 `OnPostRegister` 中调用 `ReplaceInfoBuilder`：

```csharp
plan.OnPostRegister(BuiltInFlows.Items, items =>
{
    items.ReplaceInfoBuilder<IRationCharge>(charge =>
        UI.Text($"补给余量：{charge.ChargesLeft} / {charge.MaxCharges.Value}"));
});
```

## 常用速查

- [内置物品目录](/reference/catalog/items) —— 查找原版物品简写 RID 与默认挂载的公开能力
- [物品分类目录](/reference/catalog/categories) —— 查找原版分类 ID
- [IGameItem 物品组件能力](/reference/hosts/game-item) —— 查看所有公开物品能力契约
