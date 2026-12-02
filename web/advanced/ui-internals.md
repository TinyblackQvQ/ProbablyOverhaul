# UI 与窗口内部实现

在 [使用声明式 UI](/ui/declarative-ui) 中你已经通过 `UI` 与 `WindowUI` 构建过窗口。本节说明声明式节点是如何挂载到 uGUI 节点树上的，以及 `ComposedWindow`、`WindowPanel` 与店铺悬浮窗在窗口栈中的管理机制。

## 声明式 UI 的挂载过程

```mermaid
sequenceDiagram
    participant Host as WindowHost
    participant Win as ComposedWindow
    participant Mount as UnityWindowMount
    participant Life as WindowLifetime
    participant Nodes as uGUI 组件树

    Host->>Win: Mount(host)
    Win->>Nodes: 创建全屏 RectTransform 并绑定 WindowInput
    Win->>Life: 创建本次打开周期的 WindowLifetime
    Win->>Mount: 创建根节点并执行 WindowElement(mount)
    Mount->>Nodes: 即时实例化 Button / Text / Slider / Layout
    Mount->>Life: 注册事件退订与动画停止回调
    Note over Win,Nodes: WindowChanges / WindowValue 触发时局部重建子节点
    Host->>Win: Close -> Unmount()
    Win->>Life: OnClose() 调用 WindowLifetime.Dispose()
    Life-->>Mount: 按注册逆序执行退订回调并销毁 GameObject
```

1. 当一个 `ComposedWindow` 被 `WindowHost` 挂载时，`UnityWindow.Mount(WindowHost)` 会在 `IUnityWindowScene.WindowRoot` 下创建以窗口类型命名的全屏容器 `RectTransform`，并用 `WindowInput` 监听鼠标左键点击焦点切换。
2. `ComposedWindow.Build(RectTransform)` 创建一个独立的 `WindowLifetime` 与 `UnityWindowMount` 根节点，然后执行 `WindowElement(mount)`。
3. 所有 `WindowUI.Button`、`Text`、`Slider`、`Row`、`Column`、`Overlay` 在 `mount` 时才即时创建真实的 Unity `GameObject` 与 uGUI 组件（`Image`、`Button`、`Slider`、`TMP_Text`），同时把事件解绑和动画停止委托注册进 `WindowLifetime`。
4. 每次文本、列表或语言切换触发 `WindowChanges` 或 `WindowValue<T>` 时，`mount.OnClose(...)` 注册的清理逻辑与动态刷新委托按需局部重建节点。
5. 窗口关闭（`Unmount()`）时，`ComposedWindow.OnClose()` 调用 `WindowLifetime.Dispose()`，按注册逆序释放所有订阅并销毁根 `GameObject`。

---

## API 参考

### 一、窗口基类与集成宿主：`UnityWindow`、`ComposedWindow`、`WindowPanel`、`IUnityWindowScene`

命名空间：`ProbablyOverhaul.Unity`

```csharp
public interface IUnityWindowScene : Scenes.IWindowScene
{
    RectTransform WindowRoot { get; }
}

public abstract class UnityWindow : Scenes.IWindow, Scenes.IWindowFocus
{
    public RectTransform Root { get; }
    protected Scenes.WindowHost Host { get; }

    public void Mount(Scenes.WindowHost host);
    protected abstract void Build(RectTransform root);
    protected virtual void OnClose() { }
    public void BringToFront();
    public void Unmount();
}

public sealed class ComposedWindow : UnityWindow, Presentation.IPositionedWindow
{
    public RectTransform Surface { get; }

    public ComposedWindow(
        Presentation.WindowElement content,
        TMP_FontAsset font = null,
        Presentation.WindowControlSkin skin = null,
        Func<string, string, string> translate = null,
        Presentation.WindowChanges languageChanged = null,
        Func<bool> canInteract = null);
}

public sealed class WindowPanel
{
    public WindowPanel(GameObject panel);
    public void Mount(RectTransform layer, Scenes.IWindow window);
    public void Focus();
    public void Unmount();
}

public static class WindowControls
{
    public static void Bind(Button button, Action action);
}
```

- `UnityWindow`：每次打开都生成一个全新子物体并在关闭时销毁；派生类只需重写 `Build(RectTransform root)` 与可选的 `OnClose()`。
- `ComposedWindow`：框架内置的声明式窗口实现，同时实现 `IPositionedWindow`，使场景可以对窗口位置进行统一排版和拖拽。
- `WindowPanel`：用于将原本已经存在于 Unity 预制体中的 `RectTransform` 临时挂载到 `WindowRoot` 图层中；卸载时还原其原先的父节点、锚点、尺寸、旋转与激活状态，不会销毁预制体对象本身。

---

### 二、框架内部 UI 与窗口管理类（内部结构参考）

以下类型在程序集中为 `internal`，仅供阅读源码或向框架提交代码时参考：

| 内部类型 | 命名空间 | 职责说明 |
| :--- | :--- | :--- |
| `UnityWindowMount` | `ProbablyOverhaul.Unity` | 继承自公开的 `WindowMount`，负责创建 `RectTransform`、记录左上角锚点布局、调用 `TMP_Text.GetPreferredValues` 测量文字宽高，并通过 `OnClose` 注册资源释放回调 |
| `WindowLifetime` | `ProbablyOverhaul.Unity` | 持有本次打开期内的 `WindowControlSkin`、`Translate`、语言变更通知、`AcceptsInput` 以及逆序清理队列 `List<Action>`；若某条清理抛出异常仍会继续清理其余句柄并聚合为 `AggregateException` |
| `WindowHit` / `WindowInput` | `ProbablyOverhaul.Unity` | 挂载在窗口根节点上的轻量射线标记与全局点击检测器；当场景存在两个及以上窗口时，点击任意窗口内部会自动调用 `WindowHost.Focus(window)` 将其移至栈顶与最前层级 |
| `UnityInfoView` | `ProbablyOverhaul.Presentation` | 将物品悬浮信息树（`ItemInfoEntry` / `UiNode`）差异化同步到 uGUI `HorizontalLayoutGroup`、`VerticalLayoutGroup`、`TextMeshProUGUI` 与进度条控件上；当连续两帧 `HasSameOutput` 为真时直接跳过节点重建 |
| `ShopFloatingWindow` | `ProbablyOverhaul.Unity` | 店铺内的可拖拽、可复用悬浮窗体，内置 `WindowHeader` 拖拽组件（`ShopWindowDrag`）、关闭按钮（支持 `Escape` 经 `MenuCancel` 关闭栈顶窗口）以及将窗体限制在视口范围内的 `ClampPosition` 静态方法；隐藏时使用 `Hide()` 以免重复触发关闭回调 |
