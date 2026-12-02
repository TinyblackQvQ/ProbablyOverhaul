# 玩法：枪械系统

枪械由**枪械本体属性与插槽（`EquipmentMounts` / `IEquipmentRatings` / `IItemSockets`）**、**配件组件（`IEquipmentAttachment`）**与**安装态外观定位（`IEquipmentAttachmentArtwork`）**组成。

---

## 一、基本用法

### 1. 注册一个可安装到枪械上的新配件

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using UnityEngine;

public sealed class ReflexSight : ItemComponent, IEquipmentAttachment, IEquipmentAttachmentArtwork
{
    private static readonly ResourceId InstalledArt = new("myfirstmod", "sprite", "reflex_installed");

    public EquipmentSocketKind Socket => EquipmentSocketKind.Rail;
    public ResourceId? ExclusiveGroup => null;

    public bool Fits(IGameItem equipment)
    {
        // 检查枪械是否支持 Rail 插槽等条件
        return equipment.TryGet<IEquipmentMounts>(out _);
    }

    public int Percent(EquipmentRating rating) => rating == EquipmentRating.Accuracy ? 15 : 0;
    public int Flat(EquipmentRating rating) => rating == EquipmentRating.Style ? 5 : 0;

    public bool TryLocate(ResourceId equipment, out EquipmentSpritePlacement placement)
    {
        placement = new EquipmentSpritePlacement(InstalledArt, new Vector2(4f, 6f));
        return true;
    }
}
```

### 2. 给枪械框架声明挂载点（`EquipmentMounts`）

```csharp
builder.Add<IEquipmentMounts>(new EquipmentMounts(
    barrelAnchor: (42, 8),
    magazineType: new ResourceId("ps", "category", "pistol_reload"),
    stockMount: true,
    foregripX: 28
));
```

---

## 二、核心 API 参考（`ProbablyOverhaul.Manufacturing` & `ProbablyOverhaul.Gameplay`）

### 1. 品级与六维属性（`PrintedEquipment.cs`）

```csharp
public enum EquipmentGrade { Poor, Fair, Good, Excellent, New }

public interface IEquipmentGrade : IItemComponent
{
    EquipmentGrade Grade { get; set; }
}

public interface IAssemblyPart : IItemComponent { }

public interface IFrameProduct : IItemComponent
{
    void Assemble(EquipmentGrade grade, int? printQuality);
}

public enum EquipmentRating { Firepower, Style, Reliability, Recoil, Ergonomics, Accuracy }

public interface IEquipmentRatings : IItemComponent
{
    int Rating(EquipmentRating stat);
    SuppressionLevel Suppression { get; }
}
```

### 2. 配件插槽与工作规则（`EquipmentSockets.cs`、`IItemDropTarget.cs`）

```csharp
public enum EquipmentSocketKind { Stock, Rail, Magazine, Underbarrel, Barrel, Special }
public enum SuppressionLevel { None, Makeshift, Regular }

public interface IItemSocket : IItemComponent
{
    IGameItem Installed { get; }
    bool CanInstall(IGameItem item);
    bool TryInstall(IGameItem item);
    bool TryRemove(out IGameItem item);
}

public interface IItemSockets : IItemComponent
{
    IReadOnlyList<IItemSocket> Sockets { get; }
}

public interface IEquipmentMounts : IItemComponent
{
    (int X, int Y)? BarrelAnchor { get; }
    ResourceId? MagazineType { get; }
    bool StockMount { get; }
    int ForegripX { get; }
}

public interface IEquipmentAttachment : IItemComponent
{
    EquipmentSocketKind Socket { get; }
    ResourceId? ExclusiveGroup { get; }
    bool Fits(IGameItem equipment);
    int Percent(EquipmentRating rating);
    int Flat(EquipmentRating rating);
}

public interface IEquipmentFootprint : IItemComponent
{
    ShapeGrid Apply(IGameItem equipment, IGameItem part, ShapeGrid body);
}

public sealed class EquipmentSuppressor : ISharableComponent
{
    public EquipmentSuppressor(SuppressionLevel level);
    public SuppressionLevel Level { get; }
}

public interface IEquipmentWorkPolicy
{
    bool AllowsEquipmentWork(IGameItem heldItem, IGameItem equipment, IGameItem supply, IGameItem removing);
}

public static class EquipmentWork
{
    public static bool IsAllowed(IGameItem equipment, IGameItem supply, IGameItem removing = null);
}
```

- **`IEquipmentFootprint`**：枪托或加长枪管等配件可以据此按插槽零件动态修改枪械占格形状；`EquipmentWork.IsAllowed` 用于在委托修理或锁定场合检查能否拆装某件配件。

### 3. 配件安装态外观定位（`EquipmentArtwork.cs`）

```csharp
public readonly struct EquipmentSpritePlacement
{
    public EquipmentSpritePlacement(ResourceId sprite, Vector2 offset, float bodyOffsetX = 0);
    public ResourceId Sprite { get; }
    public Vector2 Offset { get; }
    public float BodyOffsetX { get; }
}

public interface IEquipmentAttachmentArtwork : IItemComponent
{
    bool TryLocate(ResourceId equipment, out EquipmentSpritePlacement placement);
}
```

- 配件安装后，渲染器读取 `IEquipmentAttachmentArtwork.TryLocate(...)` 将配件精灵叠加到枪械图层上（例如带 `BodyOffsetX` 偏移的枪口件或加长枪托），插槽改变时图标即时重绘。
