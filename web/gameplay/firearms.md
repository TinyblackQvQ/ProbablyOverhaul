# 玩法：枪械系统

枪械系统采用**“枪持开放插槽表、配件自带装配/扩格规则与贴图”**的解耦设计：

- **插槽布局流（`EquipmentSockets.Layouts`）**：枪械在加载期按物品 `ResourceId` 注册开放插槽序列与槽位像素锚点；任何模组可在发布前为已有枪械追加或修改插槽，也可注册自定义 `equipment_socket` 种类。
- **配件独立裁决与叠加（`IEquipmentAttachment` / `IEquipmentFootprint` / `IEquipmentAttachmentOverlay`）**：配件自行决定适配哪些武器（读取 `IEquipmentMounts`、`ICartridgeFamily` 等组件）、如何改写占格、加成多少数值，以及自身安装态精灵贴图。
- **贴图覆盖流（`EquipmentArtwork.Placements`）**：按枪械插槽层序统一叠加渲染；常规情况自动组合“枪身槽位 `Anchor` + 配件自身 `IEquipmentAttachmentOverlay` / 默认精灵”，仅特例需微调像素时向该流写入 `(attachmentId, equipmentId)` 覆盖即可。

---

## 一、基本用法

### 1. 注册一个自动叠加的通用配件

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using UnityEngine;

public sealed class CustomRailOptic : ItemComponent, IEquipmentAttachment, IEquipmentAttachmentOverlay, IEquipmentAttachmentArtwork
{
    private static readonly ResourceId InstalledArt = new("mymod", "sprite", "optic_installed");

    public EquipmentSocketKind Socket => EquipmentSocketKind.Rail;
    public ResourceId? ExclusiveGroup => null;

    // 装配规则由配件自己决定，不写死在枪身上
    public bool Fits(IGameItem equipment) => equipment.TryGet<IEquipmentMounts>(out _);

    public int Percent(EquipmentRating rating) => rating == EquipmentRating.Accuracy ? 15 : 0;
    public int Flat(EquipmentRating rating) => rating == EquipmentRating.Style ? 5 : 0;

    // 自动叠加到任何枪的 Rail 插槽 Anchor 上
    public bool TryGetOverlay(IGameItem equipment, EquipmentSlotSpec slot, out EquipmentSpritePlacement overlay)
    {
        overlay = new EquipmentSpritePlacement(InstalledArt, new Vector2(slot.Anchor.X, slot.Anchor.Y));
        return true;
    }

    public bool TryLocate(ResourceId equipment, out EquipmentSpritePlacement placement)
    {
        placement = new EquipmentSpritePlacement(InstalledArt, Vector2.zero);
        return true;
    }
}
```

对于常见配件，也可以直接复用 `EquipmentAttachment`、`EquipmentFootprints` 与 `EquipmentAttachmentArtwork`，无需手写实现类。

### 2. 在开放插槽流中声明新枪或给既有枪扩展插槽

```csharp
var charmSocket = new ResourceId("mymod", "equipment_socket", "charm");
var newGunId = new ResourceId("mymod", "item", "custom_pistol");

plan.OnRegister(EquipmentSockets.Layouts, w =>
{
    // 新枪基于原版 8 槽扩展，填入各槽底图锚点并追加第 9 个挂饰槽
    w.DefineVanilla(newGunId, l => l
        .SetAnchor(EquipmentSocketKind.Rail, 24, 5)
        .SetAnchor(EquipmentSocketKind.Barrel, 64, -3)
        .Add(charmSocket, layerOrder: 60, anchor: (10, -14)));
});

// 在 OnPostRegister 为原版手枪追加同一自定义槽位
plan.OnPostRegister(EquipmentSockets.Layouts, w =>
{
    w.Edit(new ResourceId("ps", "item", "glock_receiver"),
        l => l.Add(charmSocket, layerOrder: 60, anchor: (8, -12)));
});
```

在 `BuiltInFlows.Items` 阶段读取冻结后的布局与贴图目录进行组装：

```csharp
plan.OnRegister(BuiltInFlows.Items, (w, results) =>
{
    var layouts = results.Get(EquipmentSockets.Layouts);
    var artworkCatalog = results.Get(EquipmentArtwork.Placements);
    var statTexts = EquipmentStatTexts.Bind(w.Texts);

    w.Register(new ItemDefinition(newGunId, b =>
    {
        var body = ShapeGrid.Rectangle(4, 3);
        var layout = layouts.GetOrDefault(newGunId);
        var art = EquipmentArtwork.BindGun(w.Assets, new ResourceId("mymod", "sprite", "custom_pistol"), layout, artworkCatalog);
        EquipmentAssembly.AttachFirearm(
            b, body,
            ratings: new[] { 32, 30, 40, 35, 50, 45 },
            repairability: 60,
            grade: EquipmentGrade.Good,
            mounts: new EquipmentMounts((4, 0), EquipmentMagazineTypes.Heavy10mm),
            socketLayout: layout,
            statTexts: statTexts,
            artwork: art);
    }));
});
```

---

## 二、核心 API 参考（`ProbablyOverhaul.Manufacturing` & `ProbablyOverhaul.Gameplay`）

### 1. 开放插槽定义与注册流（`EquipmentSockets.cs`）

```csharp
public static class EquipmentSocketTypes
{
    public static readonly ResourceId Stock, Rail, Magazine, Underbarrel, Barrel, Special;
    public static ResourceId FromKind(EquipmentSocketKind kind);
    public static EquipmentSocketKind? ToKind(ResourceId id);
    public static ResourceId Resolve(IEquipmentAttachment attachment);
}

public interface IEquipmentSocketAttachment : IEquipmentAttachment
{
    ResourceId SocketType { get; }
}

public readonly struct EquipmentSlotSpec
{
    public static IReadOnlyList<EquipmentSlotSpec> VanillaDefault { get; }
    public EquipmentSlotSpec(ResourceId socketType, bool allowDuplicateDefinition = false,
        bool shiftBody = false, int layerOrder = 50, (float X, float Y) anchor = default);
    public EquipmentSlotSpec(EquipmentSocketKind kind, bool allowDuplicateDefinition = false,
        bool? shiftBody = null, int? layerOrder = null, (float X, float Y) anchor = default);
}

public sealed class EquipmentSockets : ItemComponent, IItemSockets, ...
{
    public static readonly ContentFlow<EquipmentSocketLayoutWriter, EquipmentSocketCatalog> Layouts;
    public EquipmentSockets(IItemFactory factory, ShapeGrid body, IReadOnlyList<EquipmentSlotSpec> slots = null);
    public IReadOnlyList<EquipmentSlotSpec> Layout { get; }
    public SuppressionLevel Suppression { get; }
    public void Modifiers(EquipmentRating rating, out long percent, out long flat);
}
```

### 2. 品级、六维评分、修理与枪框组装（`PrintedEquipment.cs`、`PrintedAttachments.cs`）

- **`EquipmentGrade` / `IEquipmentGrade` / `Equipment` / `RatedEquipment` / `MeleeEquipment` / `EquipmentRepair` / `EquipmentFrame` / `EquipmentRatings`**：全部公开，可按组件自由组合，或直接调用 `EquipmentAssembly.AttachFirearm(...)` 一次性挂载。
- **`EquipmentAttachment`** / **`EquipmentFootprints`** / **`EquipmentMagazineTypes`** / **`EquipmentExclusiveGroups`**：提供标准六维数值修正、Tooltip 输出与 `Barrel`/`Magazine`/`CompactMagazine`/`Underbarrel`/`Foregrip`/`RearStock(offset)` 等共用占格扩展。

```csharp
public enum EquipmentGrade { Poor, Fair, Good, Excellent, New }
public enum EquipmentRating { Firepower, Style, Reliability, Recoil, Ergonomics, Accuracy }

public interface IEquipmentFootprint : IItemComponent
{
    ShapeGrid Apply(IGameItem equipment, IGameItem part, ShapeGrid body, out (int X, int Y) inputOffset);
}

public interface IEquipmentWorkPolicy
{
    bool AllowsEquipmentWork(IGameItem heldItem, IGameItem equipment, IGameItem supply, IGameItem removing);
}
```

### 3. 配件叠加与贴图覆写流（`EquipmentArtwork.cs`）

```csharp
public interface IEquipmentAttachmentOverlay : IItemComponent
{
    bool TryGetOverlay(IGameItem equipment, EquipmentSlotSpec slot, out EquipmentSpritePlacement overlay);
}

public sealed class EquipmentAttachmentArtwork : IEquipmentAttachmentArtwork, IEquipmentAttachmentOverlay, ISharableComponent { ... }

public static class EquipmentArtwork
{
    public static readonly ContentFlow<EquipmentArtworkWriter, EquipmentArtworkCatalog> Placements;
    public static IEquipmentAttachmentArtwork BindPart(ResourceId part, ISpriteLayerSource sprites, EquipmentArtworkCatalog catalog = null);
    public static IRenderAssets BindGun(ISpriteLayerSource sprites, ResourceId bodySprite,
        IReadOnlyList<EquipmentSlotSpec> layout = null, EquipmentArtworkCatalog catalog = null);
}
```

- `EquipmentArtwork.BindGun` 按枪械插槽的 `LayerOrder` 动态建立 `socket_<i>` 与 `body` 图层（`LayerOrder < 0` 在枪身下方，如后置枪托），任何 `ShiftBody` 槽位的 `BodyOffsetX` 自动驱动枪身右移。
- 仅在某对 `(partId, equipmentId)` 存在特殊像素偏移需求时，向 `EquipmentArtwork.Placements` 登记 `SetPlacement(...)`（其优先级高于槽位锚点默认合成）。
