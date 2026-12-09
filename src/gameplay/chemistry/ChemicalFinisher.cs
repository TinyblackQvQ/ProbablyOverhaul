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

public interface IChemicalExportMachine : IItemComponent
{
    /// <summary>Percentage of each dose replaced with physical contaminant by this machine.</summary>
    int Loss { get; }
    void ApplyMachineLoss(LiquidReaction dose);
}

public interface IChemicalFinisher : IChemicalExportMachine
{
    IReadOnlyList<FinishingRecipe> Choices { get; }
    FinishingRecipe Selected { get; }
    FinishingRecipe Match { get; }
    FinishingPreview Preview { get; }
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
    public string StatusText { get; }
    public int Count => totals?.Length ?? 0;
    public bool HasUnit => first.Grade != null;
    public string GradeName => first.Grade?.Resolve(null);
    public double PurityPercent { get; }
    public double PurityReduction { get; }
    public long UnitValue => first.UnitValue;
    public decimal TotalValue => TotalFor(Count);
    public decimal TotalFor(int count) => count <= 0 || Count == 0 ? 0 : totals[Math.Min(count, Count) - 1];

    internal FinishingPreview(string status, FinishingQuote first = default, double purity = 0,
        double reduction = 0, decimal[] totals = null, string statusText = null)
    {
        Status = status;
        StatusText = statusText;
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
    private int previewLayout, previewComposition, previewInfo, matchLayout, matchComposition, matchInfo;
    private Chemical[] previewVolatiles, matchVolatiles;
    private FinishingRecipe previewRecipe;
    public IReadOnlyList<FinishingRecipe> Choices { get; }
    public FinishingRecipe Selected { get; private set; }
    public int Loss => ModuleCount switch { 0 => 12, 1 => 6, 2 => 3, 3 => 1, _ => 0 };

    internal static void Register(ItemWriter w, IReadOnlyDictionary<ResourceId,FinishingRecipe> recipes)
    {
        var texts = new LaboratoryText(w,StockItem.Item("chem_finisher"),("container","Container"),("modules","Modules"),
            ("output","Output"),("control","Control"),("produce","Dispense"),("impurity","Impurities: {0}%"),
            ("no_target","Select a product"),("wet","Dry ingredient required"),("insufficient","Insufficient material"),("too_impure","Too impure"),("ready","Ready"));
        FinisherWindowText.Add(w, texts);
        var contaminant = w.Chemicals.Get(new ResourceId(w.Source,"chemical","physical_contaminant"));
        var choices = Array.AsReadOnly(recipes.Values.ToArray());
        var products = w.Items;
        LaboratoryEquipment.Register(w,"chem_finisher",300,texts,(d,b) =>
        {
            var machine = new ChemicalFinisher(d,b,texts,recipes,choices,contaminant,products);
            b.Add<IChemicalExportMachine>(machine);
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
    protected override int InputPriority(IGameItem item,int slot) => Output.ContainsIndex(slot) ? 0 : 1;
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
            int info = Owner?.Components.InformationVersion ?? 0;
            var volatiles = sample?.Catalog.VolatileChemicals;
            if (matchLayout == Storage.Version && matchComposition == revision && matchInfo == info && matchVolatiles == volatiles)
                return matchingRecipe;
            matchLayout = Storage.Version;
            matchComposition = revision;
            matchInfo = info;
            matchVolatiles = volatiles;
            matchingRecipe = null;
            if (Bottle == null) return null;
            if (sample == null)
            {
                if (Liquid != null) return null;
                uint emptyTray = OccupiedCells();
                foreach (var candidate in Choices)
                {
                    if (candidate.PrepareBatch == null) continue;
                    var probe = new GameLiquid(impurity.Catalog);
                    var batch = Prepare(candidate, probe, isPreview: true);
                    uint tray = emptyTray;
                    if (batch.Accepted && TryReserveOutputs(ref tray, batch.Outputs, null, SnapshotMergeRoom()))
                    {
                        matchingRecipe = candidate;
                        break;
                    }
                }
                return matchingRecipe;
            }
            if (sample.Volume == 0) return null;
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
                bool canFinish;
                if (candidate.PrepareBatch == null)
                {
                    canFinish = sample.Volume >= candidate.Volume && !(wet && candidate.RequiresDry) &&
                        ReserveSpace(ref tray, candidate.Footprint) >= 0;
                }
                else
                {
                    var probe = new GameLiquid(sample.Catalog);
                    probe.CopyFrom(sample);
                    var batch = Prepare(candidate, probe, isPreview: true);
                    canFinish = batch.Accepted && TryReserveOutputs(ref tray, batch.Outputs, null, SnapshotMergeRoom());
                }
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
            int info = Owner?.Components.InformationVersion ?? 0;
            var volatiles = sample?.Catalog.VolatileChemicals;
            if (preview != null && previewRecipe == Selected && previewLayout == Storage.Version &&
                previewComposition == revision && previewInfo == info && previewVolatiles == volatiles) return preview;
            preview = CalculatePreview(sample);
            previewRecipe = Selected;
            previewLayout = Storage.Version;
            previewComposition = revision;
            previewInfo = info;
            previewVolatiles = volatiles;
            return preview;
        }
    }
    public int AvailableBatches() => Preview.Count;

    private FinishingPreview CalculatePreview(IItemLiquid sample)
    {
        if (Selected == null) return new FinishingPreview("no_target");
        if (Bottle == null || (sample == null && Selected.PrepareBatch == null)) return new FinishingPreview("no_bottle");
        if (sample != null && sample.Volume == 0 && Selected.PrepareBatch == null) return new FinishingPreview("empty");
        var remaining = sample != null ? new GameLiquid(sample.Catalog) : new GameLiquid(impurity.Catalog);
        if (sample != null) remaining.CopyFrom(sample);
        uint occupied = OccupiedCells();
        var virtualRoom = SnapshotMergeRoom() ?? new Dictionary<ResourceId, int>();
        List<decimal> totals = null;
        decimal runningTotal = 0;
        FinishingQuote first = default;
        double purity = 0, reduction = 0;
        for (int i = 0; ; i++)
        {
            if (sample == null && i > 0)
                return new FinishingPreview("ready", first, purity, reduction, totals.ToArray());
            var batch = Prepare(Selected, remaining, isPreview: true);
            if (!batch.Accepted)
                return i == 0
                    ? new FinishingPreview(batch.DeclineKey, statusText: batch.DeclineReason)
                    : new FinishingPreview("ready", first, purity, reduction, totals.ToArray());
            if (i == 0)
            {
                first = batch.Quote;
                purity = batch.PurityPercent;
                reduction = batch.PurityReduction;
            }
            uint nextOccupied = occupied;
            if (!TryReserveOutputs(ref nextOccupied, batch.Outputs, null, virtualRoom, creditNewContainer: true))
                return i == 0
                    ? new FinishingPreview("output_full", first, purity, reduction)
                    : new FinishingPreview("ready", first, purity, reduction, totals.ToArray());
            occupied = nextOccupied;
            (totals ??= new()).Add(runningTotal += batch.Quote.UnitValue);
        }
    }

    private Dictionary<ResourceId, int> SnapshotMergeRoom()
    {
        Dictionary<ResourceId, int> room = null;
        foreach (var p in Storage.Contents)
        {
            if (!Output.ContainsIndex(p.OriginIndex)) continue;
            if (!p.Item.TryGet<IUseCountItem>(out var counter) || !counter.Transferable) continue;
            int free = counter.MaxUses - counter.Uses;
            if (free <= 0) continue;
            room ??= new Dictionary<ResourceId, int>();
            room.TryGetValue(p.Item.Definition.Id, out int existing);
            room[p.Item.Definition.Id] = (int)Math.Min(int.MaxValue, (long)existing + free);
        }
        return room;
    }

    private int ReserveMergedUses(FinishingOutput output, Dictionary<ResourceId, int> virtualRoom)
    {
        if (output.MergeUses <= 0) return 0;
        int remaining = output.MergeUses;
        if (virtualRoom != null && virtualRoom.TryGetValue(output.Item.Id, out int available) && available > 0)
        {
            int absorbed = Math.Min(available, remaining);
            virtualRoom[output.Item.Id] = available - absorbed;
            remaining -= absorbed;
        }
        return remaining;
    }

    private bool TryReserveOutputs(ref uint occupied, FinishingOutput[] outputs, int[] placements,
        Dictionary<ResourceId, int> virtualRoom, int[] spawnUses = null, bool creditNewContainer = false)
    {
        uint next = occupied;
        var stagedRoom = virtualRoom != null ? new Dictionary<ResourceId, int>(virtualRoom) : null;
        for (int i = 0; i < outputs.Length; i++)
        {
            int remainder = 0;
            if (outputs[i].MergeUses > 0)
            {
                remainder = ReserveMergedUses(outputs[i], stagedRoom);
                if (spawnUses != null) spawnUses[i] = remainder;
                if (remainder <= 0)
                {
                    if (placements != null) placements[i] = -1;
                    continue;
                }
            }
            int slot = ReserveSpace(ref next, outputs[i].Footprint);
            if (slot < 0) return false;
            if (creditNewContainer && stagedRoom != null && outputs[i].MergeUses > 0 && outputs[i].MergeMaxUses > remainder)
            {
                int leftover = outputs[i].MergeMaxUses - remainder;
                stagedRoom.TryGetValue(outputs[i].Item.Id, out int existing);
                stagedRoom[outputs[i].Item.Id] = (int)Math.Min(int.MaxValue, (long)existing + leftover);
            }
            if (placements != null) placements[i] = slot;
        }
        occupied = next;
        if (virtualRoom != null && stagedRoom != null)
        {
            virtualRoom.Clear();
            foreach (var pair in stagedRoom) virtualRoom[pair.Key] = pair.Value;
        }
        return true;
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

    public void ApplyMachineLoss(LiquidReaction dose)
    {
        if (dose == null) throw new ArgumentNullException(nameof(dose));
        int lost = (int)(dose.Volume * Loss / 100);
        if (lost <= 0) return;
        LiquidPortion.Withdraw(dose.Contents, lost);
        dose.AddAmount(impurity, lost);
    }

    private FinishingBatch Prepare(FinishingRecipe recipe, GameLiquid remaining, bool isPreview)
    {
        products.TryGet(recipe.Product, out var product);
        var working = new LiquidReaction(remaining);
        var context = new FinishingContext(Owner, this, Bottle, recipe, working, product, isPreview);
        if (recipe.PrepareBatch != null)
            return recipe.PrepareBatch(context) ?? FinishingBatch.DeclineKeyed("insufficient");
        if (remaining.Volume == 0) return FinishingBatch.DeclineKeyed("empty");
        if (recipe.RequiresDry && IsWet(remaining)) return FinishingBatch.DeclineKeyed("wet");
        if (remaining.Volume < recipe.Volume) return FinishingBatch.DeclineKeyed("insufficient");
        var dose = context.WithdrawDose(recipe.Volume);
        int originalActive = dose.GetAmount(recipe.ActiveIngredient);
        context.ApplyDefaultLoss(dose);
        var quote = recipe.Quote(dose.Contents, context.BaseValue);
        int finishedActive = dose.GetAmount(recipe.ActiveIngredient);
        double purity = dose.Volume > 0 ? finishedActive * 100d / dose.Volume : 0;
        double reduction = dose.Volume > 0 ? (originalActive - finishedActive) * 100d / dose.Volume : 0;
        return FinishingBatch.Produce(quote, purity, reduction, null, context.DefaultOutput(dose));
    }

    public bool TryFinish() => TryFinishBatch(1);
    public bool TryFinishBatch(int maxCount = int.MaxValue)
    {
        RequireRuntimeMutation();
        if (maxCount <= 0) throw new ArgumentOutOfRangeException(nameof(maxCount));
        if (Busy || Selected == null) return false;
        var source = Liquid;
        if (source == null && (Bottle == null || Selected.PrepareBatch == null)) return false;
        Busy = true;
        int count = 0;
        List<Exception> errors = null;
        try
        {
            while (count < maxCount && TryFinishSingle(source, ref errors)) count++;
        }
        finally
        {
            Busy = false;
            if (count > 0) MarkDataChanged();
        }
        if (errors != null) throw new AggregateException("Finishing commit reported errors.", errors);
        return count > 0;
    }

    private bool TryFinishSingle(ILiquidContainer source, ref List<Exception> errors)
    {
        if (source == null && (Bottle == null || Selected.PrepareBatch == null)) return false;
        if (source != null && source.Contents.Volume == 0 && Selected.PrepareBatch == null) return false;
        var remaining = source != null ? new GameLiquid(source.Contents.Catalog) : new GameLiquid(impurity.Catalog);
        if (source != null) remaining.CopyFrom(source.Contents);
        var batch = Prepare(Selected, remaining, isPreview: false);
        if (!batch.Accepted) return false;
        uint occupied = OccupiedCells();
        var placements = new int[batch.Outputs.Length];
        var spawnUses = new int[batch.Outputs.Length];
        if (!TryReserveOutputs(ref occupied, batch.Outputs, placements, SnapshotMergeRoom(), spawnUses)) return false;
        var created = new IGameItem[batch.Outputs.Length];
        try
        {
            for (int i = 0; i < batch.Outputs.Length; i++)
            {
                if (placements[i] < 0) continue;
                var spec = batch.Outputs[i];
                int usesForNew = spawnUses[i];
                created[i] = factory.Create(spec.Item, item =>
                {
                    if (spec.MergeUses > 0 && item.TryGet<IUseCountItem>(out var counter))
                        counter.SetUses(Math.Clamp(usesForNew, 1, Math.Max(1, counter.MaxUses)));
                    spec.Initialize?.Invoke(item);
                });
            }
            var placedSlots = new List<int>(created.Length);
            var mergedBackups = new List<(IUseCountItem Counter, int PreviousUses)>();
            bool PlaceOutputs()
            {
                for (int i = 0; i < batch.Outputs.Length; i++)
                {
                    if (placements[i] < 0) continue;
                    int index = placements[i];
                    if (!Storage.TryPutGrid(created[i], Output, index % Output.Width, index / Output.Width, 0))
                    {
                        for (int j = placedSlots.Count - 1; j >= 0; j--)
                            Storage.TryExport(placedSlots[j], out _);
                        return false;
                    }
                    int slot = Storage.TryGetPlacement(created[i], out var placed)
                        ? placed.MainIndex : Output.Start + index;
                    placedSlots.Add(slot);
                }
                for (int i = 0; i < batch.Outputs.Length; i++)
                {
                    var spec = batch.Outputs[i];
                    int toMerge = spec.MergeUses - spawnUses[i];
                    if (toMerge <= 0) continue;
                    foreach (var p in Storage.Contents)
                    {
                        if (toMerge <= 0 || !Output.ContainsIndex(p.OriginIndex)) continue;
                        if (Array.IndexOf(created, p.Item) >= 0) continue;
                        if (!p.Item.Definition.Id.Equals(spec.Item.Id)) continue;
                        if (!p.Item.TryGet<IUseCountItem>(out var counter) || !counter.Transferable) continue;
                        int room = counter.MaxUses - counter.Uses;
                        if (room <= 0) continue;
                        int add = Math.Min(room, toMerge);
                        mergedBackups.Add((counter, counter.Uses));
                        counter.SetUses(counter.Uses + add);
                        toMerge -= add;
                    }
                    if (toMerge > 0)
                    {
                        for (int j = mergedBackups.Count - 1; j >= 0; j--)
                            mergedBackups[j].Counter.SetUses(mergedBackups[j].PreviousUses);
                        for (int j = placedSlots.Count - 1; j >= 0; j--)
                            Storage.TryExport(placedSlots[j], out _);
                        return false;
                    }
                }
                return true;
            }
            bool committed = source != null ? source.SetContents(remaining, PlaceOutputs) : PlaceOutputs();
            if (!committed) return false;
            if (batch.OnCommit != null)
            {
                try { batch.OnCommit(Array.AsReadOnly(created)); }
                catch (Exception error) { (errors ??= new()).Add(error); }
            }
            return true;
        }
        finally
        {
            for (int i = 0; i < created.Length; i++)
                if (created[i] != null && created[i].Lifecycle == ItemLifecycle.Alive && !created[i].IsHeld())
                    created[i].Destroy();
        }
    }

    public override ItemWindowContent Build(IGameItem item) => FinisherWindow.Build(this, item);
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) =>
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
