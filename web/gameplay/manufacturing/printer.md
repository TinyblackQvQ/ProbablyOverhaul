# 工业制造：3D 打印机与打印程序

3D 打印机根据插入槽位的打印程序（`IPrintProgram`）、投入的材料与安装的打印模块（`IPrinterModule`），计算打印工时、批次数（`PrintBatch`）与成品质量。

---

## 一、基本用法

### 1. 写一个自定义打印程序组件（`IPrintProgram`）

把实现 `IPrintProgram` 的组件挂到新的芯片或蓝图物品上，并把产物挂上 `IPrintedProduct` 来接收最终成色质量：

```csharp
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

public sealed class WrenchPrintProgram : ItemComponent, IPrintProgram
{
    private static readonly PrintMaterial[] Needed =
    {
        new(new ResourceId("ps", "item", "metal_ingot"), count: 1)
    };

    public int Work => 120;
    public IReadOnlyList<PrintMaterial> Materials => Needed;

    public bool AcceptsModules(IReadOnlyList<IPrinterModule> modules) => true;

    public PrintBatch MakeBatch(IReadOnlyList<IGameItem> inputs, IReadOnlyList<IPrinterModule> modules)
    {
        int qualityBonus = 0;
        foreach (var mod in modules) qualityBonus += mod.QualityPercent;

        // 也可读取 inputs 中金属锭的 IMetalMaterial.Purity 来增加 qualityBonus
        return new PrintBatch(
            product: new ResourceId("myfirstmod", "item", "wrench"),
            count: 1,
            quality: qualityBonus
        );
    }
}
```

---

## 二、核心 API 参考（`ProbablyOverhaul.Manufacturing`）

### 1. 槽位划分（`src/gameplay/manufacturing/Printer.cs`）

```csharp
public static class PrinterSlots
{
    public const int Battery = 0, Chip = 1, Manual = 136;
    public static readonly SlotGrid Input;   // (2, 9, 6)
    public static readonly SlotGrid Output;  // (56, 9, 5)
    public static readonly SlotGrid Modules; // (101, 7, 5)
}

public interface IPrintJob : IItemComponent
{
    int WorkRemaining { get; }
    int ProductsRemaining { get; }
    ResourceId? Product { get; }
}
```

- 面板或外部提示组件可以直接通过 `printerItem.TryGet<IPrintJob>(out var job)` 读取当前加工任务还剩多少进度与数量。

### 2. 材料、模块、批次与成品接口（`src/gameplay/manufacturing/PrintProgram.cs`）

```csharp
public readonly struct PrintMaterial
{
    public PrintMaterial(ResourceId item, int count, I18n.TextRef name = null);
    public ResourceId Item { get; }
    public int Count { get; }
}

public interface IPrinterModule : IItemComponent
{
    bool Metal { get; }
    bool Cnc { get; }
    int ExtraMeleeOutputs { get; }
    int SpeedPercent { get; }
    int EfficiencyPercent { get; }
    int QualityPercent { get; }
}

public interface IPrintProgram : IItemComponent
{
    int Work { get; }
    IReadOnlyList<PrintMaterial> Materials { get; }
    bool AcceptsModules(IReadOnlyList<IPrinterModule> modules);
    PrintBatch MakeBatch(IReadOnlyList<IGameItem> inputs, IReadOnlyList<IPrinterModule> modules);
}

public readonly struct PrintBatch
{
    public PrintBatch(ResourceId product, int count, int quality = 0);
    public ResourceId Product { get; }
    public int Count { get; }
    public int Quality { get; }
}

public interface IPrintedProduct : IItemComponent
{
    void FinishPrint(int quality);
}
```

- **模块控制**：`AcceptsModules` 返回 `false` 时，打印程序会拒绝在当前模块组合下启动（例如必须装入金属打印模块 `mod.Metal` 或 CNC 模块 `mod.Cnc`）；
- **多格模块计数**：打印机按**独立模块实例**汇总 `SpeedPercent` / `EfficiencyPercent` / `QualityPercent`，不会把一个占多格的大模块重复计算多次。
