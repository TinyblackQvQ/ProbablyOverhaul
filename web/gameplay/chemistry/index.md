# 化学系统：物质、容器与化学反应

化学系统由 **物质目录（`ChemicalCatalog`）**、**化学反应配方与调度器（`ChemicalRecipe` / `ChemicalScheduler`）**、**液体容器与倾倒（`LiquidContainer` / `LiquidTransfer`）** 以及 **温度与热交换（`IItemTemperature`）** 组成。

---

## 一、基本用法

### 1. 注册一种新化学物质和一条反应配方

```csharp
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

var herbExtractId = new ResourceId("myfirstmod", "chemical", "herb_extract");
var potionId = new ResourceId("myfirstmod", "chemical", "calm_potion");
Chemical herbExtract = null;
Chemical calmPotion = null;

// 1. 在 BuiltInFlows.Chemicals 注册物质属性（沸点/冰点/分解温度/密度/比热）
plan.OnRegister(BuiltInFlows.Chemicals, writer =>
{
    herbExtract = writer.RegisterChemical(herbExtractId, boilingPoint: 105, freezingPoint: -5);
    herbExtract.SetLiquidColor(rgb: 0x3b8c52, weight: 2);
    herbExtract.SetScannerEffects(euphoria: 0, toxicity: 0.1);

    calmPotion = writer.RegisterChemical(potionId, boilingPoint: 110, freezingPoint: -2);
    calmPotion.SetLiquidColor(rgb: 0x5ca4e6, weight: 3);
    calmPotion.SetScannerEffects(euphoria: 1.5, toxicity: 0);
});

// 2. 在 BuiltInFlows.ChemicalRecipes 注册反应配方
plan.OnRegister(BuiltInFlows.ChemicalRecipes, recipes =>
{
    var water = recipes.Chemicals.Get(new ResourceId("ps", "chemical", "water"));

    // 方式 A：使用 ReactionFormula（按定量输入转成定量输出）
    var formula = new ReactionFormula(
        inputs: new[] { new ChemicalAmount(herbExtract, 2), new ChemicalAmount(water, 1) },
        outputs: new[] { new ChemicalAmount(calmPotion, 3) },
        maximumBatchesPerRound: 5,
        energyMillijoulesPerBatch: 0);

    recipes.RegisterChemicalRecipe(
        id: "make_calm_potion",
        order: 100,
        formula: formula,
        entryTemperature: new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 60));
});
```

也可以传入自定义计算委托 `Action<LiquidReaction> calculateNext` 取代 `ReactionFormula`，在回调里直接读写 `reaction.Temperature` 与各种物质含量。

### 2. 注册一个带液槽的新容器物品（`LiquidContainer`）

```csharp
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;

// 在 Items 流程构造容器物品时同时拿到 context.Chemistry
var bottleDef = new ItemDefinition(new ResourceId("myfirstmod", "item", "flask"), ShapeGrid.SingleCell, builder =>
{
    var cap = new LiquidCapacity(microlitres: 500_000); // 500 mL
    builder.Add<ILiquidCapacity>(cap);
    builder.Add<ILiquidContainer>(new LiquidContainer(items.Chemistry, maximumVolume: cap.Microlitres));
});
```

---

## 二、核心 API 参考

### 1. 物质注册与属性（`ChemicalWriters.cs` & `Chemical.cs`）

```csharp
// ProbablyOverhaul.Content
public sealed class ChemicalWriter : ContentContext
{
    public Chemical RegisterChemical(string id, double? boilingPoint = null, double? freezingPoint = null,
        double? decompositionTemperature = null, double density = 1, double specificHeatCapacity = 1);
    public Chemical RegisterChemical(ResourceId id, double? boilingPoint = null, double? freezingPoint = null,
        double? decompositionTemperature = null, double density = 1, double specificHeatCapacity = 1);
}

// ProbablyOverhaul.Chemistry
public sealed class Chemical
{
    public ResourceId Id { get; }
    public double Euphoria { get; }
    public double Toxicity { get; }
    public int ColorRgb { get; }
    public int ColorWeight { get; }
    public double? BoilingPoint { get; set; }
    public double? FreezingPoint { get; set; }
    public double? DecompositionTemperature { get; set; }
    public double Density { get; set; }
    public double SpecificHeatCapacity { get; set; }

    public void SetScannerEffects(double euphoria, double toxicity);
    public void SetLiquidColor(int rgb, int weight = 1);
}

public sealed class ChemicalCatalog
{
    public int Count { get; }
    public bool IsReady { get; }
    public bool TryGet(ResourceId id, out Chemical chemical);
    public Chemical Get(ResourceId id);
}
```

### 2. 反应配方与调度器（`ChemicalScheduler.cs`、`ReactionFormula.cs`）

```csharp
public enum NumberRelation { Less, LessOrEqual, Equal, MoreOrEqual, More }

public readonly struct ChemicalRecipeEntryTemperature
{
    public NumberRelation Relation { get; }
    public double Condition { get; }
    public ChemicalRecipeEntryTemperature(NumberRelation relation, double condition);
    public bool CheckValid(double temperature);
}

public sealed class LiquidReaction
{
    public GameLiquid Contents { get; }
    public long Volume { get; }
    public long EnergyMillijoules { get; }
    public double Temperature { get; set; }
    public int GetAmount(Chemical chemical);
    public void SetAmount(Chemical chemical, int amount);
    public bool AddAmount(Chemical chemical, long delta);
    public bool TryConsume(Chemical chemical, int amount);
    public bool AddEnergyMillijoules(long delta);
    public bool TryConvert(Chemical input, int consumed, Chemical output, int produced);
}

public sealed class ChemicalRecipe
{
    public ResourceId Id { get; }
    public int Order { get; set; }
    public IReadOnlyList<Chemical> EntryComponents { get; }
    public Action<LiquidReaction> Handler { get; internal set; }
    public ChemicalRecipeEntryTemperature? EntryTemperature { get; set; }
    public ChemicalRecipe(ResourceId id, int order, Chemical[] entryComponents,
        Action<LiquidReaction> calculateNext, ChemicalRecipeEntryTemperature? entryTemperature = null);
}

public sealed class ChemicalScheduler
{
    public ChemicalCatalog Catalog { get; }
    public double Speed { get; set; }
    public double BaseDuration { get; set; }
    public int MaximumRoundsPerUpdate { get; set; }
    public double ReactionInterval { get; }
    public bool Remove(ResourceId id);
    public bool TryGetRecipe(ResourceId id, out ChemicalRecipe recipe);
    public ChemicalRecipe GetRecipe(ResourceId id);
}
```

- 注册期可用 `writer.ReplaceMain(recipe.Handler, newHandler)` 替换反应算式。用 `writer.Edit(recipe.Handler).RegBefore(...)` 或 `RegAfter(...)` 为同一算式添加钩子。
- 调整 `ChemicalScheduler.Speed`、`BaseDuration` 与 `MaximumRoundsPerUpdate` 可以整体调节反应节拍和追赶上限，默认按原配置运行。

### 3. 液体容器、倾倒、温度与成品工具（`LiquidContainer.cs`、`LiquidTransfer.cs`、`ItemTemperature.cs`）

```csharp
public interface ILiquidCapacity : IItemComponent { int Microlitres { get; } }
public interface ILiquidLabel : IItemComponent { string DisplayName { get; } }

public interface ILiquidContainer : IItemComponent
{
    IItemLiquid Contents { get; }
    event Action<ILiquidContainer> Changed;
    bool SetContents(IItemLiquid contents, Func<bool> commitCost = null);
}

public interface ILiquidPourPolicy : IItemComponent
{
    bool AcceptsPour { get; }
    bool RequiresWholePour { get; }
}

public static class LiquidTransfer
{
    public static int Pour(IGameItem source, IGameItem target, int maximumMicrolitres = int.MaxValue);
}

public interface ILiquidPourTarget : IItemDropTarget { }

// 温度接口（ProbablyOverhaul.Items）
public interface IItemTemperature : IItemComponent
{
    double Temperature { get; }
    bool HasThermalMass { get; }
    double AmbientRetentionPerSecond { get; }
    bool SetTemperature(double celsius);
}

public interface IEnvironmentTemperature : IComponent
{
    TemperatureConditions? AtSlot(int originIndex);
}
```

- 温度组件可同时实现 `IItemTemperature` 和 `IThermalExchangeBody`。热源给出毫焦预算时，系统调用 `ExchangeHeat(target, heatMillijoules)`；组件根据自身热容与相变规则更新温度。普通环境温差使用 `ExchangeTo`。
- **干料混溶与加热板**：可溶原料实现 `IBlendableIngredient`（`IComposableMatter Composition { get; }`）；加热设备实现 `IHeatingPlate`（`HeatingMode`：`Off`/`Low`/`High`、`Target`、`SetMode`、`SetTarget`）。
- **成品成型机（`ChemicalFinisher` / `FinishingRecipe`）**：可通过 `FinishingRecipe.Definitions`（`ps::flow/chemical_finishing`）注册或扩展成型配方。`IChemicalFinisher` 继承 `IChemicalExportMachine`（公开机器默认损耗率 `Loss` 与默认策略 `ApplyMachineLoss(LiquidReaction)`）；配方可通过可选 `ApplyExportMachineLoss(LiquidReaction, IGameItem)` 回调覆写单方损耗（`null` 时回退机器默认政策），或通过 `PrepareBatch(FinishingContext)` 返回纯计算蓝图 `FinishingBatch`（支持自定义准入拒绝文本 `Decline(...)`、多产物占格预览 `FinishingOutput[]` 与仅在真实扣除并入盘成功后执行一次的 `OnCommit`）。`IChemicalFinisher` 另公开 `AutoMatch()`、`Select(id)`、`TryFinish()`、`TryFinishBatch(maxCount)` 与 `FinishingPreview`。

---

子板块：[净水（含瓶子打印机）](/gameplay/chemistry/purifier)
