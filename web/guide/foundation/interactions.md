# 工具交互与右键菜单

除双击开窗外，物品还提供三条独立交互通道：可装备点选工具（`IEquippable`）、原始与语义输入监听（`IItemInputListener` / `IItemInteractionListener`）以及右键上下文菜单（`ItemContextActions`）。

## 可装备点选工具

继承 `EquippableComponent`（实现 `IEquippable`）即可统一响应物品、空白区域与场景控件三类 `ToolTarget`。`PreviewTarget` 在悬停与拖拽预览阶段调用，保持无副作用并返回提示内容：

```csharp
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

public sealed class MagnifierLens : EquippableComponent
{
    public override EquippablePreview PreviewTarget(ToolTarget target) => target.Kind switch
    {
        ToolTargetKind.Empty => EquippablePreview.Allow(UI.Text("点击空白处扫描当前环境"), opensWindow: true),
        ToolTargetKind.Control when target.ControlKey == "shop::area/Counter" =>
            EquippablePreview.Allow(UI.Text("检查柜台台面")),
        ToolTargetKind.Item when target.IsReadOnly =>
            EquippablePreview.Deny(UI.Text("仅可只读查看顾客物品")),
        ToolTargetKind.Item =>
            EquippablePreview.Allow(UI.Row(UI.Text("可检测"), UI.Text(target.Item.DisplayName))),
        _ => EquippablePreview.Deny()
    };

    public override bool TryUseOnTarget(ToolTarget target) => PreviewTarget(target).Allowed;
}
```

## 输入与语义交互监听

框架先派发物品上挂载的监听链，返回 `Pass` 时继续默认流程；返回 `Block` 或 `Handled` 即终止后续传播：

```csharp
// 原始按键、指针与滚轮输入
ItemInputListener.For(builder).OnInput.Subscribe(input =>
    input.Kind == ItemInputKind.KeyDown && input.KeyName == "Alpha1"
        ? ItemInputResult.Block
        : ItemInputResult.Pass);

// 语义事件：Hover / Click / RightClick / DoubleClick / LongPress / DragBegin / DragEnd / EquipUse
ItemInteractionListener.For(builder).OnInteraction.Subscribe(e =>
    e.Kind == ItemInteractionKind.DoubleClick
        ? ItemInteractionResult.Handled
        : ItemInteractionResult.Pass);
```

## 右键上下文菜单

### 1. 通过辅助构建器追加单件菜单项

在 `ItemDefinition` 装配回调中使用 `ItemContextActions.For(builder)` 添加模式切换或一次性动作：

```csharp
ItemContextActions.For(builder).Add(
    (_, _) => "切换模式",
    (item, player) => { /* 更新组件状态 */ },
    (item, player) => player.HeldItems.Contains(item));
```

### 2. 在组件上实现 `IItemContextActions`

当菜单项直接依赖组件自身状态时，实现 `IItemContextActions.GetActions(item, player, actions)` 并向集合追加 `new ItemContextAction(title, execute, available)`。

### 3. 扩展店铺多选右键菜单与容器工具栏

在 `BuiltInFlows.Scenes` 中扩展 `ps::scene/store` 时，可通过 `UnityShopScene` 订阅多选菜单与窗口工具栏：

```csharp
if (scene is UnityShopScene shopScene)
{
    shopScene.SelectionMenu += (selected, actions) =>
    {
        if (selected.Count > 1)
            actions.Add(new ItemContextAction("统计数量", () => { /* ... */ }));
    };

    shopScene.InventoryWindowToolbar += (item, mount) =>
    {
        // 使用 WindowUI 向容器窗口右上角挂载按钮
    };
}
```

## 相关页面

- [悬浮提示](/guide/foundation/tooltips)
- [交互窗口](/guide/foundation/windows)
- [店铺会话与区域](/guide/player-shop/shop-session)
