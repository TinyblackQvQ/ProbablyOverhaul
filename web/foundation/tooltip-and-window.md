# 悬浮提示与打开窗口

这一节覆盖物品的**信息提示（`IItemInfoProvider` / `ItemInformation`）**和**双击开窗（`IItemWindow` / `ItemWindows` / `MachineSection`）**完整接口。

---

## 一、基本用法

### 1. 实现或替换组件悬浮提示

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

// 方式 A：在组件内部实现 IItemInfoProvider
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

// 方式 B：注册阶段统一替换某类组件的提示模板
plan.OnPostRegister(BuiltInFlows.Items, writer =>
{
    writer.ReplaceInfoBuilder<HeaterWear>(w => UI.Text($"状态：{w.Durability}%"));
});

// 方式 C：运行时仅替换单件物品实例上的某个组件提示
item.SetInfoBuilder(component, (_, c) => UI.Text($"仅此件显示：{c.Durability}"));
```

### 2. 配置物品开窗与机器面板分区

```csharp
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

// 为容器/机器自定义槽位与按钮排布：
ItemWindows.SetWindowBuilder(itemDef, item =>
{
    var layout = item.Get<IItemInventoryPanel>();
    var commands = item.TryGet<Gameplay.IItemCommands>(out var cmd) ? cmd : null;

    return new ItemInventoryWindow(layout, commands, localize: k => k, body: controls =>
        WindowUI.Column(gap: 4,
            controls.SectionRow(
                MachineSection.Inventory(layout, section: 0),
                commands != null ? MachineSection.Actions(commands) : null
            ),
            new MachineSection(c => WindowUI.Row(gap: 4,
                c.ItemButton(iconSprite, "激活", () => { /* ... */ }),
                WindowUI.Text("附加控制区")
            ), titleKey: "扩展控制")
        )
    );
});
```

---

## 二、信息提示 API 参考（`ProbablyOverhaul.Items`，`ItemInformation.cs`）

```csharp
public enum ItemInfoView { Summary, Details }

[Flags]
public enum ItemInfoModifiers { None = 0, Expand = 1 << 0, Control = 1 << 1, Alt = 1 << 2, Dragging = 1 << 3 }

public readonly struct ItemInfoContext
{
    public IGameItem Item { get; }
    public ItemInfoView View { get; }
    public ItemPossession Viewer { get; }
    public bool IsUnpaid { get; }
    public IComponentHost Host { get; }
    public ItemInfoModifiers Modifiers { get; }
    public ItemPossession ItemPossession { get; }
    public IComponentHost ItemOwner { get; }
    public IComponentHost ViewerOwner { get; }
    public bool IsOwnedByViewer { get; }
    public bool IsExpanded { get; }
}

public interface IItemInfoProvider : IItemComponent
{
    void WriteInfo(in ItemInfoContext context, IItemInfoWriter output);
}

public interface IItemInfoWriter
{
    void Add(ItemInfoEntry entry);
}

public delegate ItemInfo ComponentInfoBuilder<in T>(T component) where T : class, IItemComponent;
public delegate ItemInfo ItemInfoBuilder<in T>(ItemInfoContext context, T component) where T : class, IItemComponent;

public interface IItemInfoPresentation { }

public readonly struct ItemInfoEntry
{
    public IItemInfoPresentation Presentation { get; }
    public object Content { get; }
    public ItemInfoView? VisibleIn { get; }
    public string Title { get; }
    public string Text { get; }
    public (double Value, double Maximum)? Gauge { get; }

    public ItemInfoEntry(string text, string title = null);
    public ItemInfoEntry(string text, string title, IItemInfoPresentation presentation);
    public ItemInfoEntry(string text, double value, double maximum, string title = null);
    public ItemInfoEntry(string text, double value, double maximum, string title, IItemInfoPresentation presentation);

    public ItemInfoEntry WithTitle(string title);
    public ItemInfoEntry WithPresentation(IItemInfoPresentation presentation);
    public ItemInfoEntry OnlyIn(ItemInfoView view);
    public ItemInfoEntry WithContent<T>(T content) where T : class;
}

public readonly struct ItemInfo
{
    public ItemInfo(ItemInfoEntry first);
    public ItemInfo(ItemInfoEntry first, ItemInfoEntry second);
    public ItemInfo(ReadOnlyMemory<ItemInfoEntry> rows);
    public void Write(ItemInfoView view, IItemInfoWriter output);
}

public static class ItemInformation
{
    public static void Write(IGameItem item, ItemInfoView view, IItemInfoWriter output);
    public static void Write(in ItemInfoContext context, IItemInfoWriter output);
    public static void SetInfoBuilder<T>(this IGameItem item, T component, ItemInfoBuilder<T> build)
        where T : class, IItemComponent;
}
```

---

## 三、开窗与面板分区 API 参考（`ProbablyOverhaul.Shop`）

### 1. `ItemWindow.cs`

```csharp
public delegate ItemWindowContent ItemWindowBuilder(IGameItem item);

public interface IItemWindow : IItemComponent
{
    ItemWindowContent Build(IGameItem item);
}

// 目标点选类工具（如扫描仪、放大镜）：双次点击装备工具而非打开旧弹窗
public interface ITargetToolWindow : IItemWindow
{
    bool HasResult(IGameItem tool);
}

public abstract class ItemWindowContent
{
    public bool OpenBesideItem { get; set; } = true;
}

public sealed class ItemPanelWindow : ItemWindowContent
{
    public WindowElement Content { get; }
    public int Width { get; }
    public int Height { get; }
    public Action<RectTransform> Mount { get; }
    public ItemPanelWindow(WindowElement content);
    public ItemPanelWindow(int width, int height, Action<RectTransform> mount);
}

public sealed class ItemInventoryWindow : ItemWindowContent
{
    public Func<bool> KeepOpen { get; set; }
    public IItemInventoryPanel Layout { get; }
    public IItemCommands Commands { get; }
    public Func<string, string> Localize { get; }
    public MachineSectionBuilder Body { get; }
    public bool SectionFrames { get; }

    public ItemInventoryWindow(IItemInventoryPanel layout, IItemCommands commands = null, Func<string, string> localize = null);
    public ItemInventoryWindow(IItemInventoryPanel layout, IItemCommands commands, Func<string, string> localize,
        MachineSectionBuilder body, bool? sectionFrames = null);
    public static ItemWindowContent FromItem(IGameItem item);
}

public sealed class ItemDocumentWindow : ItemWindowContent
{
    public ResourceId PageSet { get; }
    public Func<IGameItem, (string Body, string Signature)> ReadText { get; }
    public Func<IGameItem, string> ReadTitle { get; }
    public ItemDocumentWindow(ResourceId pageSet, Func<IGameItem, (string Body, string Signature)> readText = null,
        Func<IGameItem, string> readTitle = null);
    public static ItemWindowContent FromItem(IGameItem item);
}

public sealed class ItemPageWindow : ItemWindowContent
{
    public int PageCount { get; }
    public Action<RectTransform, int> Draw { get; }
    public ItemPageWindow(int pageCount, Action<RectTransform, int> draw);
}

public static class ItemWindows
{
    public static void SetTargetWindowBuilder(this ItemWriter writer, ResourceId target, Func<IGameItem, bool> hasResult, ItemWindowBuilder build);
    public static void SetWindowBuilder(this ItemWriter writer, ResourceId target, ItemWindowBuilder build);
    public static void SetWindowBuilder<T>(this ItemWriter writer, ResourceId target, T template) where T : class, IItemWindow, ISharableComponent;
    public static bool CanOpen(IGameItem item);
    public static ItemWindowContent Build(IGameItem item);
}
```

### 2. 槽位布局与分区构建（`ItemInventoryPanel.cs`、`MachineSection.cs`）

```csharp
public interface IItemInventoryPanel : IItemComponent
{
    int SectionCount { get; }
    SlotGrid Region(int section);
    int VisibleWidth(int section);
    string SectionTitleKey(int section);
    bool TryGetPlacement(IGameItem item, out SlotPlacement placement);
    int Revision { get; }
}

public interface ISocketInventoryPanel : IItemInventoryPanel
{
    ShopSpriteReference SocketBackdrop(int section);
}

public interface IMachineInventoryPanel : ISocketInventoryPanel
{
    ShopSpriteReference HeaderIcon(int section);
}

public interface IInventoryWindowControls
{
    IGameItem Item { get; }
    WindowElement Slots(int storageSection);
    WindowElement CommandButtons();
    WindowElement SectionRow(params MachineSection[] sections);
    WindowElement ItemIcon(WindowValue<ShopSpriteReference> sprite, int width, int height);
    WindowElement ItemButton(ShopSpriteReference sprite, WindowCaption tooltip, Action onClick,
        WindowValue<bool> selected = null, WindowValue<bool> highlighted = null,
        WindowValue<bool> enabled = null, int size = 22);
}

public delegate WindowElement MachineSectionBuilder(IInventoryWindowControls controls);

public sealed class MachineSection
{
    public string TitleKey { get; }
    public ShopSpriteReference Icon { get; }
    public bool Inset { get; }
    public bool FillHeight { get; }
    public MachineSectionBuilder Content { get; }

    public MachineSection(MachineSectionBuilder content, string titleKey = null,
        ShopSpriteReference icon = null, bool inset = true, bool fillHeight = false);
    public static MachineSection Inventory(IItemInventoryPanel layout, int section, MachineSectionBuilder content = null);
    public static MachineSection Actions(IItemCommands commands);
}
```

---

## 三、交互通道、可装备工具与可扩展右键菜单

### 1. 可装备工具（`IEquippable` / `ToolTarget` / `EquippablePreview`，`ItemInteraction.cs`）

工具不再只依赖框架固定文案，可通过 `IEquippable`（或继承 `EquippableComponent`）统一响应物品、空白区域与场景控件（`ToolTarget`），并在悬停与拖拽预览阶段返回无副作用的 `ItemInfo` / `UI.*` 提示：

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

### 2. 原始输入与语义交互流（`IItemInputListener` / `IItemInteractionListener`）

框架先派发物品挂载的监听链，返回 `Pass` 时才继续执行默认行为；任意监听器返回 `Block`（或 `Handled`）即可拦截并停止后续传递：

```csharp
// 原始按键 / 指针 / 滚轮流
ItemInputListener.For(builder).OnInput.Subscribe(input =>
    input.Kind == ItemInputKind.KeyDown && input.KeyName == "Alpha1"
        ? ItemInputResult.Block
        : ItemInputResult.Pass);

// 包装后的语义事件：Hover / Click / RightClick / DoubleClick / LongPress / DragBegin / DragEnd / EquipUse
ItemInteractionListener.For(builder).OnInteraction.Subscribe(e =>
    e.Kind == ItemInteractionKind.DoubleClick
        ? ItemInputResultHandled() // ItemInteractionResult.Handled
        : ItemInteractionResult.Pass);
```

### 3. 可扩展右键菜单项（`ItemContextActions`，`ItemContextActions.cs`）

通用切换、模式开关或一次性动作无需新增菜单接口或修改框架判断逻辑，直接挂载 `ItemContextActions.For(builder)` 即可：

```csharp
ItemContextActions.For(builder).Add(
    (_, _) => "切换模式",
    (item, player) => { /* 更新组件状态 */ },
    (item, player) => player.HeldItems.Contains(item));
```

---

## 四、Tooltip 有序块、查看者上下文与插槽式鉴定扩展

### 1. 有序 Tooltip 块与图文对齐（`BuiltInFlows.TooltipBlocks`、`UI.SplitRow`）

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

plan.OnPostRegister(BuiltInFlows.TooltipBlocks, writer =>
{
    var badge = new TooltipBlockDefinition(new ResourceId("mymod", "tooltip_block", "badge"), 999,
        static (ctx, output) => output.Add(new ItemInfoEntry("CUSTOM-HEADER")));
    badge.After.Add(TooltipBlocks.Name);
    badge.Before.Add(TooltipBlocks.Manufacturer);
    writer.Register(badge);

    // 名称 + 制造商按可用宽度合并成同一行，超宽时自动折回独立两行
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

### 2. 查看者与货权上下文（`IItemInfoProvider`、`ItemInfoContext`）

`IItemInfoProvider.WriteInfo(in ItemInfoContext context, IItemInfoWriter output)` 与两参 `ReplaceInfoBuilder<T>` 默认接收完整 `ItemInfoContext`——可直接读取查看者所持探测工具（如 `GeneScanner.Readout`）、货权归属（`IsUnpaid` / `IsOwnedByViewer`）、宿主（`Host as ShopSession`）或按键展开态（`Modifiers` / `IsExpanded`）：

```csharp
writer.ReplaceInfoBuilder<MyComponent>((ctx, comp) =>
    UI.Text(ctx.IsUnpaid ? "未付款商品" : ctx.IsExpanded ? "完整细节" : "简要提示"));
```

### 3. 插槽式鉴定选项、只读报价预览与资源别名

- **鉴定插槽与 Option 自持数据**（`BuiltInFlows.AppraisalProfiles`、`ItemAppraisalOption`、`ConfigurableItemAppraisal`）：每个 `ItemAppraisalOption` 持有自己的 `Label`、`Artwork` / `ComposeLayers`、`CheckProblem` 与 `ReadEvidence`，可通过 `BuiltInFlows.AppraisalProfiles` 扩展或替换现有物品选项，或直接为新物品装配 `ConfigurableItemAppraisal`。
- **只读报价与估价预测**：公开 `TradeValue.Estimate` / `TradeValue.ExplainIntrinsic`、`ShopSession.TryExplainCounterPrice` 与 `ShopAppraisal.TryPreviewEstimate`。
- **资源别名与背景 RID**：在 `BuiltInFlows.Assets` 中通过 `writer.RegisterAlias(aliasId, targetId)` 复用同一已发布资源并可用 `TryGetSource` 查询现有绑定；通缉令纸张（`ShopArtwork.WantedBulletinPaper`）、文档页/多语手册页（`ShopArtwork.DocumentPage`）、目的地预览/布景（`OutsideDestinationDefinition.PreviewSprite` / `StageBackdropSprite`）与固定治安官立绘（`ShopArtwork.SecurityLeadPortrait` / `SecurityPartnerPortrait`）均走统一 `AssetCatalog` 解析。

