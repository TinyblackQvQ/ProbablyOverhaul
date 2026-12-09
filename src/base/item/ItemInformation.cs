using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Items;

public enum ItemInfoView { Summary, Details }

[Flags]
public enum ItemInfoModifiers
{
    None = 0,
    Expand = 1 << 0,
    Control = 1 << 1,
    Alt = 1 << 2,
    Dragging = 1 << 3
}

/// <summary>Read-only context supplied to contextual item information providers.</summary>
public readonly struct ItemInfoContext
{
    public IGameItem Item { get; }
    public ItemInfoView View { get; }
    public ItemPossession Viewer { get; }
    public bool IsUnpaid { get; }
    public IComponentHost Host { get; }
    public ItemInfoModifiers Modifiers { get; }
    public ItemPossession ItemPossession => Item?.Components.Possession;
    public IComponentHost ItemOwner => Item?.Components.Possession?.Owner;
    public IComponentHost ViewerOwner => Viewer?.Owner;
    public bool IsOwnedByViewer => Item != null && Viewer != null && !IsUnpaid && Viewer.Contains(Item);
    public bool IsExpanded => (Modifiers & ItemInfoModifiers.Expand) != 0;

    public ItemInfoContext(IGameItem item, ItemInfoView view, ItemPossession viewer = null, bool isUnpaid = false,
        IComponentHost host = null, ItemInfoModifiers modifiers = ItemInfoModifiers.None)
    {
        Item = item;
        View = view;
        Viewer = viewer;
        IsUnpaid = isUnpaid;
        Host = host;
        Modifiers = modifiers;
    }
}

/// <summary>A component can emit any number of entries, in display order, reading item, view, viewer, ownership and host context.</summary>
public interface IItemInfoProvider : IItemComponent
{
    void WriteInfo(in ItemInfoContext context, IItemInfoWriter output);
}

public interface IItemInfoWriter
{
    void Add(ItemInfoEntry entry);
}

public delegate ItemInfo ComponentInfoBuilder<in T>(T component)
    where T : class, IItemComponent;

public delegate ItemInfo ItemInfoBuilder<in T>(ItemInfoContext context, T component)
    where T : class, IItemComponent;

/// <summary>Optional presentation supplied with a row. Readers can always use its text.</summary>
public interface IItemInfoPresentation { }

/// <summary>Player-visible text with an optional heading and optional gauge in the provider's own units.</summary>
public readonly struct ItemInfoEntry
{
    public IItemInfoPresentation Presentation { get; }
    /// <summary>Optional immutable display content for the renderer, such as a prepared grid of icons.</summary>
    public object Content { get; }
    public ItemInfoView? VisibleIn { get; }
    public string Title { get; }
    public string Text { get; }
    public (double Value, double Maximum)? Gauge { get; }

    public ItemInfoEntry(string text, string title = null) : this(text, title, null) { }

    public ItemInfoEntry(string text, string title, IItemInfoPresentation presentation)
    {
        Presentation = presentation;
        Content = null;
        VisibleIn = null;
        Text = text ?? throw new ArgumentNullException(nameof(text));
        Title = title;
        Gauge = null;
    }

    public ItemInfoEntry(string text, double value, double maximum, string title = null) : this(text, value, maximum, title, null) { }

    public ItemInfoEntry(string text, double value, double maximum, string title, IItemInfoPresentation presentation)
        : this(text, title, presentation)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (!(maximum > 0) || double.IsInfinity(maximum)) throw new ArgumentOutOfRangeException(nameof(maximum));
        Gauge = (value, maximum);
    }

    private ItemInfoEntry(ItemInfoEntry entry, IItemInfoPresentation presentation, ItemInfoView? visibleIn, object content, string title)
    {
        Title = title;
        Text = entry.Text;
        Gauge = entry.Gauge;
        Presentation = presentation;
        VisibleIn = visibleIn;
        Content = content;
    }

    public ItemInfoEntry WithTitle(string title) => new(this, Presentation, VisibleIn, Content, title);
    public ItemInfoEntry WithPresentation(IItemInfoPresentation presentation) => new(this, presentation, VisibleIn, Content, Title);
    public ItemInfoEntry OnlyIn(ItemInfoView view) => new(this, Presentation, view, Content, Title);
    /// <summary>Attach the immutable content to draw. Reuse it while the displayed values remain the same.</summary>
    public ItemInfoEntry WithContent<T>(T content) where T : class => new(this, Presentation, VisibleIn, content, Title);

    internal bool HasSameOutput(ItemInfoEntry other) =>
        ReferenceEquals(Content, other.Content) && ReferenceEquals(Presentation, other.Presentation) &&
        Title == other.Title && Text == other.Text && Gauge == other.Gauge;
}

/// <summary>Declarative rows returned by a component's build function. The common one- and two-row results need no array.</summary>
public readonly struct ItemInfo
{
    private readonly ItemInfoEntry first, second;
    private readonly ReadOnlyMemory<ItemInfoEntry> rows;

    public ItemInfo(ItemInfoEntry first)
    { this.first = first; second = default; rows = default; }

    public ItemInfo(ItemInfoEntry first, ItemInfoEntry second)
    { this.first = first; this.second = second; rows = default; }

    public ItemInfo(ReadOnlyMemory<ItemInfoEntry> rows)
    { this.rows = rows; first = second = default; }

    public bool IsEmpty => first.Text == null && second.Text == null && rows.IsEmpty;

    public void Write(ItemInfoView view, IItemInfoWriter output)
    {
        WriteRow(first, view, output);
        WriteRow(second, view, output);
        foreach (var row in rows.Span) WriteRow(row, view, output);
    }

    private static void WriteRow(ItemInfoEntry row, ItemInfoView view, IItemInfoWriter output)
    {
        if (row.Text != null && (!row.VisibleIn.HasValue || row.VisibleIn.Value == view)) output.Add(row);
    }
}

internal abstract class ItemInfoRule
{
    internal abstract bool Matches(IItemComponent component);
    internal abstract ItemInfo Build(in ItemInfoContext context, IItemComponent component);
}

internal sealed class ItemInfoRule<T> : ItemInfoRule where T : class, IItemComponent
{
    private readonly ItemInfoBuilder<T> build;
    internal ItemInfoRule(ComponentInfoBuilder<T> build)
    {
        if (build == null) throw new ArgumentNullException(nameof(build));
        this.build = (_, component) => build(component);
    }
    internal ItemInfoRule(ItemInfoBuilder<T> build) =>
        this.build = build ?? throw new ArgumentNullException(nameof(build));
    internal override bool Matches(IItemComponent component) => component is T;
    internal override ItemInfo Build(in ItemInfoContext context, IItemComponent component) => build(context, (T)component);
}

internal readonly struct ItemInfoSource
{
    internal int ComponentIndex { get; }
    internal IItemComponent Component => component;
    private readonly IItemComponent component;
    private readonly ItemInfoRule rule;
    internal ItemInfoSource(int index, IItemComponent component, ItemInfoRule rule)
    { ComponentIndex = index; this.component = component; this.rule = rule; }
    internal void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (rule != null) rule.Build(in context, component).Write(context.View, output);
        else ((IItemInfoProvider)component).WriteInfo(in context, output);
    }
}

public static class ItemInformation
{
    internal static ItemInfoSource[] Bind(IItemComponent[] components, ItemInfoRule[] registered,
        List<(IItemComponent Target, IItemInfoProvider Source)> defaults)
    {
        ItemInfoSource[] sources = null;
        int count = 0;
        for (int index = 0; index < components.Length; index++)
        {
            var component = components[index];
            ItemInfoRule rule = null;
            for (int i = registered.Length - 1; i >= 0; i--)
                if (registered[i].Matches(component)) { rule = registered[i]; break; }
            IItemComponent source = component;
            if (rule == null && component is not IItemInfoProvider)
            {
                source = null;
                if (defaults != null)
                    foreach (var entry in defaults)
                        if (ReferenceEquals(entry.Target, component)) { source = entry.Source; break; }
                if (source == null) continue;
            }
            sources ??= new ItemInfoSource[components.Length];
            sources[count++] = new ItemInfoSource(index, source, rule);
        }
        if (sources == null) return Array.Empty<ItemInfoSource>();
        if (count != sources.Length) Array.Resize(ref sources, count);
        return sources;
    }

    public static void Write(IGameItem item, ItemInfoView view, IItemInfoWriter output) => TryWrite(item, view, output);

    public static void Write(in ItemInfoContext context, IItemInfoWriter output) => TryWrite(in context, output);

    /// <summary>Emit each item information row alongside the component that produced it.</summary>
    public static bool WriteAttributed(in ItemInfoContext context, Action<IItemComponent, ItemInfoEntry> emit)
    {
        if (emit == null) throw new ArgumentNullException(nameof(emit));
        var item = context.Item;
        if (item?.Lifecycle != ItemLifecycle.Alive) return false;
        item.Runtime?.RequireMainThread();
        var providers = item.Components.InfoProviders;
        if (providers.Length == 0) return false;
        var writer = new AttributedWriter(emit);
        foreach (var provider in providers)
        {
            writer.Current = provider.Component;
            provider.WriteInfo(in context, writer);
        }
        return true;
    }

    private sealed class AttributedWriter : IItemInfoWriter
    {
        private readonly Action<IItemComponent, ItemInfoEntry> emit;
        internal IItemComponent Current;
        internal AttributedWriter(Action<IItemComponent, ItemInfoEntry> emit) => this.emit = emit;
        public void Add(ItemInfoEntry entry) => emit(Current, entry);
    }

    /// <summary>Replace this component's output on this item. Pass null to restore its assembly-time builder.</summary>
    public static void SetInfoBuilder<T>(this IGameItem item, T component, ItemInfoBuilder<T> build)
        where T : class, IItemComponent
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (component == null) throw new ArgumentNullException(nameof(component));
        item.Runtime?.RequireMainThread();
        if (item.Lifecycle != ItemLifecycle.Alive) throw new InvalidOperationException("Only a live item's display can be changed.");
        item.Components.SetInfoBuilder(component, build == null ? null : new ItemInfoRule<T>(build));
    }

    // A builder can offer details even when it emits no summary rows.
    internal static bool TryWrite(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        var context = new ItemInfoContext(item, view);
        return TryWrite(in context, output);
    }

    internal static bool TryWrite(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (output == null) throw new ArgumentNullException(nameof(output));
        var item = context.Item;
        if (item?.Lifecycle != ItemLifecycle.Alive) return false;
        item.Runtime?.RequireMainThread();
        var providers = item.Components.InfoProviders;
        foreach (var provider in providers)
            provider.WriteInfo(in context, output);
        return providers.Length != 0;
    }
}
