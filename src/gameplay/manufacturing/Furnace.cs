using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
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

internal sealed class Furnace : ProcessingWorkstation
{
    private static readonly SlotGrid input = new(36, 9, 6), output = new(90, 9, 6);
    private const int manual = 144;
    private static readonly Resources.ResourceId note = StockItem.Item("postit"), ingot = StockItem.Item("metal_ingot"), scrap = StockItem.Item("scrap_metal");
    private readonly PendingSlotItems<int> remaining = new();
    private int retryVersion;
    private sealed class Module : IFurnaceModule, ISharableComponent
    {
        public bool Blast { get; }
        public bool RecyclesJunk => !Blast;
        public int EfficiencyPercent => Blast ? -100 : 0;
        internal Module(bool blast) => Blast = blast;
    }

    private Furnace(WorkstationDefinition def, ItemBuilder b)
        : base(def, b.Factory, manual + 1, Accepts, null, null, true, Modules, input, output) => PreferredOutput = output;
    private static bool Accepts(IGameItem item, int slot)
    {
        if (slot == 0) return item.TryGet<IItemPower>(out _);
        if (slot == manual) return item.Definition.Id.Equals(note);
        if (Modules.ContainsIndex(slot)) return item.TryGet<IMachineModule>(out _) || item.TryGet<IFurnaceModule>(out _);
        return input.ContainsIndex(slot) && (item.TryGet<IFurnaceFeed>(out _) || item.TryGet<IGridAccessory>(out _)) ||
            output.ContainsIndex(slot) && item.TryGet<IGridAccessory>(out _);
    }
    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (!base.CanPutItem(item, index, rotation, side)) return false;
        if (!input.ContainsIndex(index) || !item.TryGet<IFurnaceFeed>(out var feed) || feed.Kind != FurnaceFeedKind.Junk) return true;
        foreach (var part in Storage.Contents)
            if (Modules.ContainsIndex(part.OriginIndex) && part.Item.TryGet<IFurnaceModule>(out var m) && m.RecyclesJunk) return true;
        return false;
    }
    protected override bool AcceptsStoredItem(IGameItem item, int index) => output.ContainsIndex(index) || Accepts(item, index);
    public override bool IsSocketSlot(int index) => index == 0 || index == manual;
    private int Space(IGameItem item)
    {
        for (int y = 0; y < output.Height; y++)
            for (int x = 0; x < output.Width; x++)
                if (Storage.CanPutGrid(item, output, x, y, item.Shape.Rotation)) return y * output.Width + x;
        return -1;
    }
    private bool Deliver(int _, IGameItem item)
    {
        int space = Space(item);
        return space >= 0 && Storage.TryPutGrid(item, output, space % output.Width, space / output.Width, item.Shape.Rotation) ||
            HopperRoutes.TryOverflow(Owner, Storage, output, item) || Owner.FindHolder<IItemOverflowDestination>()?.TryPlaceOverflow(item) == true;
    }
    private void Flush()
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
    private static int Cost(ModuleStats stats) => (int)Math.Clamp(8 - 8L * stats.Efficiency / 100, 0, int.MaxValue);
    public override int PowerDraw
    {
        get
        {
            ModuleStats stats = default;
            bool blast = false, recycle = false;
            foreach (var p in Storage.Contents)
                if (Modules.ContainsIndex(p.OriginIndex)) AddModule(p.Item, ref stats, ref blast, ref recycle);
            return Cost(stats);
        }
    }
    public override bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (Busy || At(0) == null) return false;
        Busy = true;
        try
        {
            if (remaining.Count > 0) { Flush(); if (remaining.Count > 0) return false; }
            var scraps = new List<IGameItem>();
            var ores = new List<IGameItem>();
            var junk = new List<IGameItem>();
            IGameItem flux = null, reusableFlux = null;
            bool blast = false, recycle = false;
            ModuleStats stats = default;
            foreach (var p in Storage.Contents)
            {
                if (Modules.ContainsIndex(p.OriginIndex))
                {
                    AddModule(p.Item, ref stats, ref blast, ref recycle);
                }
                else if (input.ContainsIndex(p.OriginIndex) && p.Item.TryGet<IFurnaceFeed>(out var feed))
                    switch (feed.Kind)
                    {
                        case FurnaceFeedKind.Scrap: scraps.Add(p.Item); break;
                        case FurnaceFeedKind.Ore: ores.Add(p.Item); break;
                        case FurnaceFeedKind.Junk: junk.Add(p.Item); break;
                        case FurnaceFeedKind.Flux: flux ??= p.Item; break;
                        case FurnaceFeedKind.ReusableFlux: reusableFlux ??= p.Item; break;
                    }
            }
            int need = blast ? 3 : 2;
            bool smelt = scraps.Count + ores.Count >= need;
            if (!smelt && (!recycle || junk.Count < 6)) return false;
            int cost = Cost(stats);
            if (!Powered(cost)) return false;
            int boost = stats.Quality / 100 - (blast ? 1 : 0);
            bool consumeFlux = smelt && boost < 1 && reusableFlux == null && flux != null;
            if ((consumeFlux || reusableFlux != null) && boost < 1) boost = 1;
            int purity = (int)Math.Clamp((long)MetalPurity.Low + 2 * Math.Min(need, ores.Count) / need + boost,
                (int)MetalPurity.VeryLow, (int)MetalPurity.Perfect);
            int count = smelt ? blast ? 2 : 1 : 4;
            var products = new IGameItem[count];
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var product = products[i] = Factory.Create(smelt ? ingot : scrap);
                    if (smelt) product.Get<IMetalMaterial>().Purity = (MetalPurity)purity;
                    if (i == 0 && Space(product) < 0) return false;
                }
                if (!Draw(cost)) return false;
                foreach (var product in products) remaining.Add(0, product);
                if (consumeFlux) flux.Destroy();
                if (smelt)
                {
                    scraps.AddRange(ores);
                    for (int i = 0; i < need; i++) scraps[scraps.Count-1-i].Destroy();
                }
                else for (int i = 0; i < 6; i++) junk[i].Destroy();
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
        var blast = new Module(true); var recycle = new Module(false);
        writer.Items.Get(StockItem.Item("furnace_module_blast")).WithModuleEffect(writer).Extend(b => b.Add<IFurnaceModule>(blast));
        StockItem.Define(writer, "furnace_module_junk", "Junk Recycling Module", 120, "Items/items_module", "long_module3",
            1, 4, b => b.Add<IFurnaceModule>(recycle), "module").WithModuleEffect(writer, 6, 4);
        var guide = new ReadableDocument(StockItem.Document("ingot_book"));
        StockItem.Define(writer, "ingot_book", "Ingot Guide", 25, "Items/items_misc", "book4", 2, 3,
            b => b.Add<ReadableDocument>(guide), "document", "protected_property", "dossier_item");
        writer.SetWindowBuilder(StockItem.Item("ingot_book"), ItemDocumentWindow.FromItem);
        var id = StockItem.Item("furnace");
        var definition = new WorkstationDefinition(id, ShapeGrid.Rectangle(3, 3), (b, d) =>
        {
            var furnace = new Furnace(d, b);
            furnace.Bind(b, new(FarmPanel.Socket(0), null, FarmPanel.Battery, FarmPanel.Power),
                new(Modules, "mech_furnace_label_module"), new(input, "mech_furnace_label_input"),
                new(output, "mech_furnace_label_output"), new(FarmPanel.Socket(manual), "mech_hydroponic_label_note", FarmPanel.Note, FarmPanel.NoteIcon));
            b.Add<IUnplacedItemContents>(furnace.remaining);
        });
        Register(writer, definition, "Furnace", 200, "Items/items_tool2", "furnace");
    }
}
