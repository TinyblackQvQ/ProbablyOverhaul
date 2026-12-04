using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

public readonly struct PrintMaterial
{
    public ResourceId Item { get; }
    private readonly I18n.TextRef name;
    internal string DisplayName => name?.Value ?? Item.Id;
    public int Count { get; }
    public PrintMaterial(ResourceId item, int count, I18n.TextRef name = null)
    {
        if (item.Kind != "item" || count <= 0) throw new ArgumentException("Invalid print material.");
        Item = item; Count = count; this.name = name;
    }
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
    public ResourceId Product { get; }
    public int Count { get; }
    /// <summary>Batch bonus from inputs. The printer adds current module quality on completion.</summary>
    public int Quality { get; }
    public PrintBatch(ResourceId product, int count, int quality = 0)
    {
        if (product.Kind != "item" || count <= 0) throw new ArgumentException("Invalid print batch.");
        Product = product; Count = count; Quality = quality;
    }
}

public interface IPrintedProduct : IItemComponent { void FinishPrint(int quality); }

internal enum PrintKind { Standard, Melee, Frame, Parts }

internal sealed class StockPrintProgram : IPrintProgram, ISharableComponent, IItemInfoProvider
{
    private readonly I18n.TextRef workTitle, materialTitle, modulesTitle, metalText, cncText;
    private readonly string workText;
    private sealed class MaterialLine
    {
        public string Name { get; }
        public string Text { get; }
        public MaterialLine(string name, int count) { Name = name; Text = $"{count} × {name}"; }
    }
    private readonly MaterialLine[] materialRows;
    private readonly ResourceId product;
    private readonly int count;
    private readonly bool metal, cnc;
    private readonly PrintKind kind;
    public int Work { get; }
    public IReadOnlyList<PrintMaterial> Materials { get; }
    internal StockPrintProgram(ResourceId product, int count, int work, PrintKind kind, bool metal,
        Func<string, string, I18n.TextRef> text, params PrintMaterial[] materials)
    {
        this.product = product; this.count = count; Work = work; this.kind = kind;
        this.metal = metal; cnc = kind == PrintKind.Frame || kind == PrintKind.Parts;
        Materials = Array.AsReadOnly(materials);
        workTitle = text("work_label", "Required work");
        materialTitle = text("material_label", "Material");
        modulesTitle = text("modules_label", "Modules");
        if (metal) metalText = text("metal", "Metal printing");
        if (cnc) cncText = text("cnc", "Computer Numerical Control");
        workText = work.ToString();
        materialRows = new MaterialLine[materials.Length];
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(workText, workTitle.Value));
        for (int i = 0; i < Materials.Count; i++)
        {
            var material = Materials[i];
            string name = material.DisplayName;
            var row = materialRows[i];
            if (row?.Name != name) materialRows[i] = row = new MaterialLine(name, material.Count);
            output.Add(new ItemInfoEntry(row.Text, materialTitle.Value));
        }
        if (metal) output.Add(new ItemInfoEntry(metalText.Value, modulesTitle.Value));
        if (cnc) output.Add(new ItemInfoEntry(cncText.Value, modulesTitle.Value));
    }
    public bool AcceptsModules(IReadOnlyList<IPrinterModule> modules)
    {
        bool hasMetal = false, hasCnc = false;
        foreach (var module in modules) { hasMetal |= module.Metal; hasCnc |= module.Cnc; }
        return (!metal || hasMetal) && (!cnc || hasCnc);
    }
    private static readonly int[] metalQuality = { -30, -20, 0, 20, 30, 100 };
    private static readonly int[] metalYield = { 2, 3, 3, 4, 4, 5 };
    public PrintBatch MakeBatch(IReadOnlyList<IGameItem> inputs, IReadOnlyList<IPrinterModule> modules)
    {
        long bonus = 0;
        foreach (var module in modules) bonus += module.ExtraMeleeOutputs;
        int quantity = count, ingots = 0;
        long ingotBonus = 0;
        foreach (var input in inputs)
            if (input.TryGet<IMetalMaterial>(out var ingot))
            {
                if (kind == PrintKind.Parts && ingots == 0) quantity = metalYield[(int)ingot.Purity];
                ingots++; ingotBonus += metalQuality[(int)ingot.Purity];
            }
        if (kind == PrintKind.Melee) quantity = checked((int)(quantity + bonus));
        int materialQuality = kind is PrintKind.Melee or PrintKind.Frame ? (int)(ingotBonus / Math.Max(1, ingots)) : 0;
        return new PrintBatch(product, quantity, materialQuality);
    }
}
