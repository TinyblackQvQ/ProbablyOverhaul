using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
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

public readonly struct PrintMaterialSpec
{
    public ResourceId ItemId { get; }
    public int Count { get; }

    public PrintMaterialSpec(ResourceId itemId, int count)
    {
        if (itemId.Kind != "item" || count <= 0) throw new ArgumentException("Invalid print material.");
        ItemId = itemId;
        Count = count;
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

public enum PrintKind { Standard, Melee, Frame, Parts }

public readonly struct PrintProgramModuleCheck
{
    public PrintProgramDefinition Program { get; }
    public IReadOnlyList<IPrinterModule> Modules { get; }
    public bool AcceptedByDefault { get; }

    public PrintProgramModuleCheck(PrintProgramDefinition program, IReadOnlyList<IPrinterModule> modules, bool acceptedByDefault)
    {
        Program = program;
        Modules = modules;
        AcceptedByDefault = acceptedByDefault;
    }
}

public readonly struct PrintProgramBatchContext
{
    public PrintProgramDefinition Program { get; }
    public IReadOnlyList<IGameItem> Inputs { get; }
    public IReadOnlyList<IPrinterModule> Modules { get; }
    public PrintBatch DefaultBatch { get; }

    public PrintProgramBatchContext(PrintProgramDefinition program, IReadOnlyList<IGameItem> inputs,
        IReadOnlyList<IPrinterModule> modules, PrintBatch defaultBatch)
    {
        Program = program;
        Inputs = inputs;
        Modules = modules;
        DefaultBatch = defaultBatch;
    }
}

public sealed class PrintProgramDefinition : FunctionDefinition
{
    private static readonly int[] DefaultMetalQuality = { -30, -20, 0, 20, 30, 100 };
    private static readonly int[] DefaultMetalYield = { 2, 3, 3, 4, 4, 5 };

    public ResourceId Target { get; set; }
    public ResourceId ChipItemId { get; set; }
    public string ChipName { get; set; }
    public int Count { get; set; }
    public int Price { get; set; }
    public int Work { get; set; }
    public string Sprite { get; set; }
    public PrintKind Kind { get; set; }
    public bool RequiresMetal { get; set; }
    public bool RequiresCnc => Kind == PrintKind.Frame || Kind == PrintKind.Parts;
    public bool AttachesShabbyCondition { get; set; }
    public List<PrintMaterialSpec> Materials { get; }
    public int[] MetalQualityBonuses { get; }
    public int[] MetalYieldCounts { get; }
    public HandlerSlot<Func<PrintProgramModuleCheck, bool>> AcceptsModulesHandler { get; }
    public HandlerSlot<Func<PrintProgramBatchContext, PrintBatch>> MakeBatchHandler { get; }

    public PrintProgramDefinition(ResourceId id, ResourceId target, ResourceId chipItemId, string chipName,
        int count, int price, int work, string sprite, PrintKind kind, bool requiresMetal,
        params PrintMaterialSpec[] materials) : base(id)
    {
        Target = target;
        ChipItemId = chipItemId;
        ChipName = chipName;
        Count = count;
        Price = price;
        Work = work;
        Sprite = sprite;
        Kind = kind;
        RequiresMetal = requiresMetal;
        Materials = new List<PrintMaterialSpec>(materials ?? Array.Empty<PrintMaterialSpec>());
        MetalQualityBonuses = (int[])DefaultMetalQuality.Clone();
        MetalYieldCounts = (int[])DefaultMetalYield.Clone();
        AcceptsModulesHandler = DefineFunction<Func<PrintProgramModuleCheck, bool>>(
            static check => check.AcceptedByDefault, "print_program/accepts_modules");
        MakeBatchHandler = DefineFunction<Func<PrintProgramBatchContext, PrintBatch>>(
            static ctx => ctx.DefaultBatch, "print_program/make_batch");
    }
}

public class StockPrintProgram : IPrintProgram, ISharableComponent, IItemInfoProvider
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
    private readonly PrintProgramDefinition definition;
    private readonly ResourceId product;
    private readonly int count;
    private readonly bool metal, cnc;
    private readonly PrintKind kind;
    private readonly int[] metalQuality;
    private readonly int[] metalYield;

    public PrintProgramDefinition Definition => definition;
    public int Work { get; }
    public IReadOnlyList<PrintMaterial> Materials { get; }

    public StockPrintProgram(PrintProgramDefinition definition, Func<string, string, I18n.TextRef> text, params PrintMaterial[] materials)
        : this(definition ?? throw new ArgumentNullException(nameof(definition)), definition.Target, definition.Count, definition.Work,
            definition.Kind, definition.RequiresMetal, text, materials)
    {
    }

    public StockPrintProgram(ResourceId product, int count, int work, PrintKind kind, bool metal,
        Func<string, string, I18n.TextRef> text, params PrintMaterial[] materials)
        : this(null, product, count, work, kind, metal, text, materials)
    {
    }

    private StockPrintProgram(PrintProgramDefinition definition, ResourceId product, int count, int work, PrintKind kind, bool metal,
        Func<string, string, I18n.TextRef> text, params PrintMaterial[] materials)
    {
        this.definition = definition;
        this.product = product; this.count = count; Work = work; this.kind = kind;
        this.metal = metal; cnc = kind == PrintKind.Frame || kind == PrintKind.Parts;
        metalQuality = definition?.MetalQualityBonuses ?? new[] { -30, -20, 0, 20, 30, 100 };
        metalYield = definition?.MetalYieldCounts ?? new[] { 2, 3, 3, 4, 4, 5 };
        Materials = Array.AsReadOnly(materials);
        workTitle = text("work_label", "Required work");
        materialTitle = text("material_label", "Material");
        modulesTitle = text("modules_label", "Modules");
        if (metal) metalText = text("metal", "Metal printing");
        if (cnc) cncText = text("cnc", "Computer Numerical Control");
        workText = work.ToString();
        materialRows = new MaterialLine[materials.Length];
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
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
        bool accepted = (!metal || hasMetal) && (!cnc || hasCnc);
        return definition != null
            ? definition.AcceptsModulesHandler.Value(new PrintProgramModuleCheck(definition, modules, accepted))
            : accepted;
    }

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
        var batch = new PrintBatch(product, quantity, materialQuality);
        return definition != null
            ? definition.MakeBatchHandler.Value(new PrintProgramBatchContext(definition, inputs, modules, batch))
            : batch;
    }
}
