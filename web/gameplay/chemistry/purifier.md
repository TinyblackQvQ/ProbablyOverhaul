# 化学系统子板块：净水（含瓶子打印机）

净水设备负责从液体里按颗粒尺寸筛选并清除污染物（`PurifierContaminant`），在预检电量与容量有效后扣电产出纯净水。本节同时包含制造空容器的**瓶子打印机**公共接口。

---

## 一、基本用法

### 1. 替换现有净水器的单轮净化上限规则

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;

plan.OnPostRegister(BuiltInFlows.Items, context =>
{
    if (context.Items.TryGet<PurifierDefinition>(PurifierRules.PurifierId, out var purifier))
    {
        context.ReplaceHandler(purifier, purifier.TreatmentLimitsHandler, input =>
        {
            // 根据当前 PurityBasisPoints、PerformanceBonus、QualityBonus 计算新的预算与纯度上限
            long budget = 1_000_000 + input.PerformanceBonus * 50_000;
            int maxPurityBp = 9950; // 99.50%
            return new PurifierCycleLimits(budget, maxPurityBp);
        });
    }
});
```

### 2. 在原有瓶子打印机界面输出区追加内容

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

plan.OnPostRegister(BuiltInFlows.Items, items =>
{
    var id = new ResourceId("ps", "item", "bottle_printer");
    if (items.Items.GetShared<IItemWindow>(id) is BottlePrinterWindowBuilder printer)
    {
        items.SetWindowBuilder(id, printer.WithOutputContent(controls =>
            WindowUI.Column(2,
                printer.OutputContent(controls),
                WindowUI.Text($"当前机器：{controls.Item.DisplayName}")
            ).WithStyle(new WindowStyle(padding: 2))));
    }
});
```

---

## 二、净水核心 API 参考（`ProbablyOverhaul.Machines`）

### 1. 机器定义与接口（`PurifierMachine.cs`）

```csharp
public interface IPurifierModule : IItemComponent
{
    int PerformanceBonus { get; }
    int QualityBonus { get; }
}

public sealed class PurifierDefinition : MachineDefinition
{
    public const int BatteryIndex = 0;
    public const int ContainerIndex = 1;
    public const int NoteIndex = 37;
    public static readonly SlotGrid ModuleGrid; // (2, 7, 5)

    public int PowerUse { get; }
    public HandlerSlot<Func<PurifierCycleInput, PurifierCycleLimits>> TreatmentLimitsHandler { get; }
    public HandlerSlot<Func<IGameItem, bool>> NoteInputHandler { get; }

    public PurifierDefinition(
        ResourceId id, ShapeGrid shape, Chemical water,
        IEnumerable<PurifierContaminant> contaminants,
        Func<PurifierCycleInput, PurifierCycleLimits> treatmentLimits,
        Func<IGameItem, bool> acceptsNote = null,
        int powerUse = 4);
}

public interface IPurifierMachine : IItemMachine
{
    int LastRemovedMicroliters { get; }
    int UnplacedItemCount { get; }
    int RunNightlyCycle();
    bool TryTakeUnplacedItem(int index, out IGameItem item);
}
```

### 2. 污染物与限制参数（`PurifierTreatment.cs` & `PurifierRules.cs`）

```csharp
public readonly struct PurifierContaminant
{
    public Chemical Chemical { get; }
    public int ParticleSize { get; }
    public bool RemoveLast { get; }
    public PurifierContaminant(Chemical chemical, int particleSize, bool removeLast = false);
}

public readonly struct PurifierCycleLimits
{
    public long BudgetMicroliters { get; }
    public int MaximumPurityBasisPoints { get; }
    public PurifierCycleLimits(long budgetMicroliters, int maximumPurityBasisPoints);
}

public readonly struct PurifierCycleInput
{
    public long VolumeMicroliters { get; }
    public int WaterMicroliters { get; }
    public int PurityBasisPoints { get; }
    public long PerformanceBonus { get; }
    public long QualityBonus { get; }
}
```

- **`PurifierRules`**：暴露 `PurifierRules.PurifierId`（`ps::item/water_purifier`）、`AcceptPurifierNote` 与 `GetPurifierLimits`。
- `PurifierMachine` 在每轮执行前会通过 `CheckProcess` 确认电池槽有足够电量（空电池会拒绝启动且不会扣电），仅在产生有效去除量时才扣除 `PowerUse`。

---

## 三、瓶子打印机 API 参考（`ProbablyOverhaul.Manufacturing`）

### `BottlePrinter.cs` & `BottlePrinterWindowBuilder.cs`

```csharp
public enum BottleSize { Small, Normal, Large }

public interface IBottlePrinter : IItemComponent
{
    int Upgrades { get; }
    bool Print(BottleSize size);
    bool TryExpand(IGameItem material);
}

public sealed class BottlePrinterWindowBuilder : IItemWindow, ISharableComponent
{
    public MachineSectionBuilder OutputContent { get; }
    public BottlePrinterWindowBuilder();
    public BottlePrinterWindowBuilder WithOutputContent(MachineSectionBuilder output);
    public ItemWindowContent Build(IGameItem item);
}
```

- 升级与打印状态均由机器组件自身管理；外部界面组件可以通过 `ownerItem.TryGet<IBottlePrinter>(out var bp)` 读取升级等级或直接触发打印指定容积瓶子。
