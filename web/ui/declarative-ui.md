# UI 与窗口（应用篇）：使用声明式 UI

声明式 UI 位于 `ProbablyOverhaul.Presentation` 与 `ProbablyOverhaul.Unity` 命名空间，分成两组：
1. **`UI`**：为物品详情或悬停面板构建 `ItemInfo`（文本、进度条、横纵排）；
2. **`WindowUI`**：为独立窗口或物品面板构建 `WindowElement` 控件树。

---

## 一、快速上手

### 1. 物品信息构建（`UI`）

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

ItemInfo BuildMeter(int current, int max) =>
    UI.Column(
        UI.Row(UI.ProgressBar(current, max), UI.Text($"{current}/{max}")),
        UI.Text("晃动瓶身", TextEffects.Swing)
    ).OnlyIn(ItemInfoView.Details);
```

### 2. 交互窗口与动态刷新（`WindowUI` & `WindowValue<T>`）

```csharp
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

ItemWindowContent BuildPanel(MyCounter comp)
{
    WindowChanges onChanged = (mount, invalidate) =>
    {
        comp.Owner.Components.InformationChanged += invalidate;
        mount.OnClose(() => comp.Owner.Components.InformationChanged -= invalidate);
    };

    var count = new WindowValue<int>(() => comp.Count, onChanged);
    var enabled = new WindowValue<bool>(() => comp.Count < 10, onChanged);
    var auto = new WindowValue<bool>(() => comp.AutoRun, onChanged);

    WindowElement element = WindowUI.Column(gap: 4,
        WindowUI.Text("计数器", size: 14),
        WindowUI.ReactiveText(count, (_, v) => $"当前值：{v}", size: 10),
        WindowUI.Toggle("自动累加", auto, v => comp.SetAutoRun(v)),
        WindowUI.Button("加一", () => comp.AddOne(), enabled: enabled),
        WindowUI.ProgressBar(new WindowValue<float>(() => comp.Count / 10f, onChanged), width: 100)
    ).WithStyle(new WindowStyle(padding: 6, minWidth: 150));

    return new ItemPanelWindow(element);
}
```

---

## 二、物品信息 API 参考（`ProbablyOverhaul.Presentation`）

### `InfoUi.cs`

```csharp
public enum TextEffects { None, Swing }

public readonly struct UiNode
{
    public static implicit operator ItemInfo(UiNode node);
    public ItemInfo OnlyIn(ItemInfoView view);
}

public static class UI
{
    public static UiNode Text(string text, TextEffects effect = TextEffects.None);
    public static UiNode Text(string text, ITextEffect effect);
    public static UiNode ProgressBar(double value, double maximum);
    public static UiNode Row(params UiNode[] children);
    public static UiNode Column(params UiNode[] children);
}
```

---

## 三、窗口控件与绑定 API 参考（`ProbablyOverhaul.Presentation` & `ProbablyOverhaul.Unity`）

### 1. 基础委托与绑定类型（`WindowLayout.cs`、`WindowBindings.cs`、`WindowSliders.cs`）

```csharp
public delegate void WindowElement(WindowMount mount);
public delegate void WindowChanges(WindowMount mount, Action invalidate);

public readonly struct WindowStyle
{
    public int Padding { get; }
    public int MinWidth { get; }
    public int MinHeight { get; }
    public WindowStyle(int padding = 0, int minWidth = 0, int minHeight = 0);
}

public abstract class WindowMount
{
    public abstract RectTransform Root { get; }
    public abstract TMP_FontAsset Font { get; }
    public WindowControlSkin Skin { get; }
    public bool AcceptsInput { get; }
    public Vector2 Size { get; }
    public string Translate(string table, string key);
    public abstract WindowMount Child(string name, Action<Vector2> sizeChanged = null);
    public abstract void Place(float x, float y);
    public void SetSize(Vector2 size);
    public void OnClose(Action release);
}

public sealed class WindowValue<T>
{
    public Func<T> Read { get; }
    public WindowValue(Func<T> read, WindowChanges changes = null);
    public static implicit operator WindowValue<T>(T constant);
    public void Watch(WindowMount mount, Action<T> display);
}

public sealed class WindowCaption
{
    public WindowCaption(Func<WindowMount, string> read, WindowChanges changes = null);
    public static implicit operator WindowCaption(string value);
    public static WindowCaption Localized(string key, string table = "Mechanic");
}

public readonly struct WindowSliderScale
{
    public float Min { get; }
    public float Max { get; }
    public float Step { get; }
    public WindowSliderScale(float min, float max, float step = 0);
}
```

### 2. `WindowUI` 完整控件方法

```csharp
public static partial class WindowUI
{
    // 布局与文本
    public static WindowElement Text(string value, float size = 12, Color? color = null);
    public static WindowElement Text(string value, ITextEffect effect, float size = 12, Color? color = null);
    public static TextPlayback Text(TMP_Text slot, string value, ITextEffect effect = null);
    public static WindowElement Custom(Action<WindowMount> draw);
    public static WindowElement Row(params WindowElement[] children);
    public static WindowElement Row(int gap, params WindowElement[] children);
    public static WindowElement Column(params WindowElement[] children);
    public static WindowElement Column(int gap, params WindowElement[] children);
    public static WindowElement WithStyle(this WindowElement element, WindowStyle style);

    // 按钮与选择控件
    public static WindowElement Button(WindowCaption caption, Action onClick, WindowValue<bool> enabled = null, int minWidth = 16);
    public static WindowElement Button(WindowElement face, Action onClick, Sprite background = null);
    public static WindowElement Toggle(WindowCaption caption, WindowValue<bool> value, Action<bool> change,
        WindowValue<bool> enabled = null, Color? captionColor = null);
    public static WindowElement RadioGroup(WindowCaption[] captions, WindowValue<int> selected, Action<int> select,
        Color?[] captionColors = null);
    public static WindowElement Dropdown(WindowCaption[] choices, WindowValue<int> selected, Action<int> select,
        int width = 72, int maxVisible = 6, WindowValue<bool> enabled = null);
    public static bool TryDismissDropdown();

    // 数据响应、进度与容器控件
    public static WindowElement ReactiveText<T>(WindowValue<T> value, Func<WindowMount, T, string> format,
        float size = 6, Color? color = null, WindowValue<bool> enabled = null);
    public static WindowElement InfoLink(WindowCaption tooltip);
    public static WindowElement ProgressBar(WindowValue<float> fraction, int width = 70, Color? color = null);
    public static WindowElement ShowWhen(WindowValue<bool> visible, WindowElement element);
    public static WindowElement Tabs(int initial, params (WindowCaption Caption, WindowElement Page)[] pages);
    public static WindowElement ScrollList<T>(Func<IReadOnlyList<T>> rows, WindowChanges changed,
        Func<T, WindowElement> drawRow, int width, int maxHeight, int gap = 2,
        WindowValue<T> reveal = null, bool showScrollbar = false);

    // 滑条
    public static WindowElement Slider(WindowSliderScale scale, WindowValue<float> value, Action<float> change,
        int width = 96, WindowValue<bool> enabled = null);
    public static WindowElement Slider(WindowValue<WindowSliderScale> scale, WindowValue<float> value, Action<float> change,
        int width = 96, WindowValue<bool> enabled = null, int hitHeight = 8);
    public static WindowElement RangeSlider(WindowSliderScale scale, WindowValue<(float Low, float High)> value,
        Action<float, float> change, int width = 96, WindowValue<bool> enabled = null);

    // 直接挂载到已有 RectTransform
    public static MountedElement Mount(RectTransform parent, WindowElement content, TMP_FontAsset font = null,
        WindowControlSkin skin = null, Func<string, string, string> translate = null,
        WindowChanges languageChanged = null, Func<bool> canInteract = null);
}
```

### 3. 独立场景弹窗：`ComposedWindow`（`src/feature/ui/ComposedWindow.cs`）

```csharp
// 命名空间：ProbablyOverhaul.Unity
public sealed class ComposedWindow : UnityWindow, IPositionedWindow
{
    public RectTransform Surface { get; }
    public ComposedWindow(WindowElement content, TMP_FontAsset font = null, WindowControlSkin skin = null,
        Func<string, string, string> translate = null, WindowChanges languageChanged = null, Func<bool> canInteract = null);
}
```

需要将独立界面接入场景 `WindowHost` 时，在 `WindowHost.Register(id, () => new ComposedWindow(element))` 中注册即可由场景托管打开、置顶聚焦与 `Escape` 关闭。
