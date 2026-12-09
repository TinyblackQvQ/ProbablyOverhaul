using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;

namespace ProbablyOverhaul.Presentation;

internal interface IOrderedTooltipBlock : IContentDefinition
{
    int Order { get; }
    bool Enabled { get; }
    IList<ResourceId> Before { get; }
    IList<ResourceId> After { get; }
}

/// <summary>Ordered section contributed to item tooltips and hover summaries.</summary>
public class TooltipBlockDefinition : IOrderedTooltipBlock
{
    private ResourceId? section;

    public ResourceId Id { get; }
    public int Order { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>Optional semantic section ID (see <see cref="TooltipSections"/>) consumed by structured tooltip presenters.</summary>
    public ResourceId? Section
    {
        get => section;
        set
        {
            if (value is { } id && (id.Kind != TooltipSections.Kind || string.IsNullOrEmpty(id.Id)))
                throw new ArgumentException("Expected a tooltip_section resource ID.", nameof(value));
            section = value;
        }
    }
    public IList<ResourceId> Before { get; } = new List<ResourceId>();
    public IList<ResourceId> After { get; } = new List<ResourceId>();
    public Action<TooltipBlockContext, IItemInfoWriter> Write { get; set; }

    public TooltipBlockDefinition(ResourceId id, int order, Action<TooltipBlockContext, IItemInfoWriter> write)
    {
        if (id.Kind != "tooltip_block" || string.IsNullOrEmpty(id.Id))
            throw new ArgumentException("Expected a tooltip_block resource ID.", nameof(id));
        Id = id;
        Order = order;
        Write = write ?? throw new ArgumentNullException(nameof(write));
    }
}

/// <summary>Ordered section contributed to counter visitor hover tooltips.</summary>
public class CustomerTooltipBlockDefinition : IOrderedTooltipBlock
{
    public ResourceId Id { get; }
    public int Order { get; set; }
    public bool Enabled { get; set; } = true;
    public IList<ResourceId> Before { get; } = new List<ResourceId>();
    public IList<ResourceId> After { get; } = new List<ResourceId>();
    public Action<CustomerTooltipContext, IItemInfoWriter> Write { get; set; }

    public CustomerTooltipBlockDefinition(ResourceId id, int order, Action<CustomerTooltipContext, IItemInfoWriter> write)
    {
        if (id.Kind != "customer_tooltip_block" || string.IsNullOrEmpty(id.Id))
            throw new ArgumentException("Expected a customer_tooltip_block resource ID.", nameof(id));
        Id = id;
        Order = order;
        Write = write ?? throw new ArgumentNullException(nameof(write));
    }
}

/// <summary>Read-only context passed to each registered customer tooltip block while hovering a counter visitor.</summary>
public class CustomerTooltipContext
{
    public ShopSession Shop { get; }
    public ShopVisit Visit { get; }
    public ItemInfoModifiers Modifiers { get; }
    public bool IsExpanded => (Modifiers & ItemInfoModifiers.Expand) != 0;

    public CustomerTooltipContext(ShopSession shop, ShopVisit visit, ItemInfoModifiers modifiers = ItemInfoModifiers.None)
    {
        Shop = shop ?? throw new ArgumentNullException(nameof(shop));
        Visit = visit ?? throw new ArgumentNullException(nameof(visit));
        Modifiers = modifiers;
    }
}

/// <summary>Built-in customer hover tooltip block registry and headless builder.</summary>
public static class CustomerTooltipBlocks
{
    private sealed class ListWriter : IItemInfoWriter
    {
        internal readonly List<ItemInfoEntry> Entries = new();
        public void Add(ItemInfoEntry entry) { if (entry.Text != null) Entries.Add(entry); }
    }

    internal static FlowOrdering DefineFlow(RegistrationPlan plan) =>
        plan.Define(BuiltInFlows.CustomerTooltipBlocks, static () => new BlockCatalogue());

    internal static void Configure(RegistrationPlan plan) =>
        plan.OnRegister(BuiltInFlows.CustomerTooltipBlocks, static _ => { });

    public static ItemInfo Build(ShopSession shop, ShopVisit visit,
        IReadOnlyList<CustomerTooltipBlockDefinition> blocks = null,
        ItemInfoModifiers modifiers = ItemInfoModifiers.None)
    {
        if (shop == null || visit == null) return default;
        var active = blocks ?? shop.Catalog.Results.Get(BuiltInFlows.CustomerTooltipBlocks);
        if (active == null || active.Count == 0) return default;
        var context = new CustomerTooltipContext(shop, visit, modifiers);
        var writer = new ListWriter();
        for (int i = 0; i < active.Count; i++)
        {
            var block = active[i];
            if (block != null && block.Enabled) block.Write?.Invoke(context, writer);
        }
        return writer.Entries.Count == 0 ? default : new ItemInfo(writer.Entries.ToArray());
    }

    private sealed class BlockCatalogue : IContentFlowHandler<DefinitionWriter<CustomerTooltipBlockDefinition>, PublishedDefinitions<CustomerTooltipBlockDefinition>>
    {
        private readonly Dictionary<ResourceId, CustomerTooltipBlockDefinition> entries = new();
        public DefinitionWriter<CustomerTooltipBlockDefinition> OpenWriter(ContentContext context) =>
            new(context, def => entries[def.Id] = def, null);
        public PublishedDefinitions<CustomerTooltipBlockDefinition> Complete() => TooltipBlocks.SortAndPublish(entries);
    }
}

/// <summary>Read-only context passed to each registered tooltip block during tooltip construction.</summary>
public class TooltipBlockContext
{
    private readonly ShopItemInfoRows host;

    internal TooltipBlockContext(ShopItemInfoRows host) => this.host = host;

    public IGameItem Item { get; private set; }
    public ItemInfoView View { get; private set; }
    public ItemPossession Viewer { get; private set; }
    public bool IsUnpaid { get; private set; }
    public ShopSession Shop { get; private set; }
    public ItemInfoModifiers Modifiers { get; private set; }
    public ItemPossession ItemPossession => Item?.Components.Possession;
    public Components.IComponentHost ItemOwner => Item?.Components.Possession?.Owner;
    public Components.IComponentHost ViewerOwner => Viewer?.Owner;
    public bool IsOwnedByViewer => Item != null && Viewer != null && !IsUnpaid && Viewer.Contains(Item);
    public bool IsExpanded => (Modifiers & ItemInfoModifiers.Expand) != 0;
    public bool IncludeItemText { get; private set; }
    public float MaxWidth { get; private set; } = float.PositiveInfinity;
    public float FontSize => Visuals != null && Visuals.TooltipFontSize > 0f ? Visuals.TooltipFontSize : 12f;
    public float ScrollDelta { get; private set; }
    public bool ScrollConsumed { get; private set; }
    public ItemInfo Extra { get; private set; }
    public bool HasProviders { get; set; }

    internal bool Rebind { get; private set; }
    internal float UnscaledTime { get; private set; }
    internal ShopViewResources Visuals { get; private set; }
    internal Func<string, float> MeasureWidthDelegate { get; private set; }

    internal void Bind(IGameItem item, ItemInfoView view, ItemPossession viewer, bool isUnpaid, ShopSession shop,
        ItemInfoModifiers modifiers, bool includeItemText, float maxWidth, Func<string, float> measureWidth,
        ItemInfo extra, bool rebind, float unscaledTime, ShopViewResources visuals, float scrollDelta = 0f)
    {
        Item = item;
        View = view;
        Viewer = viewer;
        IsUnpaid = isUnpaid;
        Shop = shop;
        Modifiers = modifiers;
        IncludeItemText = includeItemText;
        MaxWidth = maxWidth > 0 ? maxWidth : float.PositiveInfinity;
        ScrollDelta = scrollDelta;
        ScrollConsumed = false;
        MeasureWidthDelegate = measureWidth;
        Extra = extra;
        HasProviders = false;
        Rebind = rebind;
        UnscaledTime = unscaledTime;
        Visuals = visuals;
    }

    public void ConsumeScroll() => ScrollConsumed = true;

    public float MeasureWidth(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        return MeasureWidthDelegate != null ? MeasureWidthDelegate(text) : text.Length * 7f;
    }

    public bool TryReadTitle(out string formatted)
    {
        formatted = Item != null ? host.ReadTitleText(Item, Rebind) : null;
        return !string.IsNullOrEmpty(formatted);
    }

    public bool TryReadManufacturer(out string name, out string color, out string formatted) =>
        host.TryReadManufacturerText(Item, Rebind, out name, out color, out formatted);

    public bool TryReadUnownedHint(out string formatted) =>
        host.TryReadUnownedText(IsUnpaid, Visuals, Rebind, out formatted);

    public bool TryReadPinnedHint(out string formatted) =>
        host.TryReadPinnedText(Item, Visuals, Rebind, out formatted);

    public bool TryReadCategories(out string formatted) =>
        host.TryReadCategoriesText(Item, Rebind, out formatted);

    public bool TryReadEstimatedValue(out string formatted) =>
        host.TryReadEstimatedValueText(Item, Visuals, Rebind, UnscaledTime, out formatted);

    public bool TryReadBoughtPrice(out string formatted) =>
        host.TryReadBoughtPriceText(Item, Visuals, Rebind, out formatted);

    public bool TryReadGeneScan(out ItemInfoEntry entry) =>
        host.TryReadGeneScanEntry(Item, Viewer != null && Viewer.Count(Agriculture.GeneScanner.Readout) > 0, Visuals, Rebind, out entry);

    public bool TryReadDescription(out string formatted) =>
        host.TryReadDescriptionText(Item, out formatted);

    public bool TryReadFlavor(out string formatted) =>
        host.TryReadFlavorText(Item, out formatted);

    public bool TryReadOpenHint(out ItemInfoEntry entry) =>
        host.TryReadOpenHintEntry(Item, Visuals, Rebind, out entry);

    /// <summary>Normalize framework-translated entries (such as machine status rows and animal alleles) before custom layout wrapping.</summary>
    public ItemInfoEntry PrepareEntry(ItemInfoEntry entry) => host.PrepareEntry(entry);

    /// <summary>Emit left and right on one horizontal row if their measured widths fit within <see cref="MaxWidth"/>, otherwise stack as separate rows.</summary>
    public void WriteInlineOrStacked(IItemInfoWriter output, string leftText, string rightText,
        UiTextStyle leftStyle = null, UiTextStyle rightStyle = null, float gap = 16f)
    {
        if (output == null) throw new ArgumentNullException(nameof(output));
        if (string.IsNullOrEmpty(leftText))
        {
            if (!string.IsNullOrEmpty(rightText)) output.Add(new ItemInfoEntry(rightText));
            return;
        }
        if (string.IsNullOrEmpty(rightText))
        {
            output.Add(new ItemInfoEntry(leftText));
            return;
        }
        bool fits = float.IsPositiveInfinity(MaxWidth)
            ? true
            : MeasureWidth(leftText) + gap + MeasureWidth(rightText) <= MaxWidth;
        if (fits)
        {
            output.Add(UI.SplitRow(
                UI.Text(leftText, leftStyle ?? UiTextStyle.RichLeft),
                UI.Text(rightText, rightStyle ?? UiTextStyle.RichRight)).Entry);
        }
        else
        {
            output.Add(new ItemInfoEntry(leftText));
            output.Add(new ItemInfoEntry(rightText));
        }
    }
}

/// <summary>Built-in tooltip section IDs, default section builders and dependency-ordered publishing.</summary>
public static class TooltipBlocks
{
    public static readonly ResourceId Unowned = Id("unowned");
    public static readonly ResourceId Name = Id("name");
    public static readonly ResourceId Manufacturer = Id("manufacturer");
    public static readonly ResourceId Pinned = Id("pinned");
    public static readonly ResourceId Categories = Id("categories");
    public static readonly ResourceId EstimatedValue = Id("estimated_value");
    public static readonly ResourceId BoughtPrice = Id("bought_price");
    public static readonly ResourceId Locked = Id("locked");
    public static readonly ResourceId Details = Id("details");
    public static readonly ResourceId GeneScan = Id("gene_scan");
    public static readonly ResourceId Description = Id("description");
    public static readonly ResourceId Flavor = Id("flavor");
    public static readonly ResourceId Preview = Id("preview");
    public static readonly ResourceId OpenHint = Id("open_hint");

    private static ResourceId Id(string name) => new(ResourceId.VanillaSource, "tooltip_block", name);

    internal static IReadOnlyList<TooltipBlockDefinition> Defaults { get; } = CreateDefaults();

    internal static FlowOrdering DefineFlow(RegistrationPlan plan) =>
        plan.Define(BuiltInFlows.TooltipBlocks, static () => new BlockCatalogue());

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.TooltipBlocks, writer =>
        {
            foreach (var block in CreateDefaults()) writer.Register(block);
        });
    }

    private static IReadOnlyList<TooltipBlockDefinition> CreateDefaults() => Array.AsReadOnly(new[]
    {
        new TooltipBlockDefinition(Unowned, 100, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.Item != null && ctx.TryReadUnownedHint(out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(Name, 200, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.Item != null && ctx.TryReadTitle(out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(Manufacturer, 300, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.Item != null && ctx.TryReadManufacturer(out _, out _, out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(Pinned, 400, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.Item != null && ctx.TryReadPinnedHint(out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(Categories, 500, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.Item != null && ctx.TryReadCategories(out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(EstimatedValue, 600, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.Item != null && ctx.TryReadEstimatedValue(out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(BoughtPrice, 700, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.Item != null && ctx.TryReadBoughtPrice(out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(Locked, 750, static (ctx, writer) =>
        {
            if (ctx.Item == null || ctx.View != ItemInfoView.Details || ctx.Shop == null) return;
            if (ctx.Item.Components.InventoryHolder is SlotStorage slotStorage &&
                slotStorage.Holder is IItemExportPolicy exportPolicy && !exportPolicy.CanExportItem(ctx.Item) &&
                !(ctx.Item.TryGet<Machines.IModuleFastening>(out var fastening) && fastening.Stuck))
            {
                writer.Add(new ItemInfoEntry(ctx.Shop.Text("Mechanic", "mech_tooltip_locked"), null, ItemHintStyle.Warning));
            }
            bool locksSlots = ctx.Item.TryGet<Machines.IMachineWorkProgress>(out var machineWork) && machineWork.Required > 0 ||
                ctx.Item.TryGet<Machines.IHydroponicMachine>(out _) &&
                ctx.Item.TryGet<Machines.IWorkstationAccess>(out var hydroWork) &&
                hydroWork.GetSlot(Machines.HydroponicDefinition.SeedSlot).Item?.TryGet<Machines.IItemHydroponicSeed>(out var growingSeed) == true &&
                growingSeed.IsGrowing ||
                ctx.Item.TryGet<Manufacturing.IPrintJob>(out var printer) && printer.Product != null;
            if (locksSlots)
                writer.Add(new ItemInfoEntry(ctx.Shop.Text("Mechanic", "mech_tooltip_locked_machine"), null, ItemHintStyle.Warning));
        }),
        new TooltipBlockDefinition(Details, 800, static (ctx, writer) =>
        {
            if (ctx.Item == null) return;
            if (ctx.Shop != null && ctx.View == ItemInfoView.Details)
            {
                var culture = System.Globalization.CultureInfo.CurrentCulture;
                if (ctx.Item.TryGet<Machines.IItemHydroponicSeed>(out var seed))
                {
                    var crop = seed.Crop;
                    int requiredWork = seed.IsEstablished && crop.RefruitRequired > 0 ? crop.RefruitRequired : crop.GrowthRequired;
                    writer.Add(new ItemInfoEntry(string.Format(culture, ctx.Shop.Text("Mechanic", "mech_seed_required_work"), requiredWork), null, ItemHintStyle.Progress));
                    writer.Add(new ItemInfoEntry(string.Format(culture, ctx.Shop.Text("Mechanic", "mech_seed_harvest_quantity"), crop.HarvestCount), null, ItemHintStyle.Progress));
                    writer.Add(new ItemInfoEntry(string.Format(culture, ctx.Shop.Text("Mechanic", "mech_seed_water_use_rate"), crop.WaterPerNight / 1000), null, ItemHintStyle.Progress));
                    writer.Add(new ItemInfoEntry(ctx.Shop.Texts.ForSource("ps").Bind(new ResourceId("ps", "item", "hydroponic"), "nutrient_basis",
                        "Hydroponic ratio uses mineral/pure water, while analyzers show % of total mixture volume.").Value, null, ItemHintStyle.Muted));
                }
                if (ctx.Item.TryGet<Machines.IHydroponicMachine>(out _))
                {
                    writer.Add(new ItemInfoEntry(ctx.Shop.Texts.ForSource("ps").Bind(new ResourceId("ps", "item", "hydroponic"), "nutrient_basis",
                        "Hydroponic ratio uses mineral/pure water, while analyzers show % of total mixture volume.").Value, null, ItemHintStyle.Muted));
                }
                if (ctx.Item.Components.InventoryHolder is SlotStorage { Holder: Manufacturing.Desequencer deseq } && deseq.Required > 0 &&
                    ReferenceEquals(((Machines.IWorkstationAccess)deseq).GetSlot(Manufacturing.Desequencer.Input)?.Item, ctx.Item))
                {
                    writer.Add(new ItemInfoEntry($"({deseq.Progress}/{deseq.Required})", deseq.Progress, Math.Max(1, deseq.Required), null, ItemHintStyle.Progress));
                }
            }
            var infoContext = new ItemInfoContext(ctx.Item, ctx.View, ctx.Viewer, ctx.IsUnpaid, ctx.Shop, ctx.Modifiers);
            ctx.HasProviders = ItemInformation.TryWrite(in infoContext, writer);
        }),
        new TooltipBlockDefinition(GeneScan, 900, static (ctx, writer) =>
        {
            if (ctx.TryReadGeneScan(out var entry)) writer.Add(entry);
        }),
        new TooltipBlockDefinition(Description, 1000, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.TryReadDescription(out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(Flavor, 1100, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.TryReadFlavor(out var line))
                writer.Add(new ItemInfoEntry(line));
        }),
        new TooltipBlockDefinition(Preview, 1200, static (ctx, writer) =>
        {
            if (!ctx.Extra.IsEmpty) ctx.Extra.Write(ctx.View, writer);
        }),
        new TooltipBlockDefinition(OpenHint, 1300, static (ctx, writer) =>
        {
            if (ctx.IncludeItemText && ctx.TryReadOpenHint(out var entry))
                writer.Add(entry);
        })
    });

    internal static PublishedDefinitions<T> SortAndPublish<T>(Dictionary<ResourceId, T> entries)
        where T : class, IOrderedTooltipBlock
    {
        var list = new List<T>(entries.Values);
        var byId = new Dictionary<ResourceId, int>(list.Count);
        for (int i = 0; i < list.Count; i++) byId[list[i].Id] = i;

        var edges = new List<int>[list.Count];
        var indegree = new int[list.Count];
        void AddEdge(int from, int to)
        {
            if (from == to) throw new InvalidOperationException($"Tooltip block cannot depend on itself: {list[from].Id}");
            var targets = edges[from] ??= new List<int>();
            if (!targets.Contains(to)) { targets.Add(to); indegree[to]++; }
        }

        for (int i = 0; i < list.Count; i++)
        {
            var block = list[i];
            foreach (var after in block.Before)
                if (byId.TryGetValue(after, out int target)) AddEdge(i, target);
            foreach (var before in block.After)
                if (byId.TryGetValue(before, out int source)) AddEdge(source, i);
        }

        // Propagate downstream Order constraints backward so a node constrained Before an earlier node
        // (even with a larger fallback Order) is scheduled prior to unrelated nodes after its target.
        var effectiveOrder = new int[list.Count];
        for (int i = 0; i < list.Count; i++) effectiveOrder[i] = list[i].Order;
        for (int pass = 0; pass < list.Count; pass++)
        {
            bool changed = false;
            for (int u = 0; u < list.Count; u++)
            {
                var nexts = edges[u];
                if (nexts == null) continue;
                for (int k = 0; k < nexts.Count; k++)
                {
                    int v = nexts[k];
                    if (effectiveOrder[v] < effectiveOrder[u])
                    {
                        effectiveOrder[u] = effectiveOrder[v];
                        changed = true;
                    }
                }
            }
            if (!changed) break;
        }

        var ready = new List<int>();
        for (int i = 0; i < list.Count; i++)
            if (indegree[i] == 0) ready.Add(i);

        int CompareReady(int a, int b)
        {
            int order = effectiveOrder[a].CompareTo(effectiveOrder[b]);
            if (order != 0) return order;
            order = list[a].Order.CompareTo(list[b].Order);
            if (order != 0) return order;
            order = string.CompareOrdinal(list[a].Id.FullId, list[b].Id.FullId);
            return order != 0 ? order : a.CompareTo(b);
        }

        var ordered = new Dictionary<ResourceId, T>(list.Count);
        while (ready.Count > 0)
        {
            ready.Sort(CompareReady);
            int next = ready[0];
            ready.RemoveAt(0);
            var block = list[next];
            ordered[block.Id] = block;
            if (edges[next] != null)
                foreach (int to in edges[next])
                    if (--indegree[to] == 0) ready.Add(to);
        }

        if (ordered.Count != list.Count)
            throw new InvalidOperationException("Circular Before/After dependency detected among tooltip blocks.");

        return new PublishedDefinitions<T>(ordered);
    }

    private sealed class BlockCatalogue : IContentFlowHandler<DefinitionWriter<TooltipBlockDefinition>, PublishedDefinitions<TooltipBlockDefinition>>
    {
        private readonly Dictionary<ResourceId, TooltipBlockDefinition> entries = new();
        public DefinitionWriter<TooltipBlockDefinition> OpenWriter(ContentContext context) =>
            new(context, def => entries[def.Id] = def, null);
        public PublishedDefinitions<TooltipBlockDefinition> Complete() => SortAndPublish(entries);
    }
}
