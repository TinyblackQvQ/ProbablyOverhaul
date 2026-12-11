# 交互窗口

物品的双击弹出面板由 **`IItemWindow`** 与基类 **`ItemWindowContent`** 描述，通过 `ItemWindows.SetWindowBuilder` 绑定到 `ItemDefinition` 上。

## 内置窗口类型

| 类型 | 适用场景 | 关键属性 |
| :--- | :--- | :--- |
| `ItemPanelWindow` | 使用 `WindowUI` 构建的自由小面板（按钮、开关、实时读数） | `Content`、`Width`、`Height`、`Mount` |
| `ItemInventoryWindow` | 带槽位分区与机器命令按钮的容器/设备窗口 | `Layout`、`Commands`、`Localize`、`Body`、`SectionFrames`、`KeepOpen` |
| `ItemDocumentWindow` | 凭证、说明书、证书等纸质文书窗口 | `PageSet`、`ReadText`、`ReadTitle` |
| `ItemPageWindow` | 自定义分页绘制窗口 | `PageCount`、`Draw` |

所有子类继承 `ItemWindowContent`：

- `OpenBesideItem`（默认 `true`）：打开时停靠在目标物品旁边。
- `ReadOnly`：标明窗口是否处于只读查看状态（例如使用放大镜检查顾客物品时展示只读视图）。

目标点选类工具（如扫描仪、放大镜）可实现 **`ITargetToolWindow`**，或调用 `writer.SetTargetWindowBuilder(id, hasResult, build)`：有结果时打开结果窗，无结果时装备工具等待点选目标。

## 为容器与机器编排分区面板

结合 `IItemInventoryPanel` 与 `MachineSection` 可以把多个槽位区、命令按钮和自定义控件并排组合：

```csharp
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

plan.OnRegister(BuiltInFlows.Items, items =>
{
    items.SetWindowBuilder(itemId, item =>
    {
        var layout = item.Get<IItemInventoryPanel>();
        var commands = item.TryGet<IItemCommands>(out var cmd) ? cmd : null;

        return new ItemInventoryWindow(layout, commands, localize: k => k, body: controls =>
            WindowUI.Column(gap: 4,
                controls.SectionRow(
                    MachineSection.Inventory(layout, section: 0),
                    commands != null ? MachineSection.Actions(commands) : null),
                new MachineSection(
                    c => WindowUI.Row(gap: 4, WindowUI.Text("扩展控制区")),
                    titleKey: "扩展控制")));
    });
});
```

## 槽位布局与构建控件

| 接口 / 类型 | 主要职责 |
| :--- | :--- |
| `IItemInventoryPanel` | 暴露 `SectionCount`、`Region(section)`、`VisibleWidth(section)`、`SectionTitleKey(section)`、`TryGetPlacement` 与 `Revision` |
| `ISocketInventoryPanel` | 继承自 `IItemInventoryPanel`，补充单槽背景 `SocketBackdrop(section)` |
| `IMachineInventoryPanel` | 继承自 `ISocketInventoryPanel`，补充标题栏图标 `HeaderIcon(section)` |
| `IInventoryWindowControls` | 在 `MachineSectionBuilder` 中提供 `Slots(section)`、`CommandButtons()`、`SectionRow(...)`、`ItemIcon(...)` 与 `ItemButton(...)` |
| `MachineSection` | 封装单个带可选边框（`Inset`）与标题图标的面板区块；提供快捷工厂 `Inventory(...)` 与 `Actions(...)` |

## 常用绑定与查询方法

```csharp
writer.SetWindowBuilder(targetId, item => ...);
writer.SetWindowBuilder(targetId, sharedWindowTemplate); // 实现 IItemWindow 与 ISharableComponent
writer.SetTargetWindowBuilder(targetId, hasResult, item => ...);

bool canOpen = ItemWindows.CanOpen(item);
ItemWindowContent content = ItemWindows.Build(item);
```

需要响应状态更新的 `ItemPanelWindow` 完整示例见 [5. 悬浮提示与交互窗口](/guide/getting-started/tooltips-and-windows)。

## 相关页面

- [声明式 UI](/ui/declarative-ui)
- [悬浮提示](/guide/foundation/tooltips)
- [工具交互与右键菜单](/guide/foundation/interactions)
- [查看 ItemWindowContent 定义](/reference/api/probablyoverhaul-shop#itemwindowcontent)
