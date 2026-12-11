# 悬浮提示

物品的悬浮提示由两层机制共同生成：组件自身实现的 **`IItemInfoProvider`**（负责输出该组件的状态行或进度条），以及 **`BuiltInFlows.TooltipBlocks`**（控制名称、制造商、组件区块等顶层段落的排序与排版）。

## 视图模式与上下文

| 类型 | 常用成员 | 说明 |
| :--- | :--- | :--- |
| `ItemInfoView` | `Summary`、`Details` | 区分简略悬停摘要与展开后的详细提示栏 |
| `ItemInfoModifiers` | `None`、`Expand`、`Control`、`Alt`、`Dragging` | 当前按键与拖拽修饰标志 |
| `ItemInfoContext` | `Item`、`View`、`Viewer`、`IsUnpaid`、`Host`、`Modifiers`、`ItemPossession`、`ItemOwner`、`ViewerOwner`、`IsOwnedByViewer`、`IsExpanded` | 传入 `WriteInfo` 与双参 `ReplaceInfoBuilder<T>` 的完整查看上下文 |

## 三种提供与覆写方式

### 1. 在组件内部实现 `IItemInfoProvider`

组件实现 `IItemInfoProvider` 并通过任意 `builder.Add<T>` 挂到物品上后，框架会自动收集它：

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

public sealed class HeaterWear : ItemComponent, IItemInfoProvider
{
    public int Durability { get; private set; } = 80;

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        UI.Row(UI.ProgressBar(Durability, 100), UI.Text($"耐久 {Durability}%"))
            .OnlyIn(ItemInfoView.Details)
            .Write(context.View, output);
    }
}
```

### 2. 注册期替换某类组件的提示模板

在 `BuiltInFlows.Items` 的 `OnPostRegister` 中调用 `ReplaceInfoBuilder<T>`，可统一替换任意公开契约的提示样式；双参重载可读取查看者货权、展开键与宿主信息：

```csharp
plan.OnPostRegister(BuiltInFlows.Items, writer =>
{
    writer.ReplaceInfoBuilder<HeaterWear>((ctx, wear) =>
        UI.Text(ctx.IsUnpaid ? "未付款设备" : ctx.IsExpanded ? $"耐久 {wear.Durability}%" : "正常"));
});
```

### 3. 运行期替换单件实例的提示

```csharp
item.SetInfoBuilder(component, (_, wear) => UI.Text($"仅此件显示：{wear.Durability}%"));
```

## 扩展顶层有序区块

`BuiltInFlows.TooltipBlocks` 按显式 `After` / `Before` 约束排列整个悬浮框的段落。下面的示例在名称与制造商之间插入自定义标题行，并在宽度允许时将名称与制造商合并为同一行：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;

plan.OnPostRegister(BuiltInFlows.TooltipBlocks, writer =>
{
    var badge = new TooltipBlockDefinition(
        new ResourceId("mymod", "tooltip_block", "badge"),
        999,
        static (ctx, output) => output.Add(new ItemInfoEntry("CUSTOM-HEADER")));
    badge.After.Add(TooltipBlocks.Name);
    badge.Before.Add(TooltipBlocks.Manufacturer);
    writer.Register(badge);

    writer.Get(TooltipBlocks.Name).Write = static (ctx, output) =>
    {
        if (!ctx.IncludeItemText || ctx.Item == null) return;
        if (ctx.TryReadTitle(out var title) && ctx.TryReadManufacturer(out _, out _, out var maker))
            ctx.WriteInlineOrStacked(output, title, maker);
        else if (ctx.TryReadTitle(out var onlyTitle))
            output.Add(new ItemInfoEntry(onlyTitle));
    };
});
```

## 核心条目结构

| 成员 | 作用 |
| :--- | :--- |
| `new ItemInfoEntry(text, title = null)` | 创建文本条目 |
| `new ItemInfoEntry(text, value, maximum, title = null)` | 创建带数值进度条的条目 |
| `WithTitle(title)` / `WithPresentation(p)` | 补充标题或自定义外观描述 |
| `OnlyIn(ItemInfoView.Details)` | 限制条目仅在指定视图模式输出 |
| `WithContent<T>(content)` | 附带强类型结构化载荷供渲染器消费 |
| `ItemInformation.Write(in ctx, output)` | 按顺序汇总物品所有提示提供器 |

## 相关页面

- [声明式 UI](/ui/declarative-ui)
- [交互窗口](/guide/foundation/windows)
- [工具交互与右键菜单](/guide/foundation/interactions)
- [变化通知](/guide/foundation/notifications)
- [查看 IItemInfoProvider 定义](/reference/api/probablyoverhaul-items#iiteminfoprovider)
