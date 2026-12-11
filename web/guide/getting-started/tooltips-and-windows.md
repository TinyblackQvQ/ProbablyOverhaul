# 5. 悬浮提示与交互窗口

模组最常见的两类界面都使用框架的声明式 C# API 描述，由运行时自动排版：

- **悬浮提示**：鼠标停在物品上时展示状态行或进度条。
- **交互窗口**：双击物品后弹出的可拖拽小面板，可放入标题、实时文本与按钮。

## 第一步：输出悬浮提示（`IItemInfoProvider`）

因为 `FieldRationCharge` 实现了 `IItemInfoProvider`，框架会在渲染物品提示时自动调用 `WriteInfo`：

<<< @/../examples/SupplyPack/FieldRationCharge.cs#info-provider

- `UI.Column(...)` 按从上到下的顺序排布节点，`UI.Row(...)` 按从左到右排布。
- `UI.ProgressBar(value, maximum)` 直接绘制比例进度条。
- `.OnlyIn(ItemInfoView.Details)` 让这条进度条出现在详细提示栏里；如果需要同时显示在简略悬浮摘要中，省略该过滤即可。
- 上一章 `TryConsume()` 结尾调用的 `MarkDataChanged()` 会自动驱动悬停提示更新。

::: tip 只想改别人组件的提示样式？
在 `BuiltInFlows.Items` 的 `OnPostRegister` 阶段调用 `writer.ReplaceInfoBuilder<TComponent>(comp => ...)`，可以统一替换某个契约的默认提示外观，无需替换组件本身。
:::

## 第二步：构建双击交互窗口

使用 `WindowUI` 描述窗口内部控件，用 `WindowValue<T>` 把控件与组件状态绑定在一起：

<<< @/../examples/SupplyPack/FieldRationCharge.cs#item-window

理解这里的响应式更新链路只需要三步：

1. **`WindowChanges` 订阅变化**：把 `invalidate` 挂到 `item.Components.InformationChanged`，并在 `mount.OnClose(...)` 中注销，窗口关闭后不会残留监听。
2. **`WindowValue<T>` 包装派生状态**：每次 `invalidate` 触发时，框架重新求值 `status`（剩余份数文本）和 `canConsume`（按钮是否可点）。
3. **返回 `ItemPanelWindow`**：外框、拖拽标题栏与关闭按钮都由店铺场景统一管理；若窗口内容在只读场景下展示（例如放大镜检查顾客物品），`ItemWindowContent.ReadOnly` 属性会标明当前的只读状态，自定义只读视图也可以在构建时直接把 `ReadOnly` 设为 `true`。

## 第三步：把窗口工厂绑定到物品

在 `BuiltInFlows.Items` 注册回调里，调用 `ItemWriter` 的扩展方法 `SetWindowBuilder` 即可：

<<< @/../examples/SupplyPack/SupplyPackContent.cs#register-window

因为窗口构建器不持有单个物品的可变状态，框架底层会把它作为共享组件挂在物品定义上，双击任意一个 `supplypack::item/field_ration` 都会按需调用工厂方法创建面板。

## 下一章

到这里，一件完整的物品（贴图、音效、多语言、状态存档、数值上限修正、悬停提示与交互窗口）已经成型。最后一章 [6. 宿主服务与事件协作](/guide/getting-started/events-and-hosts) 带你跳出单个物品，把逻辑挂到店铺、玩家与整局存档作用域上。
