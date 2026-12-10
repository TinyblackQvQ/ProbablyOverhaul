# 农牧业：动物线（动物基因、RAS 与养殖）

动物线包含三套配套机制：**动物基因（`AgricultureFlows.AnimalGenes`）**、**循环水养殖（RAS / `FishSpeciesDefinition`）**，以及**鼠笼、饲料混合、自动投喂与自动屠宰设备**。

---

## 一、快速上手

### 1. 注册动物基因与基因组（`IAnimalGene` / `AnimalGenome`）

```csharp
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

var geneId = new ResourceId("myfirstmod", "animal_gene", "growth_rate");

plan.OnRegister(AgricultureFlows.AnimalGenes, genes =>
{
    genes.Register(new AnimalGene(geneId, baseValue: 1.0f));
});

// 给动物物品挂上 Genome 并查询实时表达值：
// if (animal.TryGet<IAnimalGeneHost>(out var host) && host.TryGetTrait(geneId, out var trait))
// {
//     float finalValue = trait.Value;
// }
```

### 2. 自定义一种水产物种（`FishSpeciesDefinition`）

```csharp
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Resources;

plan.OnRegister(AgricultureFlows.FishSpecies, species => species.Register(new FishSpeciesDefinition(
    fish: new ResourceId("myfirstmod", "item", "silver_carp"),
    roe: new ResourceId("myfirstmod", "item", "carp_roe"),
    fry: new ResourceId("myfirstmod", "item", "carp_fry"),
    days: new[] { 0, 1, 3, 6, 10, 15 },      // 各生长阶段天数
    weights: new[] { 0, 0, 10, 80, 150, 250 },
    water: new[] { 50, 50, 100, 200, 300, 450 }
)
{
    Diet = FishDiet.Herbivore,
    Waste = 0.4f,
    BreedChance = 20,
    MaxHealth = 100f,
    FishShapes = System.Array.ConvertAll(new[] { 1, 1, 1, 2, 2, 3 }, width => ProbablyOverhaul.Items.ShapeGrid.Rectangle(width, 1))
})));
```

在物品注册流从 `writer.Results.Get(AgricultureFlows.FishSpecies)` 取回这条物种定义。分别调用 `FishItems.Define(species, form, category)` 创建并注册成鱼、鱼卵和鱼苗物品。创建实例和产物分别调用物种定义的 `CreateStock` 和 `CreateHarvest`。

### 3. 修改 RAS 特定槽位的放入条件（`RasContentExtensions`）

如果只想改变原版 RAS 的“滤芯格”或“养殖格”接受哪些物品：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Items;

plan.OnPostRegister(BuiltInFlows.Items, context =>
{
    var ras = context.Items.Get<RasDefinition>(RasRules.RasId);
    context.Edit(ras.GetInputHandler(RasSlotRole.Filter)).RegAfter((ref FunctionCall<IGameItem, bool> call) =>
        call.Result |= call.Arguments.Definition.Id.Equals(myCustomFilterId));
});
```

---

## 二、动物基因与体型 API（`ProbablyOverhaul.Agriculture`）

```csharp
public interface IAnimalGene : ICreatureGene { }

public interface IQuantitativeAnimalGene : IAnimalGene
{
    float BaseValue { get; }
}

public sealed class AnimalGene : IQuantitativeAnimalGene
{
    public AnimalGene(ResourceId id, float baseValue);
    public ResourceId Id { get; }
    public float BaseValue { get; }
}

public sealed class AnimalTrait : AnimalAlleles
{
    public float BaseValue { get; }
    public float Bonus { get; set; }
    public float BonusPercent { get; set; }
    public float Expressed { get; }
    public float Value { get; }
}

public interface IAnimalGeneHost : ICreatureGeneHost
{
    bool TryGetTrait(ResourceId id, out AnimalTrait trait);
}

public sealed class AnimalGenome : IAnimalGeneHost, IItemStateComponent
{
    public AnimalGenome(IReadOnlyList<IQuantitativeAnimalGene> genes);
    public bool TryGetTrait(ResourceId id, out AnimalTrait trait);
}
```

- **`IAnimalGrowthShape`**（继承自 `IItemShape`）：`int Stage { get; }`、`ShapeGrid PreviewStage(int stage)`、`void CommitStage(int stage)`。当动物或鱼类在成长阶段改变占格大小时，围栏会通过此接口先预检是否放得下新占格再提交变形。

---

## 三、循环水养殖 RAS API 参考（`ProbablyOverhaul.Machines` & `ProbablyOverhaul.Agriculture`）

### 1. 水产接口与组件（`FishStock.cs`）

| 类型 / 接口 | 职责与主要成员 |
| --- | --- |
| `IAquaticStock` | 基本水产状态：`Form` (`Roe`/`Fry`/`Fish`)、`Dead`、`GeneratedPower`、`WaterLoad` (`WasteMl`, `RemediationMl`, `WaterDemandMl`)、`OnPowerLoss()`、`ApplyWaterConditions(waterRatio, wastePercent, powered)` |
| `IAquaticHarvestTraits` | 实现当前的 `IHarvestableStock` 时可提供 `PelletProof`，鱼的详情据此显示饲料特性和肉品等级。 |
| `IAquaticGrowth` | 生长进食与迁移：`Grow(...)`、`Feed(tank, dispenser, gain)`、`Move(tank)` |
| `IAquaticYoung` | 幼体出生初始化：`InitializeYoung(count, hunger, grown, eaten, pelletKcal)` |
| `IAquaticReproduction` | 受精与产卵：`Fertilized`、`CanFertilize(species)`、`TryLayEggs(tank, factory)` |
| `IAquaticPrey` | 作为猎物/肉料提供重量与热值：`WeightGrams`、`DrawCarcass(requested)`、`Consume()` |
| `FishStock` | 默认完整水产组件实现，同时持有 `FishState`（`Age`, `Count`, `Female`, `Fertilized`, `Health`, `Hunger`, `GrowthProgress` 等）并负责存档 |

鱼类向所属围栏查询 `IAquaticHabitat`。栖息地需要展示供电、水量或污染状况时可实现 `IAquaticHabitatConditions`。外部 `IRasMachine` 可通过 `IRasTankCycle.ProcessTank(execute)` 提供同一套养殖周期的预检与执行；默认水处理直接使用公开的养殖机槽位及当前定义的净化规则。

养殖机每晚读取当前 `IAquaticStock` 的 `UsesStandardRemediation`。活体默认将 `WaterLoad.RemediationMl` 计入普通净化。需要单独处理水质的实现可令它返回 `false`，并在 `TreatWater(sample, convert, powered, tankCapacityMicrolitres)` 中操作本轮水样。两种方式可以并用。各活体的回调在普通净化之后、过滤器之前执行，`convert` 返回实际转换量。使用内建 `FishStock` 的物种继续通过 `FishSpeciesDefinition.TankTreatHandler` 定制处理。

### 2. RAS 机器与槽位（`RasMachine.cs` & `RasRules.cs`）

```csharp
public enum RasSlotRole { Battery, WaterTank, Filter, Dispenser, Butcher, Tank }

public sealed class RasSlotsDefinition
{
    public RasSlotsDefinition(int filterCount, int width, int height);
    public int FilterCount { get; }
    public SlotGrid Tank { get; }
    public int DispenserIndex { get; }
    public int ButcherIndex { get; }
    public int Index(RasSlotRole role, int x = 0, int y = 0);
    public RasSlotRole Locate(int index, out int x, out int y);
}

public interface IRasMachine : IItemMachine
{
    bool HasStock { get; }
    RasSlotsDefinition SlotsDefinition { get; }
    int WidthUpgrades { get; }
    int HeightUpgrades { get; }
    int PowerUpgrades { get; }
    int PowerUse { get; }
    bool TryApplySlotsDefinition(RasSlotsDefinition definition);
    bool TrySetUpgradeLevels(int width, int height, int power, long additionalValue = 0);
}
```

- `RasDefinition` 提供 `TankBaseWidth`/`Height`、`MaxWidthUpgrades`/`HeightUpgrades`/`PowerUpgrades`、`BasePowerUse` 与 `GetInputHandler(RasSlotRole)`。
- `RasMachine` 实现 `IItemDropTarget`（`OnDropItem`），直接在主界面接收升级材料和往水槽里倒水的容器。

---

## 四、鼠笼、喂食与屠宰设备 API（`ProbablyOverhaul.Agriculture`）

### 1. 通用围栏与投喂协议（`AnimalEnclosure.cs`）

```csharp
public readonly struct AnimalEnclosure
{
    public AnimalEnclosure(SlotStorage storage, SlotGrid grid);
    public SlotGrid Grid { get; }
    public List<IGameItem> Residents();
    public bool TryPlace(IGameItem item);
    public static AnimalEnclosure Of(IGameItem item);
}

public interface IFeedDispenser : IItemComponent
{
    float TargetRatio { get; }
    int StoredCalories { get; }
    int CapacityCalories { get; }
    FeedPortion Draw(int requested, bool allowMeat, bool allowPlants, bool allowFishFeed, ResourceId? consumer = null);
}
```

在 `AgricultureFlows.EnclosureMovement` 自身的 Post 回调中，可直接用 `writer.Edit(AgricultureFlows.EnclosureGrowOrMove)`。在后续物品注册阶段用 `writer.Edit(writer.Results.Get(AgricultureFlows.EnclosureMovement))` 取得本次注册的处理器，再调用 `RegBefore` 或 `RegAfter`。动物移动时会调用创建该物品的注册实例所提供的规则。旧入口 `AgricultureFlows.EnclosureGrowOrMove` 在注册回调中返回本次注册的处理器，可在 `ReplaceMain` 前保存其 `Value` 用于调用原逻辑。

### 2. 鼠笼与配套机械

- **`RatCageDefinition` / `RatCage`**（`husbandry/RatCage.cs`）：`FeederSlot = 0`、`ButcherSlot = 1`，实现 `IRatCage`（`Health`、`MaxHealth`、`EscapeChance`、`Expand()`、`Repair()`）与 `IItemDropTarget`（直接拖金属锭扩容、拖废金属修理）。
- **`IFeedBlender`**（`husbandry/FeedBlender.cs`）：`Intake`（`AnimalEnclosure`）、`AutoBlend`、`SetAutoBlend(bool)`、`Blend()`、`EmptyStoredFeed()`。
- **`LivestockFeedDispenser`**（`husbandry/LivestockFeedDispenser.cs`）：默认容量 `40_000`，实现 `IFeedTarget`（`TargetPercent`、`SetTarget(int)`）、`IFeedDispenser`、`IFeedReceiver`（`TryStoreCuts`）与 `IItemInfoProvider`。
- **`IAutoButcher`**（`husbandry/AutoButcher.cs`）：`Tray`、`CopySettings()`、`ApplySettings(ButcherSettings)`、`SettingsChanged`、`Run()`、`TryDrop(IGameItem)`、`ButcherContents()`。
- **插座与记录接口**（`HusbandryEquipment.cs`）：`IButcherSocket`、`IInstalledFeedReceiver`、`IAnimalHarvestLedger`（`RecordAnimalButchered()`）。
