using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

public enum FurnaceFeedKind { Scrap, Ore, Junk, Flux, ReusableFlux }
public interface IFurnaceFeed : IItemComponent
{
    FurnaceFeedKind Kind { get; }
}

public sealed class FurnaceFeed : IFurnaceFeed, ISharableComponent
{
    public FurnaceFeedKind Kind { get; }
    public FurnaceFeed(FurnaceFeedKind kind) => Kind = kind;
}

public interface IFurnaceModule : IItemComponent
{
    bool Blast { get; }
    bool RecyclesJunk { get; }
    int EfficiencyPercent { get; }
}

public sealed class FurnaceModule : IFurnaceModule, ISharableComponent
{
    public bool Blast { get; }
    public bool RecyclesJunk { get; }
    public int EfficiencyPercent { get; }

    public FurnaceModule(bool blast) : this(blast, !blast, blast ? -100 : 0) { }

    public FurnaceModule(bool blast, bool recyclesJunk, int efficiencyPercent)
    {
        Blast = blast;
        RecyclesJunk = recyclesJunk;
        EfficiencyPercent = efficiencyPercent;
    }
}

public readonly struct FurnaceStatsContext
{
    public Furnace Machine { get; }
    public ModuleStats Stats { get; }
    public bool Blast { get; }
    public bool Recycle { get; }

    public FurnaceStatsContext(Furnace machine, ModuleStats stats, bool blast, bool recycle)
    {
        Machine = machine;
        Stats = stats;
        Blast = blast;
        Recycle = recycle;
    }
}

public readonly struct FurnaceSmeltContext
{
    public Furnace Machine { get; }
    public ModuleStats Stats { get; }
    public bool Blast { get; }
    public bool Recycle { get; }
    public int ScrapCount { get; }
    public int OreCount { get; }
    public int JunkCount { get; }
    public bool HasFlux { get; }
    public bool HasReusableFlux { get; }

    public FurnaceSmeltContext(Furnace machine, ModuleStats stats, bool blast, bool recycle,
        int scrapCount, int oreCount, int junkCount, bool hasFlux, bool hasReusableFlux)
    {
        Machine = machine;
        Stats = stats;
        Blast = blast;
        Recycle = recycle;
        ScrapCount = scrapCount;
        OreCount = oreCount;
        JunkCount = junkCount;
        HasFlux = hasFlux;
        HasReusableFlux = hasReusableFlux;
    }
}

public readonly struct FurnaceSmeltOutcome
{
    public bool CanRun { get; }
    public bool IsSmelt { get; }
    public ResourceId ProductId { get; }
    public int Count { get; }
    public int Purity { get; }
    public bool ConsumeFlux { get; }
    public int ConsumedInputCount { get; }

    public FurnaceSmeltOutcome(bool canRun, bool isSmelt, ResourceId productId, int count, int purity, bool consumeFlux, int consumedInputCount)
    {
        CanRun = canRun;
        IsSmelt = isSmelt;
        ProductId = productId;
        Count = count;
        Purity = purity;
        ConsumeFlux = consumeFlux;
        ConsumedInputCount = consumedInputCount;
    }
}

public readonly struct FurnaceProcessContext
{
    public Furnace Machine { get; }
    public ItemProcessTrigger Trigger { get; }

    public FurnaceProcessContext(Furnace machine, ItemProcessTrigger trigger)
    {
        Machine = machine;
        Trigger = trigger;
    }
}

public class FurnaceDefinition : WorkstationDefinition
{
    public HandlerSlot<Func<FurnaceStatsContext, int>> PowerCostHandler { get; }
    public HandlerSlot<Func<FurnaceSmeltContext, FurnaceSmeltOutcome>> SmeltOutcomeHandler { get; }
    public HandlerSlot<Func<FurnaceProcessContext, bool>> ProcessHandler { get; }

    public FurnaceDefinition(ResourceId id, ShapeGrid body, Action<ItemBuilder, WorkstationDefinition> assemble)
        : base(id, body, assemble)
    {
        PowerCostHandler = CreateHandler<Func<FurnaceStatsContext, int>>(
            "furnace/power_cost", static ctx => (int)Math.Clamp(8 - 8L * ctx.Stats.Efficiency / 100, 0, int.MaxValue));
        SmeltOutcomeHandler = CreateHandler<Func<FurnaceSmeltContext, FurnaceSmeltOutcome>>(
            "furnace/smelt_outcome", static ctx => ctx.Machine.ComputeDefaultOutcome(ctx));
        ProcessHandler = CreateHandler<Func<FurnaceProcessContext, bool>>(
            "furnace/process", static ctx => ctx.Machine.RunDefaultProcess());
    }
}

public class Furnace : ProcessingWorkstation
{
    public static readonly SlotGrid Input = new(36, 9, 6), Output = new(90, 9, 6);
    public const int ManualSlot = 144;
    private static readonly ResourceId note = StockItem.Item("postit"), ingot = StockItem.Item("metal_ingot"), scrap = StockItem.Item("scrap_metal"), junkId = StockItem.Item("junk");
    private readonly PendingSlotItems<int> remaining = new();
    private int retryVersion;

    protected Furnace(WorkstationDefinition def, ItemBuilder b)
        : base(def, b.Factory, ManualSlot + 1, Accepts, null, null, true, Modules, Input, Output) => PreferredOutput = Output;

    private static bool Accepts(IGameItem item, int slot)
    {
        if (slot == 0) return item.TryGet<IItemPower>(out _);
        if (slot == ManualSlot) return item.Definition.Id.Equals(note);
        if (Modules.ContainsIndex(slot)) return item.TryGet<IMachineModule>(out _) || item.TryGet<IFurnaceModule>(out _);
        return Input.ContainsIndex(slot) && (item.TryGet<IFurnaceFeed>(out _) || IsPackedFeed(item, out _) || item.TryGet<IGridAccessory>(out _)) ||
            Output.ContainsIndex(slot) && item.TryGet<IGridAccessory>(out _);
    }

    private static bool IsPackedFeed(IGameItem item, out FurnaceFeedKind kind)
    {
        if (item.TryGet<Recycling.IMaterialUnitSource>(out var src) && src.UnitCount > 0)
        {
            if (src.MaterialId.Equals(scrap)) { kind = FurnaceFeedKind.Scrap; return true; }
            if (src.MaterialId.Equals(junkId)) { kind = FurnaceFeedKind.Junk; return true; }
        }
        kind = default;
        return false;
    }

    public override bool AcceptsSlotItem(IGameItem item, int index) =>
        base.AcceptsSlotItem(item, index) && AllowsJunkFeed(item, index);

    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) =>
        base.CanPutItem(item, index, rotation, side) && AllowsJunkFeed(item, index);

    private bool AllowsJunkFeed(IGameItem item, int index)
    {
        if (!Input.ContainsIndex(index)) return true;
        bool isJunk = item.TryGet<IFurnaceFeed>(out var feed) && feed.Kind == FurnaceFeedKind.Junk ||
                      IsPackedFeed(item, out var packedKind) && packedKind == FurnaceFeedKind.Junk;
        if (!isJunk) return true;
        foreach (var part in Storage.Contents)
            if (Modules.ContainsIndex(part.OriginIndex) && part.Item.TryGet<IFurnaceModule>(out var m) && m.RecyclesJunk) return true;
        return false;
    }

    protected override bool AcceptsStoredItem(IGameItem item, int index) => Output.ContainsIndex(index) || Accepts(item, index);
    public override bool IsSocketSlot(int index) => index == 0 || index == ManualSlot;

    public int Space(IGameItem item)
    {
        for (int y = 0; y < Output.Height; y++)
            for (int x = 0; x < Output.Width; x++)
                if (Storage.CanPutGrid(item, Output, x, y, item.Shape.Rotation)) return y * Output.Width + x;
        return -1;
    }

    public bool Deliver(int _, IGameItem item)
    {
        int space = Space(item);
        return space >= 0 && Storage.TryPutGrid(item, Output, space % Output.Width, space / Output.Width, item.Shape.Rotation) ||
            HopperRoutes.TryOverflow(Owner, Storage, Output, item) || Owner.FindHolder<IItemOverflowDestination>()?.TryPlaceOverflow(item) == true;
    }

    public void QueueDelivery(IGameItem item) => remaining.Add(0, item);
    public void Flush()
    {
        remaining.Retry(Deliver);
        retryVersion = Storage.Version;
    }

    public override void OnFixedUpdate(double seconds)
    {
        base.OnFixedUpdate(seconds);
        if (!Busy && remaining.Count > 0 && retryVersion != Storage.Version) Flush();
    }

    private static void AddModule(IGameItem item, ref ModuleStats stats, ref bool blast, ref bool recycle)
    {
        if (item.TryGet<IMachineModule>(out var universal)) stats += universal.Contribution;
        if (item.TryGet<IFurnaceModule>(out var module))
        {
            blast |= module.Blast;
            recycle |= module.RecyclesJunk;
            if (universal == null) stats += new ModuleStats(0, module.EfficiencyPercent, 0);
        }
    }

    private int ComputeCost(ModuleStats stats, bool blast, bool recycle) => Definition is FurnaceDefinition def
        ? def.PowerCostHandler.Value(new FurnaceStatsContext(this, stats, blast, recycle))
        : (int)Math.Clamp(8 - 8L * stats.Efficiency / 100, 0, int.MaxValue);

    public override int PowerDraw
    {
        get
        {
            ModuleStats stats = default;
            bool blast = false, recycle = false;
            foreach (var p in Storage.Contents)
                if (Modules.ContainsIndex(p.OriginIndex)) AddModule(p.Item, ref stats, ref blast, ref recycle);
            return ComputeCost(stats, blast, recycle);
        }
    }

    public FurnaceSmeltOutcome ComputeDefaultOutcome(FurnaceSmeltContext ctx)
    {
        int need = ctx.Blast ? 3 : 2;
        bool smelt = ctx.ScrapCount + ctx.OreCount >= need;
        if (!smelt && (!ctx.Recycle || ctx.JunkCount < 6)) return default;
        int boost = ctx.Stats.Quality / 100 - (ctx.Blast ? 1 : 0);
        bool consumeFlux = smelt && boost < 1 && !ctx.HasReusableFlux && ctx.HasFlux;
        if ((consumeFlux || ctx.HasReusableFlux) && boost < 1) boost = 1;
        int purity = (int)Math.Clamp((long)MetalPurity.Low + 2 * Math.Min(need, ctx.OreCount) / need + boost,
            (int)MetalPurity.VeryLow, (int)MetalPurity.Perfect);
        int count = smelt ? ctx.Blast ? 2 : 1 : 4;
        return new FurnaceSmeltOutcome(true, smelt, smelt ? ingot : scrap, count, purity, consumeFlux, smelt ? need : 6);
    }

    public override bool ProcessOnce(ItemProcessTrigger trigger) => Definition is FurnaceDefinition def
        ? def.ProcessHandler.Value(new FurnaceProcessContext(this, trigger))
        : RunDefaultProcess();

    public bool RunDefaultProcess()
    {
        if (Busy || At(0) == null) return false;
        Busy = true;
        try
        {
            if (remaining.Count > 0) { Flush(); if (remaining.Count > 0) return false; }
            var scraps = new List<(IGameItem Item, Recycling.IMaterialUnitSource Source, int Count)>();
            var ores = new List<(IGameItem Item, Recycling.IMaterialUnitSource Source, int Count)>();
            var junk = new List<(IGameItem Item, Recycling.IMaterialUnitSource Source, int Count)>();
            int scrapUnits = 0, oreUnits = 0, junkUnits = 0;
            IGameItem flux = null, reusableFlux = null;
            bool blast = false, recycle = false;
            ModuleStats stats = default;
            foreach (var p in Storage.Contents)
            {
                if (Modules.ContainsIndex(p.OriginIndex))
                {
                    AddModule(p.Item, ref stats, ref blast, ref recycle);
                }
                else if (Input.ContainsIndex(p.OriginIndex) && p.Item.TryGet<IFurnaceFeed>(out var feed))
                    switch (feed.Kind)
                    {
                        case FurnaceFeedKind.Scrap: scraps.Add((p.Item, null, 1)); scrapUnits++; break;
                        case FurnaceFeedKind.Ore: ores.Add((p.Item, null, 1)); oreUnits++; break;
                        case FurnaceFeedKind.Junk: junk.Add((p.Item, null, 1)); junkUnits++; break;
                        case FurnaceFeedKind.Flux: flux ??= p.Item; break;
                        case FurnaceFeedKind.ReusableFlux: reusableFlux ??= p.Item; break;
                    }
                else if (Input.ContainsIndex(p.OriginIndex) && IsPackedFeed(p.Item, out var packedKind))
                {
                    var source = p.Item.Get<Recycling.IMaterialUnitSource>();
                    if (packedKind == FurnaceFeedKind.Scrap) { scraps.Add((p.Item, source, source.UnitCount)); scrapUnits += source.UnitCount; }
                    else if (packedKind == FurnaceFeedKind.Junk) { junk.Add((p.Item, source, source.UnitCount)); junkUnits += source.UnitCount; }
                }
            }
            var smeltCtx = new FurnaceSmeltContext(this, stats, blast, recycle, scrapUnits, oreUnits, junkUnits, flux != null, reusableFlux != null);
            var outcome = Definition is FurnaceDefinition def
                ? def.SmeltOutcomeHandler.Value(smeltCtx)
                : ComputeDefaultOutcome(smeltCtx);
            if (!outcome.CanRun || outcome.Count <= 0) return false;
            int cost = ComputeCost(stats, blast, recycle);
            if (!Powered(cost)) return false;
            int purity = Math.Clamp(outcome.Purity, (int)MetalPurity.VeryLow, (int)MetalPurity.Perfect);
            var products = new IGameItem[outcome.Count];
            try
            {
                for (int i = 0; i < outcome.Count; i++)
                {
                    var product = products[i] = Factory.Create(outcome.ProductId);
                    if (product.TryGet<IMetalMaterial>(out var metal)) metal.Purity = (MetalPurity)purity;
                    if (i == 0 && Space(product) < 0) return false;
                }
                if (!Draw(cost)) return false;
                foreach (var product in products) remaining.Add(0, product);
                if (outcome.ConsumeFlux && flux != null) flux.Destroy();
                if (outcome.IsSmelt)
                {
                    scraps.AddRange(ores);
                    int toConsume = outcome.ConsumedInputCount;
                    for (int i = scraps.Count - 1; i >= 0 && toConsume > 0; i--)
                    {
                        var entry = scraps[i];
                        int take = Math.Min(toConsume, entry.Count);
                        if (entry.Source != null) entry.Source.TryConsumeUnits(take);
                        else entry.Item.Destroy();
                        toConsume -= take;
                    }
                }
                else
                {
                    int toConsume = outcome.ConsumedInputCount;
                    for (int i = 0; i < junk.Count && toConsume > 0; i++)
                    {
                        var entry = junk[i];
                        int take = Math.Min(toConsume, entry.Count);
                        if (entry.Source != null) entry.Source.TryConsumeUnits(take);
                        else entry.Item.Destroy();
                        toConsume -= take;
                    }
                }
                Flush();
                ModuleAffixes.AfterRun(Storage, Modules);
                return true;
            }
            finally
            {
                foreach (var product in products)
                    if (product?.Lifecycle == ItemLifecycle.Alive && !product.IsHeld()) product.Destroy();
            }
        }
        finally { Busy = false; }
    }

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        if (remaining.Count > 0)
        {
            var waiting = new JArray();
            foreach (var entry in remaining.Entries) waiting.Add(operation.Save(entry.Item));
            data["waiting"] = waiting;
        }
        return data;
    }
    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (data["waiting"] != null && data["waiting"] is not JArray)
            throw new ArgumentException("Invalid furnace output queue.");
        remaining.Restore((JArray)data["waiting"] ?? new JArray(), token => (0, operation.Restore((JObject)token)),
            () => base.ReadData(data, version, operation));
    }

    protected override void OnDestroyed()
    {
        try { base.OnDestroyed(); }
        finally { remaining.Clear(); }
    }

    internal static void Configure(RegistrationPlan plan)
    {
        ModuleStatReader.Register<IFurnaceModule>(plan, new("ps", "module_stat_reader", "furnace"),
            static module => new(0, module.EfficiencyPercent, 0), priority: 40);
        plan.OnRegister(BuiltInFlows.Items, Register);
    }
    private static void Register(ItemWriter writer)
    {
        void Feed(string id, FurnaceFeedKind kind)
        {
            var feed = new FurnaceFeed(kind);
            writer.Items.Get(StockItem.Item(id)).Extend(b => b.Add<IFurnaceFeed>(feed));
        }
        Feed("scrap_metal", FurnaceFeedKind.Scrap); Feed("common_ore", FurnaceFeedKind.Ore); Feed("junk", FurnaceFeedKind.Junk);
        Feed("flux_agent", FurnaceFeedKind.Flux); Feed("advanced_flux_agent", FurnaceFeedKind.ReusableFlux);
        var blast = new FurnaceModule(true); var recycle = new FurnaceModule(false);
        writer.Items.Get(StockItem.Item("furnace_module_blast")).WithModuleEffect(writer).Extend(b => b.Add<IFurnaceModule>(blast));
        StockItem.Define(writer, "furnace_module_junk", "Junk Recycling Module", 120, "Items/items_module", "long_module3",
            1, 4, b => b.Add<IFurnaceModule>(recycle), "module").WithModuleEffect(writer, 6, 4);
        var guide = new ReadableDocument(StockItem.Document("ingot_book"));
        StockItem.Define(writer, "ingot_book", "Ingot Guide", 25, "Items/items_misc", "book4", 2, 3,
            b => b.Add<ReadableDocument>(guide), "document", "protected_property", "dossier_item");
        writer.SetWindowBuilder(StockItem.Item("ingot_book"), ItemDocumentWindow.FromItem);
        var id = StockItem.Item("furnace");
        var definition = new FurnaceDefinition(id, ShapeGrid.Rectangle(3, 3), (b, d) =>
        {
            var furnace = new Furnace(d, b);
            furnace.Bind(b, new(FarmPanel.Socket(0), null, FarmPanel.Battery, FarmPanel.Power),
                new(Modules, "mech_furnace_label_module"), new(Input, "mech_furnace_label_input"),
                new(Output, "mech_furnace_label_output"), new(FarmPanel.Socket(ManualSlot), "mech_hydroponic_label_note", FarmPanel.Note, FarmPanel.NoteIcon));
            b.Add<IUnplacedItemContents>(furnace.remaining);
        });
        Register(writer, definition, "Furnace", 200, "Items/items_tool2", "furnace");
    }
}
