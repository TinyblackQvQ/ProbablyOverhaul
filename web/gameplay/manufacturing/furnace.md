# 工业制造：熔炉与金属纯度

熔炉系统使用 **投料组件（`IFurnaceFeed`）** 识别金属原料和燃料，再把熔炼后的纯度结果通过 **金属材料组件（`IMetalMaterial`）** 写到产物金属锭上。

---

## 一、基本用法

### 1. 让自定义物品能投入熔炉或持有纯度

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

// 1. 注册一个可作原料投入熔炉的零件
var partDef = new ItemDefinition(new ResourceId("myfirstmod", "item", "iron_casing"), ShapeGrid.SingleCell, builder =>
{
    builder.Add<IFurnaceFeed>(new FurnaceFeed(FurnaceFeedKind.Scrap));
});

// 2. 注册一种带纯度属性的金属锭（默认支持 IItemStateComponent 存盘）
var ingotDef = new ItemDefinition(new ResourceId("myfirstmod", "item", "alloy_ingot"), ShapeGrid.Rectangle(2, 1), builder =>
{
    builder.Add<IMetalMaterial>(new MetalMaterial { Purity = MetalPurity.High });
});
```

---

## 二、核心 API 参考（`ProbablyOverhaul.Manufacturing`）

### 1. 投料与熔炉模块（`src/gameplay/manufacturing/Furnace.cs`）

```csharp
public enum FurnaceFeedKind { Scrap, Ore, Junk, Flux, ReusableFlux }

public interface IFurnaceFeed : IItemComponent
{
    FurnaceFeedKind Kind { get; }
}

public sealed class FurnaceFeed : IFurnaceFeed, ISharableComponent
{
    public FurnaceFeed(FurnaceFeedKind kind);
    public FurnaceFeedKind Kind { get; }
}

public interface IFurnaceModule : IItemComponent
{
    bool Blast { get; }
    bool RecyclesJunk { get; }
    int EfficiencyPercent { get; }
}
```

- `FurnaceFeedKind` 决定了熔炉如何处理这件投入物（废料、矿石、杂物回收、助溶剂、可重复使用助溶剂）。
- 自定义熔炉模块只需实现 `IFurnaceModule` 并挂载到模块物品上：开启 `Blast` 可进入鼓风高效流程，开启 `RecyclesJunk` 可处理 `Junk` 原料，`EfficiencyPercent` 调整消耗效率。

### 2. 金属纯度与共享定价（`src/gameplay/manufacturing/MetalMaterial.cs`）

```csharp
public enum MetalPurity { VeryLow, Low, Fair, High, VeryHigh, Perfect }

public interface IMetalMaterial : IItemComponent
{
    MetalPurity Purity { get; set; }
}

public sealed class MetalMaterial : ItemComponent, IMetalMaterial, IItemStateComponent
{
    public MetalPurity Purity { get; set; }
    public string StateKey { get; }
    public int SchemaVersion { get; }
    public JObject SaveData();
    public void ReadData(JObject data, int version);
}
```

- 金属锭的显示提示、单位价值（`IItemUnitValue`）以及 3D 打印配方读入纯度时，都统一通过物品上的 `IMetalMaterial` 接口读写。
- 如果你想做自己的纯度计算器或冶炼后加工设备，只需要调用 `item.TryGet<IMetalMaterial>(out var mat)` 修改 `mat.Purity`。
