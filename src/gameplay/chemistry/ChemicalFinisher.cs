using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

public interface IChemicalFinisher : IItemComponent
{
    IReadOnlyList<FinishingRecipe> Choices { get; }
    FinishingRecipe Selected { get; }
    FinishingRecipe Match { get; }
    FinishingPreview Preview { get; }
    /// <summary>Percentage of each dose replaced with physical contaminant by this machine.</summary>
    int Loss { get; }
    ItemDefinition ProductDefinition(FinishingRecipe recipe);
    bool HasIngredient(FinishingRecipe recipe);
    bool Select(ResourceId recipe);
    bool TryFinish();
    bool TryFinishBatch(int maxCount = int.MaxValue);
    bool AutoMatch();
    int AvailableBatches();
}

/// <summary>First finished dose and cumulative sale values for the quantities that fit in the tray.</summary>
public sealed class FinishingPreview
{
    private readonly decimal[] totals;
    private readonly FinishingQuote first;
    public string Status { get; }
    public int Count => totals?.Length ?? 0;
    public bool HasUnit => first.Grade != null;
    public string GradeName => first.Grade?.Resolve(null);
    public double PurityPercent { get; }
    public double PurityReduction { get; }
    public long UnitValue => first.UnitValue;
    public decimal TotalValue => TotalFor(Count);
    public decimal TotalFor(int count) => count <= 0 || Count == 0 ? 0 : totals[Math.Min(count, Count) - 1];

    internal FinishingPreview(string status, FinishingQuote first = default, double purity = 0,
        double reduction = 0, decimal[] totals = null)
    {
        Status = status;
        this.first = first;
        PurityPercent = purity;
        PurityReduction = reduction;
        this.totals = totals;
    }
}

internal sealed class ChemicalFinisher : LaboratoryStation, IChemicalFinisher, IItemInfoProvider
{
    private static readonly SlotGrid Output = new(17,6,4);
    private readonly IReadOnlyDictionary<ResourceId,FinishingRecipe> recipes;
    private readonly Chemical impurity;
    private readonly IItemRegistry products;
    private readonly IItemFactory factory;
    private FinishingPreview preview;
    private FinishingRecipe matchingRecipe;
    private int previewLayout, previewComposition, matchLayout, matchComposition;
    private Chemical[] previewVolatiles, matchVolatiles;
    private FinishingRecipe previewRecipe;
    public IReadOnlyList<FinishingRecipe> Choices { get; }
    public FinishingRecipe Selected { get; private set; }
    public int Loss => ModuleCount switch { 0 => 12, 1 => 6, 2 => 3, 3 => 1, _ => 0 };

    internal static void Register(ItemWriter w, IReadOnlyDictionary<ResourceId,FinishingRecipe> recipes)
    {
        var texts = new LaboratoryText(w,StockItem.Item("chem_finisher"),("container","Container"),("modules","Modules"),
            ("output","Output"),("control","Control"),("produce","Dispense"),("impurity","Impurities: {0}%"),
            ("no_target","Select a product"),("wet","Dry ingredient required"),("insufficient","Insufficient material"),("ready","Ready"));
        FinisherWindowText.Add(w, texts);
        var contaminant = w.Chemicals.Get(new ResourceId(w.Source,"chemical","physical_contaminant"));
        var choices = Array.AsReadOnly(recipes.Values.ToArray());
        var products = w.Items;
        LaboratoryEquipment.Register(w,"chem_finisher",300,texts,(d,b) =>
        {
            var machine = new ChemicalFinisher(d,b,texts,recipes,choices,contaminant,products);
            b.Add<IChemicalFinisher>(machine);
            return machine;
        });
    }

    private ChemicalFinisher(WorkstationDefinition d,ItemBuilder b,LaboratoryText t,
        IReadOnlyDictionary<ResourceId,FinishingRecipe> recipes,IReadOnlyList<FinishingRecipe> choices,
        Chemical contaminant,IItemRegistry products)
        : base(d,b,41,(i,s) => Output.ContainsIndex(s) || ChemistrySlot(i,s), t,new[]{Modules,Output},
            ModuleSection,BottleSection,new FarmPanel.Section(Output,"output"))
    {
        this.recipes = recipes; Choices = choices; impurity = contaminant; this.products = products;
        factory = b.Factory; PreferredOutput = Output;
        matchLayout = -1;
    }
    internal override int InputPriority(IGameItem item,int slot) => Output.ContainsIndex(slot) ? 0 : 1;
    public ItemDefinition ProductDefinition(FinishingRecipe recipe) => products.Get(recipe.Product);
    public bool HasIngredient(FinishingRecipe recipe) => recipe != null && Liquid?.Contents is { } sample &&
        sample.Catalog.Contains(recipe.ActiveIngredient) && sample.GetAmount(recipe.ActiveIngredient) > 0;
    private int CompositionRevision(ILiquidContainer source) =>
        source is LiquidContainer container ? container.Contents.CompositionVersion : Owner?.Components.InformationVersion ?? 0;

    public FinishingRecipe Match
    {
        get
        {
            var source = Liquid;
            var sample = source?.Contents;
            int revision = CompositionRevision(source);
            var volatiles = sample?.Catalog.VolatileChemicals;
            if (matchLayout == Storage.Version && matchComposition == revision && matchVolatiles == volatiles) return matchingRecipe;
            matchLayout = Storage.Version;
            matchComposition = revision;
            matchVolatiles = volatiles;
            matchingRecipe = null;
            if (sample == null || sample.Volume == 0) return null;
            uint occupied = OccupiedCells();
            bool wet = IsWet(sample), bestCanFinish = false;
            int bestAmount = 0;
            for (int i = 0; i < Choices.Count; i++)
            {
                var candidate = Choices[i];
                if (!sample.Catalog.Contains(candidate.ActiveIngredient)) continue;
                int amount = sample.GetAmount(candidate.ActiveIngredient);
                if (amount == 0) continue;
                uint tray = occupied;
                bool canFinish = sample.Volume >= candidate.Volume && !(wet && candidate.RequiresDry) &&
                    ReserveSpace(ref tray, candidate.Footprint) >= 0;
                if (bestCanFinish && !canFinish || bestCanFinish == canFinish && amount <= bestAmount) continue;
                bestCanFinish = canFinish;
                bestAmount = amount;
                matchingRecipe = candidate;
            }
            return matchingRecipe;
        }
    }

    public bool AutoMatch()
    {
        RequireRuntimeMutation();
        return !Busy && Match is { } match && Select(match.Id);
    }
    public bool Select(ResourceId id)
    {
        RequireRuntimeMutation();
        if (Busy || !recipes.TryGetValue(id,out var choice)) return false;
        if (Selected != choice) { Selected = choice; MarkDataChanged(); }
        return true;
    }

    private string InputStatus(IItemLiquid sample)
    {
        if (Selected == null) return "no_target";
        if (sample == null) return "no_bottle";
        if (sample.Volume == 0) return "empty";
        if (Selected.RequiresDry && IsWet(sample)) return "wet";
        return sample.Volume < Selected.Volume ? "insufficient" : "ready";
    }
    private static bool IsWet(IItemLiquid sample)
    {
        long volatileVolume = 0;
        foreach (var chem in sample.Catalog.VolatileChemicals) volatileVolume += sample.GetAmount(chem);
        return volatileVolume > 100;
    }

    public FinishingPreview Preview
    {
        get
        {
            var source = Liquid;
            var sample = source?.Contents;
            int revision = CompositionRevision(source);
            var volatiles = sample?.Catalog.VolatileChemicals;
            if (preview != null && previewRecipe == Selected && previewLayout == Storage.Version &&
                previewComposition == revision && previewVolatiles == volatiles) return preview;
            preview = CalculatePreview(sample);
            previewRecipe = Selected;
            previewLayout = Storage.Version;
            previewComposition = revision;
            previewVolatiles = volatiles;
            return preview;
        }
    }
    public int AvailableBatches() => Preview.Count;

    private FinishingPreview CalculatePreview(IItemLiquid sample)
    {
        string status = InputStatus(sample);
        if (status != "ready") return new FinishingPreview(status);
        uint occupied = OccupiedCells();
        int count = 0;
        long byVolume = sample.Volume / Selected.Volume;
        while (count < byVolume && ReserveSpace(ref occupied, Selected.Footprint) >= 0) count++;
        var remaining = new GameLiquid(sample.Catalog);
        remaining.CopyFrom(sample);
        var totals = count == 0 ? null : new decimal[count];
        decimal runningTotal = 0;
        long baseValue = ProductDefinition(Selected).DefaultUnitValue;
        FinishingQuote first = default;
        double purity = 0, reduction = 0;
        for (int i = 0; i < Math.Max(count, 1); i++)
        {
            var dose = TakeDose(remaining, out int originalActive);
            var quote = Selected.Quote(dose, baseValue);
            if (i == 0)
            {
                first = quote;
                int finishedActive = dose.GetAmount(Selected.ActiveIngredient);
                purity = finishedActive * 100d / dose.Volume;
                reduction = (originalActive - finishedActive) * 100d / dose.Volume;
            }
            if (totals != null) totals[i] = runningTotal += quote.UnitValue;
        }
        return new FinishingPreview(count > 0 ? "ready" : "output_full", first, purity, reduction, totals);
    }

    private uint OccupiedCells()
    {
        uint occupied = 0;
        for (int i = 0; i < Output.Width * Output.Height; i++)
            if (!Storage.GetSlot(Output.Start + i).IsEmpty) occupied |= 1u << i;
        return occupied;
    }

    // One bit per cell of the 6 x 4 output tray. Occupancy includes secondary cells of multi-cell items.
    private static int ReserveSpace(ref uint occupied, ShapeGrid shape)
    {
        if (shape.Width > Output.Width || shape.Height > Output.Height) return -1;
        uint mask = 0;
        for (int y = 0; y < shape.Height; y++)
            for (int x = 0; x < shape.Width; x++)
                if (shape.Contains(x, y)) mask |= 1u << (y * Output.Width + x);
        for (int y = 0; y <= Output.Height - shape.Height; y++)
            for (int x = 0; x <= Output.Width - shape.Width; x++)
            {
                int index = y * Output.Width + x;
                uint candidate = mask << index;
                if ((occupied & candidate) != 0) continue;
                occupied |= candidate;
                return index;
            }
        return -1;
    }

    private GameLiquid TakeDose(GameLiquid remaining, out int originalActive)
    {
        var dose = new GameLiquid(remaining.Catalog, remaining.Temperature);
        LiquidPortion.Withdraw(remaining, Selected.Volume, dose);
        originalActive = dose.GetAmount(Selected.ActiveIngredient);
        int lost = (int)(dose.Volume * Loss / 100);
        if (lost > 0)
        {
            LiquidPortion.Withdraw(dose, lost);
            dose.SetAmount(impurity, checked(dose.GetAmount(impurity) + lost));
        }
        return dose;
    }

    public bool TryFinish() => TryFinishBatch(1);
    public bool TryFinishBatch(int maxCount = int.MaxValue)
    {
        RequireRuntimeMutation();
        if (maxCount <= 0) throw new ArgumentOutOfRangeException(nameof(maxCount));
        if (Busy || Liquid is not { } source) return false;
        Busy = true;
        int count = 0;
        try
        {
            while (count < maxCount && InputStatus(source.Contents) == "ready")
            {
                uint occupied = OccupiedCells();
                int index = ReserveSpace(ref occupied, Selected.Footprint);
                if (index < 0 || !TryFinishSingle(source, index)) break;
                count++;
            }
            return count > 0;
        }
        finally
        {
            Busy = false;
            if (count > 0) MarkDataChanged();
        }
    }

    private bool TryFinishSingle(ILiquidContainer source, int index)
    {
        var remaining = new GameLiquid(source.Contents.Catalog);
        remaining.CopyFrom(source.Contents);
        var dose = TakeDose(remaining, out _);
        var product = factory.Create(ProductDefinition(Selected), item => item.Get<IFinishedChemical>().SetBatch(dose));
        try
        {
            return source.SetContents(remaining,() => Storage.TryPutGrid(product,Output,index % Output.Width,index / Output.Width,0));
        }
        finally
        {
            if (product.Lifecycle == ItemLifecycle.Alive && !product.IsHeld()) product.Destroy();
        }
    }

    public override ItemWindowContent Build(IGameItem item) => FinisherWindow.Build(this, item);
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter output) =>
        output.Add(new ItemInfoEntry(Texts["impurity"].Format(Loss)));
    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        if (Selected != null) data["recipe"] = Selected.Id.FullId;
        return data;
    }
    public override void ReadData(JObject data,int version,IItemFactory operation)
    {
        FinishingRecipe selected = null;
        if (data?["recipe"] != null && !recipes.TryGetValue(ResourceId.Parse((string)data["recipe"]),out selected))
            throw new ArgumentException("Unknown finishing recipe.");
        base.ReadData(data,version,operation);
        Selected = selected;
        MarkDataChanged();
    }
}
