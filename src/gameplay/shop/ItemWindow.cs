using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Shop;

/// <summary>Build the view for the actual item being opened. Invoked on the UI thread.</summary>
public delegate ItemWindowContent ItemWindowBuilder(IGameItem item);

public interface IItemWindow : IItemComponent
{
    ItemWindowContent Build(IGameItem item);
}

/// <summary>An item's content controls that can also be opened as part of a storage preset.</summary>
public interface IItemContentWindow : IItemWindow
{
    bool IsAvailable(IGameItem item);
}

/// <summary>Register as the item's IItemWindow to open the tool's current result after a successful use.</summary>
public interface ITargetToolWindow : IItemWindow
{
    /// <summary>Whether this tool has a current result that its window can display.</summary>
    bool HasResult(IGameItem tool);
}

/// <summary>A contextual interaction hint for an item with a window.</summary>
public interface IItemWindowHint : IItemComponent { ItemInfoEntry Hint { get; } }

/// <summary>Content tab selections owned by an item, including while its window is closed.</summary>
public interface IItemContentTabs : IItemComponent
{
    int GroupCount { get; }
    int Selected(int group);
    void Select(int group, int index);
}

public abstract class ItemWindowContent
{
    private protected ItemWindowContent() { }
    public bool OpenBesideItem { get; set; } = true;
    /// <summary>When true, the window may be opened read-only on customer stock without granting mutating actions.</summary>
    public bool ReadOnly { get; set; }
}

/// <summary>Open the component's own window in the scene's public window host.</summary>
public sealed class ItemHostedWindow : ItemWindowContent
{
    public Scenes.IWindow Window { get; }
    public ItemHostedWindow(Scenes.IWindow window, bool readOnly = false)
    {
        Window = window ?? throw new ArgumentNullException(nameof(window));
        ReadOnly = readOnly;
    }
}

/// <summary>Open one registered scene window shared by all copies of an item.</summary>
public sealed class ItemServiceWindow : ItemWindowContent
{
    public ResourceId Id { get; }
    public ItemServiceWindow(ResourceId id)
    {
        if (id.Kind != "window") throw new ArgumentException("Expected a window resource.", nameof(id));
        Id = id;
        OpenBesideItem = false;
    }
}

/// <summary>The standard interactive slot view. The layout describes the owning item's storage.</summary>
public sealed class ItemInventoryWindow : ItemWindowContent
{
    /// <summary>Called after a new inventory window mounts successfully.</summary>
    public Action Opened { get; set; }
    public Func<bool> KeepOpen { get; set; }
    public IItemInventoryPanel Layout { get; }
    public IItemCommands Commands { get; }
    public Func<string, string> Localize { get; }

    public MachineSectionBuilder Body { get; }
    public bool SectionFrames { get; }

    public ItemInventoryWindow(IItemInventoryPanel layout, IItemCommands commands = null, Func<string, string> localize = null)
        : this(layout, commands, localize, null) { }

    public ItemInventoryWindow(IItemInventoryPanel layout, IItemCommands commands, Func<string, string> localize, MachineSectionBuilder body,
        bool? sectionFrames = null)
    {
        OpenBesideItem = false;
        ReadOnly = true;
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        Commands = commands;
        Localize = localize;
        Body = body;
        SectionFrames = sectionFrames ?? layout is IMachineInventoryPanel;
        if (body == null && layout is IMachineInventoryPanel machine)
        {
            var row = MachineSection.Standard(machine, commands);
            Body = controls => controls.SectionRow(row);
        }
        else if (body == null && commands == null && layout.SectionCount == 1 && layout.SectionTitleKey(0) == null)
            Body = controls => controls.Slots(0);
    }

    public static ItemWindowContent FromItem(IGameItem item)
    {
        if (item.Storage is ILockableStorage { IsLocked: true }) return null;
        if (!item.TryGet<IItemInventoryPanel>(out var layout))
        {
            if (item.Storage is not IItemGridStorage grid) return null;
            layout = new GridInventoryPanel(grid);
        }
        item.TryGet<IItemCommands>(out var commands);
        return new ItemInventoryWindow(layout, commands);
    }
}

/// <summary>A document using an installed page set.</summary>
public sealed class ItemDocumentWindow : ItemWindowContent
{
    public ResourceId PageSet { get; }
    public Func<IGameItem,(string Body,string Signature)> ReadText { get; }
    public Func<IGameItem,string> ReadTitle { get; }
    /// <summary>Optional resolver mapping (zero-based page index, active locale) to an override sprite resource ID.</summary>
    public Func<int, string, ResourceId?> ResolvePageSprite { get; set; }
    public ItemDocumentWindow(ResourceId pageSet, Func<IGameItem,(string Body,string Signature)> readText = null,
        Func<IGameItem,string> readTitle = null)
    {
        if (pageSet.Kind != "document") throw new ArgumentException("Expected a document resource.", nameof(pageSet));
        ReadOnly = true;
        PageSet = pageSet;
        ReadText = readText;
        ReadTitle = readTitle;
    }
    public static ItemWindowContent FromItem(IGameItem item)
    {
        var document = item.Get<ReadableDocument>();
        return new ItemDocumentWindow(document.PageSet,document.ReadText,document.ReadTitle);
    }
}

/// <summary>The host provides navigation and a clean page surface on each turn. Page indices start at zero.</summary>
public sealed class ItemPageWindow : ItemWindowContent
{
    public int PageCount { get; }
    public Action<RectTransform, int> Draw { get; }
    /// <summary>When true, mounts the author's drawn sheet directly without wrapping it in vanilla's notebook frame.</summary>
    public bool CustomFrame { get; set; }
    public ItemPageWindow(int pageCount, Action<RectTransform, int> draw)
    {
        if (pageCount < 1) throw new ArgumentOutOfRangeException(nameof(pageCount));
        ReadOnly = true;
        PageCount = pageCount;
        Draw = draw ?? throw new ArgumentNullException(nameof(draw));
    }
}

/// <summary>Custom Unity controls inside a draggable item window. The host owns and destroys its subtree.</summary>
public sealed class ItemPanelWindow : ItemWindowContent
{
    public WindowElement Content { get; }
    /// <summary>When true, mounts the custom panel without the default outer machinery frame and titlebar.</summary>
    public bool Frameless { get; set; }
    public ItemPanelWindow(WindowElement content) => Content = content ?? throw new ArgumentNullException(nameof(content));

    public int Width { get; }
    public int Height { get; }
    public Action<RectTransform> Mount { get; }
    public ItemPanelWindow(int width, int height, Action<RectTransform> mount)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        Width = width;
        Height = height;
        Mount = mount ?? throw new ArgumentNullException(nameof(mount));
    }
}

public static class ItemWindows
{
    internal class Binding : IItemWindow, ISharableComponent
    {
        private readonly ItemWindowBuilder build;
        internal Binding(ItemWindowBuilder build) => this.build = build ?? throw new ArgumentNullException(nameof(build));
        public virtual ItemWindowContent Build(IGameItem item) => build(item);
    }

    private sealed class ContentWindow : Binding, IItemContentWindow
    {
        private readonly Predicate<IGameItem> available;
        internal ContentWindow(ItemWindowBuilder build, Predicate<IGameItem> available) : base(build) => this.available = available;
        public bool IsAvailable(IGameItem item) => available?.Invoke(item) != false;
        public override ItemWindowContent Build(IGameItem item) => IsAvailable(item) ? base.Build(item) : null;
    }

    public static void SetContentWindowBuilder(this ItemWriter writer, ResourceId target, ItemWindowBuilder build, Predicate<IGameItem> available = null) =>
        writer.SetSharedComponent<IItemWindow>(target, new ContentWindow(build,available));

    private sealed class ResultWindow : ITargetToolWindow, ISharableComponent
    {
        private readonly Func<IGameItem,bool> available;
        private readonly ItemWindowBuilder build;
        internal ResultWindow(Func<IGameItem,bool> available, ItemWindowBuilder build)
        { this.available = available ?? throw new ArgumentNullException(nameof(available)); this.build = build ?? throw new ArgumentNullException(nameof(build)); }
        public bool HasResult(IGameItem tool) => available(tool);
        public ItemWindowContent Build(IGameItem tool) => available(tool) ? build(tool) : null;
    }

    public static void SetTargetWindowBuilder(this ItemWriter writer, ResourceId target, Func<IGameItem,bool> hasResult, ItemWindowBuilder build) =>
        writer.SetSharedComponent<IItemWindow>(target, new ResultWindow(hasResult, build));

    /// <summary>Set the double-click view for one registered item in this batch. Later writes replace earlier ones.</summary>
    public static void SetWindowBuilder(this ItemWriter writer, ResourceId target, ItemWindowBuilder build) =>
        writer.SetSharedComponent<IItemWindow>(target, new Binding(build));

    public static void SetWindowBuilder<T>(this ItemWriter writer, ResourceId target, T template) where T : class, IItemWindow, ISharableComponent =>
        writer.SetSharedComponent<IItemWindow>(target, template);

    /// <summary>Query the currently registered window without constructing it.</summary>
    public static bool CanOpen(IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || item.Storage is ILockableStorage { IsLocked: true }) return false;
        if (item.TryGet<IItemWindow>(out var window)) return window switch
        {
            IItemContentWindow content => content.IsAvailable(item),
            ITargetToolWindow report => report.HasResult(item),
            _ => true
        };
        return item.TryGet<ReadableDocument>(out _) || item.Storage is IItemGridStorage || item.TryGet<IItemInventoryPanel>(out _);
    }

    /// <summary>Resolve an explicit builder or the standard view of an inventory or readable document.</summary>
    public static ItemWindowContent Build(IGameItem item)
    {
        if (item.Storage is ILockableStorage { IsLocked: true }) return null;
        if (item.TryGet<IItemWindow>(out var window)) return window.Build(item);
        var inventory = ItemInventoryWindow.FromItem(item);
        if (inventory != null) return inventory;
        return item.TryGet<ReadableDocument>(out var document) ? new ItemDocumentWindow(document.PageSet, document.ReadText) : null;
    }
}
