# 4. 编写物品提示与窗口

Mod 常用界面分为两类：
1. 鼠标指到物品上时显示的**悬浮信息**（文字和进度条）；
2. 双击物品打开的**交互窗口**（按钮、文本、开关、滑条等）。

这两部分均通过框架提供的声明式界面构建器用 C# 代码生成，无需手动制作 Unity 预制体。

---

## 一、给组件加上悬浮提示（`IItemInfoProvider`）

假设我们有一个记录耐久度的组件 `ToolWear`，想在鼠标指到物品时把当前耐久显示在详情栏里：

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

namespace MyFirstMod;

public sealed class ToolWear : ItemComponent, IItemInfoProvider
{
    public int UsesLeft { get; private set; } = 5;

    public void ConsumeOne()
    {
        if (UsesLeft <= 0) return;
        UsesLeft--;
        // 告诉界面这件物品的数据变了，显示可以刷新
        MarkDataChanged();
    }

    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        // 只在详细信息里显示一条带进度条的行，也可以同时传进 Summary
        ItemInfo entry = UI.Column(
            UI.Text($"工具耐久：{UsesLeft} / 5"),
            UI.ProgressBar(UsesLeft, 5)
        ).OnlyIn(ItemInfoView.Details);

        entry.Write(view, output);
    }
}
```

如只需覆盖第三方已注册组件的悬停提示样式，无需修改原组件实现，在 `BuiltInFlows.Items` 的 `OnPostRegister` 阶段调用 `ReplaceInfoBuilder<T>` 即可：

```csharp
plan.OnPostRegister(BuiltInFlows.Items, writer =>
{
    writer.ReplaceInfoBuilder<ToolWear>(wear =>
        UI.Text($"剩余使用次数：{wear.UsesLeft}"));
});
```

---

## 二、给物品添加双击打开的面板（`ItemPanelWindow` + `WindowUI`）

如果你想让一件物品双击弹出一个小面板，让用户点按钮触发功能，给物品定义挂上 `ItemWindows.SetWindowBuilder` 即可：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

// 在 OnRegister(BuiltInFlows.Items, writer => ...) 或 OnPostRegister 里执行：
var toolId = new ResourceId("myfirstmod", "item", "smart_meter");

writer.Items.Get(toolId); // 确保物品已注册
ItemWindows.SetWindowBuilder(writer.Items.Get(toolId), item =>
{
    var wear = item.Get<ToolWear>();

    // 用 WindowValue 把数据和画面连起来，并在数据变化时通知界面刷新
    WindowChanges onItemChanged = (mount, invalidate) =>
    {
        item.Components.InformationChanged += invalidate;
        mount.OnClose(() => item.Components.InformationChanged -= invalidate);
    };
    var textValue = new WindowValue<string>(() => $"剩余次数：{wear.UsesLeft}", onItemChanged);
    var canWork = new WindowValue<bool>(() => wear.UsesLeft > 0, onItemChanged);

    var panel = WindowUI.Column(gap: 4,
        WindowUI.Text("检测仪控制面板", size: 14),
        WindowUI.ReactiveText(textValue, (_, v) => v, size: 12),
        WindowUI.Button(
            "执行一次检测",
            onClick: () => wear.ConsumeOne(),
            enabled: canWork)
    ).WithStyle(new WindowStyle(padding: 6, minWidth: 160));

    return new ItemPanelWindow(panel);
});
```

### 你不用自己算像素位置

- `WindowUI.Column(...)` 和 `WindowUI.Row(...)` 会自动按子控件的大小把它们一行行或一列列排好。
- `WindowStyle(padding: 6, minWidth: 160)` 负责留白和最小尺寸。
- 用 `new WindowValue<T>(读取函数, 变化通知)` 把数据连到控件上（注意在 `mount.OnClose(...)` 里解除事件订阅），数据变了界面就会重绘。

---

## 三、给已有的容器窗口工具栏追加按钮

如果想给游戏里打开的所有容器窗（比如背包、箱子）的右上角工具栏加一个小按钮，可以直接订阅商店场景事件：

```csharp
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;

// 在 OnRegister(BuiltInFlows.Scenes, ...) 中挂载场景扩展：
plan.OnPostRegister(BuiltInFlows.Scenes, writer =>
{
    var shopSceneId = new ResourceId("ps", "scene", "shop");
    if (writer.Scenes.TryGet(shopSceneId, out var sceneDef))
    {
        sceneDef.Extend(scene =>
        {
            if (scene is UnityShopScene shopScene)
            {
                shopScene.InventoryWindowToolbar += (item, mount) =>
                {
                    if (item.Storage == null) return;

                    WindowUI.Button(new WindowCaption("统计"), () =>
                    {
                        // 点击时读取 item.Components.Contents 等信息
                    })(mount);
                };
            }
        });
    }
});
```

注意传给你的第二个参数是 `mount`（`WindowMount`）：
- 你只要用 `WindowUI.*(mount)` 把按钮挂上去，框架会自动适配窗口皮肤和布局排版。
- 如果你在打开期间还订阅了外部事件，记得把取消订阅放进 `mount.OnClose(() => ...)`，窗口关掉时框架会自动帮你清理。

---

至此已完成从创建工程、注册物品、挂载能力到编写界面与扩展场景的基本流程。建议继续阅读 [核心概念](/concepts/01-components-and-interfaces)，梳理框架的设计模型与注册执行顺序。
