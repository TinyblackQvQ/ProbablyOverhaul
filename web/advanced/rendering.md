# 图像渲染管线

`ProbablyOverhaul.Unity.Visuals` 为物品提供了脱离具体 `GameObject` 预制体的分层渲染系统：物品在定义期通过 `ItemVisualBuilder` 组合多个 `RenderLayer`（`IRenderAssets` 组件），每个图层可以绑定到一个 `IRenderState` 状态源；运行期由 `ItemRenderBinding` 将图层变更合批并推送至挂接在界面或格子上的 `ItemRenderView`。

## 典型用法：为物品组装动态多层外观

```csharp
using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

public interface IChargeVisualState : IItemComponent, IRenderState
{
    bool GlowActive { get; }
}

public sealed class GlowLayer : IRenderable
{
    private readonly ISpriteLayerSource sprites;
    private readonly ResourceId glowSprite;

    public GlowLayer(ISpriteLayerSource sprites, ResourceId glowSprite)
    {
        this.sprites = sprites;
        this.glowSprite = glowSprite;
        sprites.Prepare(glowSprite);
    }

    public RenderLayerContent Resolve(IGameItem item, IRenderState state)
    {
        if (state is IChargeVisualState { GlowActive: true })
            return sprites.GetLayer(glowSprite).WithTint(new Color32(120, 240, 255, 255));
        return default; // 空内容会隐藏该层 RawImage
    }
}

public static void AttachGlowVisual(ItemDefinition definition, ISpriteLayerSource sprites)
{
    var builder = new ItemVisualBuilder();
    builder.AddLayer("glow", new GlowLayer(sprites, new ResourceId("mymod", "sprite", "Items/core_glow")));
    builder.Layer("glow").BindState(item => item.Get<IChargeVisualState>());
    IRenderAssets assets = builder.Build();

    definition.Extend(b => b.Add<IRenderAssets>(assets));
}
```

- 如果物品不需要保留原版基础贴图、完全由各自定义层绘制，则附着 `IReplacesBaseSprite` 标记接口即可隐藏底层基础图。

---

## API 参考

### 一、图层资源与构建：`ISpriteLayerSource`、`IRenderable`、`ItemVisualBuilder`

命名空间：`ProbablyOverhaul.Unity.Visuals`

```csharp
public interface ISpriteLayerSource
{
    void Prepare(ResourceId id);
    RenderLayerContent GetLayer(ResourceId id);
}

public interface IRenderable
{
    RenderLayerContent Resolve(IGameItem item, IRenderState state);
}

public static class RenderableExtensions
{
    public static void RequestRedraw(this IRenderable renderable, RenderLayerBinding target);
}

public interface IWithPrevTexture : IRenderable
{
    RenderLayerContent Resolve(IGameItem item, IRenderState state, RenderLayerContent prefix);
}

public interface IRenderState
{
    event Action Changed;
}

public interface IRenderAssets : ISharableComponent
{
    IReadOnlyList<RenderLayer> Layers { get; }
}

public interface IReplacesBaseSprite : IItemComponent { }
```

- `IWithPrevTexture`：接收前面所有可见图层合成后的 `prefix`（包含合成纹理、`Uv` 与物品局部坐标系下的 `Bounds`），常用于叠加整图染色或遮罩后期特效。
- `IRenderAssets` 继承自 `ISharableComponent`，同一个 `ItemVisualBuilder.Build()` 产出的只读资源描述可以被同一 `ItemDefinition` 的所有实例共享。

#### 图层描述结构：`RenderLayerContent`、`RenderLayer`、`ItemVisualBuilder`

```csharp
public readonly struct RenderLayerContent
{
    public Color32 Tint { get; }
    public Texture Texture { get; }
    public Material Material { get; }
    public Rect Uv { get; }
    public Rect? Bounds { get; }

    public RenderLayerContent(Texture texture, Material material = null, Rect? uv = null);
    public RenderLayerContent(Texture texture, Rect bounds, Material material = null, Rect? uv = null);
    public Rect GetUvForBounds(Rect bounds);
    public RenderLayerContent WithTint(Color32 color);
}

public sealed class RenderLayer
{
    public string Id { get; }
    public IRenderable Content { get; }
    public RenderLayer(string id, IRenderable content);
}

public sealed class ItemVisualBuilder
{
    public LayerEdit Layer(string id);
    public void AddLayer(string id, IRenderable content);
    public void InsertLayer(int index, string id, IRenderable content);
    public void MoveLayer(string id, int index);
    public IRenderAssets Build();

    public sealed class LayerEdit
    {
        public string Id { get; }
        public void SetContent(IRenderable renderable);
        public void BindState(Func<IGameItem, IRenderState> selectState);
    }
}
```

- `RenderLayerContent.Bounds` 使用以左下角 `(0, 0)`、右上角 `(1, 1)` 为基准的物品局部归一化矩形；为 `null` 时按全物品区域绘制。

---

### 二、运行期合批与视图绑定：`UnityItemRenderer`、`ItemRenderQueue`、`ItemRenderBinding`

命名空间：`ProbablyOverhaul.Unity.Visuals`

```csharp
[DefaultExecutionOrder(100)]
public sealed class UnityItemRenderer : MonoBehaviour
{
    public ItemRenderQueue Queue { get; }
}

public sealed class ItemRenderQueue : IUpdatable, IFixedUpdatable
{
    public bool HasPendingChanges { get; }
    public void OnUpdate(double elapsedSeconds);
    public void OnFixedUpdate(double elapsedSeconds);
    public void Flush();
}

public sealed class ItemRenderBinding : IDisposable
{
    public IReadOnlyList<RenderLayerBinding> Layers { get; }

    public ItemRenderBinding(IGameItem item, ItemRenderQueue queue);
    public ItemRenderBinding(IGameItem item, ItemRenderQueue queue, int prefixWidth, int prefixHeight);
    public ItemRenderBinding(IGameItem item, ItemRenderQueue queue, Func<IPrefixCompositor> createCompositor);

    public ItemRenderView Attach(RectTransform parent);
    public IDisposable RegisterState(IRenderState state);
    public void RequestRedraw();
    public void Flush();
    public void Dispose();
}
```

**合批更新与资源释放流程**：

```mermaid
flowchart LR
    State["IRenderState.Changed"] -->|"入队重绘"| Layer["RenderLayerBinding"]
    Layer -->|"收集待更新层"| Binding["ItemRenderBinding"]
    Binding -->|"登记到当前帧"| Queue["ItemRenderQueue"]
    Renderer["UnityItemRenderer.LateUpdate"] -->|"调用 Queue.Flush()"| Prefix{"存在 IWithPrevTexture?"}
    Prefix -->|"否"| Direct["Resolve(item, state) 输出到 RawImage"]
    Prefix -->|"是"| Comp["UnityPrefixCompositor 合成前缀纹理"]
    Comp --> Direct
    Destroy["IGameItem.Destroyed"] -->|"Dispose()"| Release["取消订阅并销毁 ItemRenderView"]
```

1. 状态组件触发 `IRenderState.Changed` 时，对应的 `RenderLayerBinding` 进入 `ItemRenderBinding` 的待刷新队列，再将 `ItemRenderBinding` 入队至 `ItemRenderQueue`。
2. `UnityItemRenderer.LateUpdate` 统一执行 `Queue.Flush()`，在同一帧内多次修改状态只会重绘一次并只计算一次必要的 `IWithPrevTexture` 合成纹理。
3. 每个通过 `Attach(parent)` 挂载的 `ItemRenderView` 监听所属层变化并将结果写入各自 `RawImage`；所有视图失活或销毁时自动停用绑定中的 `IUpdatable` / `IFixedUpdatable` 帧更新；`item.Destroyed` 触发时自动 `Dispose()` 全部渲染绑定。

---

### 三、内置动态外观实现（内部结构参考）

以下类均为框架 `internal` 实现，面向需要贡献内置系统视觉行为的开发者作为参考：

- **药水瓶外观（`BottleAppearance`，`ProbablyOverhaul.Chemistry`）**：实现 `ItemComponent` 与 `IRenderState`。监听 `ILiquidContainer.Changed`，按总容积比例计算 `Level`（`0..5` 档液面）以及各化学物质按 `ColorWeight` 加权平均后的 `Rgb` 和 `Palette`（`0=blue`、`1=red`、`2=dark`），仅在档位或色板变化时触发 `Changed`。
- **酿酒瓶外观（`WineArtwork`，`ProbablyOverhaul.Gameplay`）**：通过 `WineArtwork.BindBottle(definition, sprites)` 附加 `IItemSpriteVariant` 与 `"label"` 渲染层，监听 `Components.InformationChanged` 切换空瓶、发酵中、成品酒瓶与标签样式。
- **枪械与配件拼接（`EquipmentArtwork`，`ProbablyOverhaul.Manufacturing`）**：提供 `BindPart(part, sprites)`（记录配件对应不同枪体的像素偏移 `EquipmentSpritePlacement`）与 `BindGun(sprites, bodySprite)`（按 `stock` → `body` → `rail` → `magazine` → `underbarrel` → `barrel` 层序挂载 `ItemVisualBuilder` 并绑定至枪械的 `EquipmentVisualState`）。
