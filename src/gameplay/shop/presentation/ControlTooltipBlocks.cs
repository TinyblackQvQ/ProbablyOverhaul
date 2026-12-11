using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>Canonical control IDs for shop scene fixtures and public control tooltip binding.</summary>
public static class ShopControls
{
    public static readonly ResourceId Bell = Id("bell");
    public static readonly ResourceId Dismiss = Id("dismiss");
    public static readonly ResourceId Shutter = Id("shutter");
    public static readonly ResourceId Door = Id("door");
    public static readonly ResourceId Bed = Id("bed");
    public static readonly ResourceId Calendar = Id("calendar");
    public static readonly ResourceId Tablet = Id("tablet");
    public static readonly ResourceId Transfer = Id("transfer");
    public static readonly ResourceId Waiting = Id("waiting");
    public static readonly ResourceId PC = Id("pc");
    public static readonly ResourceId Magnifier = Id("magnifier");
    public static readonly ResourceId Shotgun = Id("shotgun");
    public static readonly ResourceId Trash = Id("trash");
    public static readonly ResourceId Dossier = Id("dossier");
    public static readonly ResourceId Tapes = Id("tapes");
    public static readonly ResourceId Faucet = Chemistry.ShopWaterSupply.Fixture;
    public static readonly ResourceId Drain = Chemistry.ShopWaterSupply.DrainFixture;
    public static readonly ResourceId VendingMachine = new(ResourceId.VanillaSource, "item", "vending_machine");
    public static readonly ResourceId VendingFountain = new(ResourceId.VanillaSource, "item", "vending_fountain");

    private static ResourceId Id(string name) => new(ResourceId.VanillaSource, "control", name);

    /// <summary>Create a control identifier under an external mod namespace.</summary>
    public static ResourceId Control(string source, string name) => new(source, "control", name);

    /// <summary>Attach hover tooltip tracking to a custom scene control inside an active shop scene.</summary>
    public static void BindTooltip(Unity.UnityShopScene scene, GameObject target, ResourceId controlId, Func<ShopSession, string> defaultText = null)
    {
        if (scene == null) throw new ArgumentNullException(nameof(scene));
        if (target == null) throw new ArgumentNullException(nameof(target));
        scene.BindControlTooltip(target, controlId, defaultText);
    }
}

/// <summary>Ordered section contributed to hovered shop scene controls (calendar, vending fixtures, counter controls).</summary>
public class ControlTooltipBlockDefinition : IOrderedTooltipBlock
{
    public ResourceId Id { get; }
    public int Order { get; set; }
    public bool Enabled { get; set; } = true;
    public IList<ResourceId> Before { get; } = new List<ResourceId>();
    public IList<ResourceId> After { get; } = new List<ResourceId>();
    public Action<ControlTooltipContext, IItemInfoWriter> Write { get; set; }

    public ControlTooltipBlockDefinition(ResourceId id, int order, Action<ControlTooltipContext, IItemInfoWriter> write)
    {
        if (id.Kind != "control_tooltip_block" || string.IsNullOrEmpty(id.Id))
            throw new ArgumentException("Expected a control_tooltip_block resource ID.", nameof(id));
        Id = id;
        Order = order;
        Write = write ?? throw new ArgumentNullException(nameof(write));
    }
}

/// <summary>Read-only context and placement overrides passed to each registered control tooltip block while hovering a shop scene control.</summary>
public class ControlTooltipContext
{
    private readonly Func<string, float> measureWidth;

    public ShopSession Shop { get; }
    public ResourceId ControlId { get; }
    public IGameItem FacilityItem { get; }
    public string DefaultText { get; }
    public ItemInfoModifiers Modifiers { get; }
    public float ScrollDelta { get; }
    public bool ScrollConsumed { get; private set; }
    public float MaxWidth { get; }

    /// <summary>When true, positions the tooltip relative to the pointer instead of the fixed scene control anchor.</summary>
    public bool FollowPointer { get; set; }

    /// <summary>Pointer offset used when <see cref="FollowPointer"/> is true.</summary>
    public Vector2 PointerOffset { get; set; }

    /// <summary>Caller-supplied monotonic or content-derived version used to trigger layout rebinding while hovering the same control.</summary>
    public int Version { get; set; }

    public ControlTooltipContext(ShopSession shop, ResourceId controlId, string defaultText = null,
        ItemInfoModifiers modifiers = ItemInfoModifiers.None, float scrollDelta = 0f,
        float maxWidth = float.PositiveInfinity, Func<string, float> measureWidth = null,
        Vector2 defaultPointerOffset = default)
    {
        Shop = shop ?? throw new ArgumentNullException(nameof(shop));
        ControlId = controlId;
        DefaultText = defaultText;
        Modifiers = modifiers;
        ScrollDelta = scrollDelta;
        MaxWidth = maxWidth > 0 ? maxWidth : float.PositiveInfinity;
        this.measureWidth = measureWidth;
        PointerOffset = defaultPointerOffset == default ? new Vector2(32, 0) : defaultPointerOffset;
        FacilityItem = shop.TryGet<ShopFacilities>(out var facilities) && facilities.TryGet(controlId, out var facility) ? facility : null;
    }

    public void ConsumeScroll() => ScrollConsumed = true;

    public float MeasureWidth(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        return measureWidth != null ? measureWidth(text) : text.Length * 7f;
    }
}

public readonly struct ControlTooltipBuildResult
{
    public ItemInfo Info { get; }
    public bool FollowPointer { get; }
    public Vector2 PointerOffset { get; }
    public int Version { get; }
    public bool ScrollConsumed { get; }
    internal string PlainHint { get; }

    internal ControlTooltipBuildResult(ItemInfo info, bool followPointer, Vector2 pointerOffset, int version, bool scrollConsumed, string plainHint)
    {
        Info = info;
        FollowPointer = followPointer;
        PointerOffset = pointerOffset;
        Version = version;
        ScrollConsumed = scrollConsumed;
        PlainHint = plainHint;
    }
}

/// <summary>Built-in scene control hover tooltip block registry and builder.</summary>
public static class ControlTooltipBlocks
{
    public static readonly ResourceId Default = new(ResourceId.VanillaSource, "control_tooltip_block", "default");

    private sealed class ListWriter : IItemInfoWriter
    {
        internal readonly List<ItemInfoEntry> Entries = new();
        public void Add(ItemInfoEntry entry)
        {
            if (!string.IsNullOrEmpty(entry.Text) || entry.Presentation != null) Entries.Add(entry);
        }
    }

    internal static IReadOnlyList<ControlTooltipBlockDefinition> Defaults { get; } = CreateDefaults();

    private static IReadOnlyList<ControlTooltipBlockDefinition> CreateDefaults() => Array.AsReadOnly(new[]
    {
        new ControlTooltipBlockDefinition(Default, 100, static (ctx, writer) =>
        {
            if (!string.IsNullOrEmpty(ctx.DefaultText))
                writer.Add(new ItemInfoEntry(ctx.DefaultText));
        })
    });

    internal static FlowOrdering DefineFlow(RegistrationPlan plan) =>
        plan.Define(BuiltInFlows.ControlTooltipBlocks, static () => new BlockCatalogue());

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.ControlTooltipBlocks, static writer =>
        {
            foreach (var block in CreateDefaults()) writer.Register(block);
        });
    }

    public static ControlTooltipBuildResult Build(ShopSession shop, ResourceId controlId, string defaultText = null,
        IReadOnlyList<ControlTooltipBlockDefinition> blocks = null,
        ItemInfoModifiers modifiers = ItemInfoModifiers.None, float scrollDelta = 0f,
        float maxWidth = float.PositiveInfinity, Func<string, float> measureWidth = null,
        Vector2 defaultPointerOffset = default)
    {
        if (shop == null) return default;
        var active = blocks ?? shop.Catalog.Results.Get(BuiltInFlows.ControlTooltipBlocks) ?? Defaults;
        if (active == null || active.Count == 0) return default;
        var context = new ControlTooltipContext(shop, controlId, defaultText, modifiers, scrollDelta, maxWidth, measureWidth, defaultPointerOffset);
        var writer = new ListWriter();
        for (int i = 0; i < active.Count; i++)
        {
            var block = active[i];
            if (block != null && block.Enabled) block.Write?.Invoke(context, writer);
        }
        var entries = writer.Entries;
        var info = entries.Count == 0 ? default : new ItemInfo(entries.ToArray());
        string plainHint = entries.Count == 1 && entries[0].Presentation == null && entries[0].Title == null && !entries[0].Gauge.HasValue
            ? entries[0].Text : null;
        return new ControlTooltipBuildResult(info, context.FollowPointer, context.PointerOffset, context.Version, context.ScrollConsumed, plainHint);
    }

    private sealed class BlockCatalogue : IContentFlowHandler<DefinitionWriter<ControlTooltipBlockDefinition>, PublishedDefinitions<ControlTooltipBlockDefinition>>
    {
        private readonly Dictionary<ResourceId, ControlTooltipBlockDefinition> entries = new();
        public DefinitionWriter<ControlTooltipBlockDefinition> OpenWriter(ContentContext context) =>
            new(context, def => entries[def.Id] = def, null);
        public PublishedDefinitions<ControlTooltipBlockDefinition> Complete() => TooltipBlocks.SortAndPublish(entries);
    }
}
