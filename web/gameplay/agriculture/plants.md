# 农牧业：植物线（植物基因与水培）

植物线分为两部分：用 `AgricultureFlows.PlantGenes` 注册与继承的**植物基因系统**，以及依托 `HydroponicDefinition` 和 `IItemHydroponicSeed` 运行的**水培培育系统**。

---

## 一、快速上手

### 1. 注册一个植物基因（`IPlantGene`）

植物基因在 `BuiltInFlows` 之外单独声明在 `AgricultureFlows.PlantGenes`（也支持 `[ContentEntry(typeof(PlantGeneEntries), "fast_growth")]`）：

```csharp
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

public sealed class YieldBoostGene : IPlantAttributeGene
{
    public ResourceId Id { get; }
    public int Complexity => 2;

    public YieldBoostGene(ResourceId id) => Id = id;

    public float Percent(PlantAttribute attribute, int rank)
    {
        return attribute == PlantAttribute.Yield ? rank * 15f : 0f;
    }
}

// 在 ConfigureRegistration 中注册：
plan.OnRegister(AgricultureFlows.PlantGenes, genes =>
{
    genes.Register(new YieldBoostGene(new ResourceId("myfirstmod", "plant_gene", "yield_boost")));
});
```

### 2. 注册一种可水培的作物种子（`ItemHydroponicSeed`）

构造 `HydroponicCrop` 并为种子挂载 `ItemHydroponicSeed`（若使用基因系统，再传入 `PlantGenome`）：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

var seedId = new ResourceId("myfirstmod", "item", "mint_seed");
var leafId = new ResourceId("myfirstmod", "item", "mint_leaf");

var crop = new HydroponicCrop(
    harvestItem: leafId,
    growthRequired: 300,
    harvestCount: 4,
    waterMillilitresPerNight: 250,
    nutrientLevel: 50,
    nutrientRange: 50,
    mineralUsePerStep: 40,
    refruitRequired: 150 // 非 null 即为多年生作物：首次收割后从 150 继续结果
);

var seedDef = new ItemDefinition(seedId, ShapeGrid.SingleCell, builder =>
{
    builder.Add<IItemHydroponicSeed>(new ItemHydroponicSeed(crop));
});
items.Register(seedDef);
```

如果单次收获要产出多种不同物品，或者需要根据健康度/基因组动态修改成品，使用带自定义回调 `Func<HydroponicHarvestContext, IReadOnlyList<HydroponicHarvestOutput>> harvest` 的 `HydroponicCrop` 重载。

---

### 修改单株作物与收获物成分

从内置种子查询 `IEditableHydroponicSeed`，通过 `SetBaseCrop` 修改单株的基础作物。普通数值随种子存档。自定义采收函数对应的 `HydroponicCrop` 应先在 `AgricultureFlows.HydroponicCrops` 中登记为 `HydroponicCropDefinition`，读档时按 `hydroponic_crop` 资源 ID 恢复。模组移除该资源后，读档错误会显示缺失的 ID。

从收获物查询 `IHarvestCompositionModifiers`，通过 `SetModifier(source, edit)` 提交成分调整。回调使用 `LiquidReaction` 的公开方法修改工作样本。保留同一个来源对象可替换贡献，`RemoveModifier(source)` 可单独撤回。物品保存自定义基础成分；模组在自身装配或效果恢复时重新安装行为修正。

实现 `IHydroponicModuleStatus` 的水培机可为界面提供当前 `GrowingSeed` 和模块总效率、性能、质量。内置实现按物品信息版本缓存模块读数，外部组件未通知时，下一次读取最迟一秒重新采样。实际生产周期每次读取已安装模块。

## 二、植物基因 API 参考

### 1. 注册入口（`ProbablyOverhaul.Agriculture`）

```csharp
public static class AgricultureFlows
{
    public static readonly ContentFlow<GeneWriter<IPlantGene>, IReadOnlyDictionary<ResourceId, IPlantGene>> PlantGenes;
}

public sealed class GeneWriter<TGene> : ContentContext where TGene : class, ICreatureGene
{
    public bool TryGet(ResourceId id, out TGene definition);
    public void Register(TGene definition);
    public bool Remove(ResourceId id);
}

public sealed class PlantGeneEntries : IContentEntryAdapter<IPlantGene>
{
    public void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<IPlantGene>> entries);
}
```

### 2. 基因功能接口

一个基因类只需继承 `IPlantGene` 和下面对应的能力接口：

| 接口 | 作用与核心成员 |
| --- | --- |
| `IPlantGene` | 基础接口，提供 `int Complexity { get; }` |
| `IPlantAttributeGene` | 数值百分比加成：`float Percent(PlantAttribute attribute, int rank)`；`PlantAttribute` 包含 `Growth`、`Yield`、`Water`、`Sensitivity`、`Calories`、`SeedCopies`、`Taste` |
| `IPlantGrowthGene` | 直接倍率：`float GrowthSpeedMultiplier { get; }`、`float HarvestQuantityMultiplier { get; }` |
| `IPerennialPlantGene` | 标记该植物支持多年生留株继续结果 |
| `IPlantProduceGene` | 修改收割成品：`bool AppliesToSeedProduce { get; }`、`void ApplyToProduce(IGameItem product, int rank)` |
| `IEdiblePlantGene` | 继承自 `IPlantProduceGene`，作用于可食用收获物 |
| `IPlantGenomeComplexity` | 修改基因组复杂度：`int OffsetPerRank { get; }` |
| `IPlantWaterGene` | 为过滤植物绑定水化学反应：`Action<LiquidReaction> Bind(ChemicalCatalog catalog, int rank)` |
| `IPlantDurabilityGene` | 修改滤材/植株耐久倍率：`double DurabilityMultiplier { get; }` |
| `IPlantResilienceGene` | 修改污染敏感度倍率：`double ContaminantSensitivity { get; }` |
| `IPlantInfusionGene` & `IPlantPotencyGene` | 向制品注入化学物质：`ResourceId Substance { get; }`、`int Microlitres { get; }` 与浓度倍率 `double Multiplier { get; }` |

### 3. 基因组与 DNA 磁盘（`PlantGenome.cs`、`PlantDnaDisk.cs`）

```csharp
public interface IPlantGeneHost : ICreatureGeneHost, IItemOwnedComponent, IPlantTraits
{
    IReadOnlyList<(IPlantGene Gene, int Rank)> InitialTraits { get; }
    long Complexity { get; }
    int Heat { get; }
    int Revision { get; }
    void SetRank(IPlantGene gene, int rank);
    void SetHeat(int heat);
    void Inherit(IPlantTraits parent);
}

public sealed class PlantGenome : ItemComponent, IPlantGeneHost, IHarvestedPlantTraits, IItemStateComponent
{
    public PlantGenome(IReadOnlyDictionary<ResourceId, IPlantGene> catalog, IEnumerable<(IPlantGene Gene, int Rank)> initial);
    // 支持完整读写存档
}

public sealed class PlantGeneDefinition
{
    public PlantGeneDefinition(IReadOnlyDictionary<ResourceId, IPlantGene> catalog, params (IPlantGene Gene, int Rank)[] initial);
    public PlantGenome BindSeed(ItemBuilder builder, ChemicalCatalog chemicals, HydroponicCrop crop);
    public PlantGenome BindProduce(ItemBuilder builder);
}
```

- **DNA 编辑规则与磁盘**：`IGroupedPlantGene` 提供互斥组 `ConflictGroup`；`IPlantEditingRule` 控制 `PlantDiskColor`（`Neutral` / `Positive` / `Negative` / `Special` / `Chemical`）、最大等级 `MaxRank`、可否提取 `CanExtract` 及目标适用检查 `CanApply(IGameItem seed)`；`IPlantDnaDisk` 维护磁盘上的写入基因、等级与剩余使用次数 `Uses`。

---

## 三、水培机器与收获 API 参考（`ProbablyOverhaul.Machines`）

### 1. 水培机器定义与槽位（`HydroponicMachine.cs`）

```csharp
public sealed class HydroponicDefinition : MachineDefinition
{
    public const int BatterySlot = 0, WaterSlot = 1, SeedSlot = 2, ManualSlot = 92;
    public static readonly SlotGrid Output;  // (3, 9, 6)
    public static readonly SlotGrid Modules; // (57, 7, 5)

    public HydroponicDefinition(
        ResourceId id, ShapeGrid bodyShape, Chemical water, Chemical mineral,
        IReadOnlyList<Chemical> contaminants = null,
        int powerUse = 8, int processingSpeed = 8, int harvestQualityBonus = 0,
        Func<HydroponicCrop, int, int> harvestCount = null,
        Func<IGameItem, bool> acceptManual = null);

    public HandlerSlot<Func<IGameItem, bool>> AcceptManual { get; }
    public HandlerSlot<Func<HydroponicCrop, int, int>> HarvestCountHandler { get; }
}

public enum HydroponicNightResult
{
    NoSeed, NoPower, NoWater, OutputBlocked, Growing, Harvested, WaterDeclined, NoProgress
}

public interface IHydroponicMachine : IItemMachine
{
    bool HasGrowingSupplies { get; }
    HydroponicNightResult AdvanceNight();
    bool TryRemovePlant();
    int UnplacedItemCount { get; }
    bool TryTakeUnplacedItem(int index, out IGameItem item);
    int RestoreUnplacedItems();
}
```

### 2. 水培种子、模块与收获上下文（`HydroponicSeed.cs`）

- **`IItemHydroponicSeed` / `ItemHydroponicSeed`**：维护当前 `Progress`、`TargetProgress`、`HealthPoints`、`HealthPercent` 与 `IsEstablished`（多年生是否已过首次生长期），通过 `Grow(progress, healthPoints)` 和 `Refruit()` 推进阶段。
- **水培模块与水处理**：
  - `IHydroponicModule`（`int EfficiencyPercent { get; }`）
  - `IHydroponicPerformanceModule`（`int PerformancePercent { get; }`）
  - `IHydroreedFilterModule`（`int FilterYield { get; }`）
  - `IPlantWaterTreatment`（`void Treat(LiquidReaction sample)`）
  - `IGrowingPlantCategoryTreatment`（`ItemCategoryDefinition RemoveFrom(IGameItem seed)`）
- **过夜计算顺序**：先校验电源与液槽条件，不足时返回 `NoPower` / `NoWater` / `WaterDeclined` 且不扣资源；满足后推进生长并在收割时传入 `HydroponicHarvestContext`（含 `Traits`、`HealthPercent`、`IsEstablished`、`QualityBonus` 与激活模块列表），超出输出托盘上限的物品保存在机器的 `Unplaced` 缓存等待 `TryTakeUnplacedItem` 或 `RestoreUnplacedItems` 取出。
