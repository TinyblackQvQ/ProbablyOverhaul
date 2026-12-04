using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Kind of target currently under the pointer or an equipped tool.</summary>
public enum ToolTargetKind { Empty, Item, Control }

/// <summary>Uniform target descriptor passed to equippable previews, executions, and interaction events.</summary>
public readonly struct ToolTarget : IEquatable<ToolTarget>
{
    public ToolTargetKind Kind { get; }
    public IGameItem Item { get; }
    public string ControlKey { get; }
    public bool IsReadOnly { get; }

    private ToolTarget(ToolTargetKind kind, IGameItem item, string controlKey, bool isReadOnly)
    {
        Kind = kind;
        Item = item;
        ControlKey = controlKey;
        IsReadOnly = isReadOnly;
    }

    public static ToolTarget Empty => default;
    public static ToolTarget ReadOnlyEmpty => new(ToolTargetKind.Empty, null, null, true);

    public static ToolTarget ForItem(IGameItem item, bool readOnly = false) =>
        new(ToolTargetKind.Item, item ?? throw new ArgumentNullException(nameof(item)), null, readOnly);

    public static ToolTarget ForControl(string controlKey, bool readOnly = false)
    {
        if (string.IsNullOrWhiteSpace(controlKey)) throw new ArgumentException("Control key must not be empty.", nameof(controlKey));
        return new(ToolTargetKind.Control, null, controlKey, readOnly);
    }

    public bool Equals(ToolTarget other) =>
        Kind == other.Kind && ReferenceEquals(Item, other.Item) &&
        ControlKey == other.ControlKey && IsReadOnly == other.IsReadOnly;

    public override bool Equals(object obj) => obj is ToolTarget other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(
        (int)Kind,
        Item != null ? ItemReferenceComparer.Instance.GetHashCode(Item) : 0,
        ControlKey,
        IsReadOnly);

    public static bool operator ==(ToolTarget left, ToolTarget right) => left.Equals(right);
    public static bool operator !=(ToolTarget left, ToolTarget right) => !left.Equals(right);
}

/// <summary>Side-effect-free preview produced by an <see cref="IEquippable"/> for hover, highlight, and drag cues.</summary>
public readonly struct EquippablePreview
{
    public bool Allowed { get; }
    public ItemInfo Tooltip { get; }
    public bool OpensWindow { get; }

    public EquippablePreview(bool allowed, ItemInfo tooltip = default, bool opensWindow = false)
    {
        Allowed = allowed;
        Tooltip = tooltip;
        OpensWindow = opensWindow;
    }

    public static EquippablePreview Allow(ItemInfo tooltip = default, bool opensWindow = false) =>
        new(true, tooltip, opensWindow);

    public static EquippablePreview Deny(ItemInfo tooltip = default) =>
        new(false, tooltip, false);
}

/// <summary>An item that can be equipped or quick-selected, owns its hover/drag preview text, and can target items, empty space, or scene controls.</summary>
public interface IEquippable : IItemTargetTool
{
    EquippablePreview PreviewTarget(ToolTarget target);
    bool TryUseOnTarget(ToolTarget target);
}

/// <summary>Convenience base component forwarding item-only <see cref="IItemTargetTool"/> calls to <see cref="IEquippable"/>.</summary>
public abstract class EquippableComponent : ItemComponent, IEquippable
{
    public abstract EquippablePreview PreviewTarget(ToolTarget target);
    public abstract bool TryUseOnTarget(ToolTarget target);

    public virtual bool CanUseOn(IGameItem target) =>
        target != null && PreviewTarget(ToolTarget.ForItem(target)).Allowed;

    public virtual bool TryUseOn(IGameItem target) =>
        target != null && TryUseOnTarget(ToolTarget.ForItem(target));
}

public enum ItemInputResult { Pass, Block }
public enum ItemInputKind { KeyDown, KeyUp, PointerDown, PointerUp, Scroll, Text }

/// <summary>Raw input event routed to listeners on the active or hovered item.</summary>
public sealed class ItemInputEvent
{
    public IGameItem Item { get; }
    public ItemInputKind Kind { get; }
    public int KeyCode { get; }
    public string KeyName { get; }
    public char Character { get; }
    public int PointerButton { get; }
    public float ScrollDelta { get; }
    public float ScreenX { get; }
    public float ScreenY { get; }
    public bool Shift { get; }
    public bool Control { get; }
    public bool Alt { get; }
    public ToolTarget Target { get; }

    public ItemInputEvent(
        IGameItem item,
        ItemInputKind kind,
        int keyCode = 0,
        string keyName = null,
        char character = '\0',
        int pointerButton = -1,
        float scrollDelta = 0,
        float screenX = 0,
        float screenY = 0,
        bool shift = false,
        bool control = false,
        bool alt = false,
        ToolTarget target = default)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        Kind = kind;
        KeyCode = keyCode;
        KeyName = keyName;
        Character = character;
        PointerButton = pointerButton;
        ScrollDelta = scrollDelta;
        ScreenX = screenX;
        ScreenY = screenY;
        Shift = shift;
        Control = control;
        Alt = alt;
        Target = target;
    }
}

public delegate ItemInputResult ItemInputHandler(ItemInputEvent input);

public interface IItemInputListener : IItemComponent
{
    ItemInputHandlers OnInput { get; }
}

public enum ItemInteractionKind
{
    Hover,
    Click,
    RightClick,
    DoubleClick,
    LongPress,
    DragBegin,
    DragEnd,
    EquipUse
}

public enum ItemInteractionResult { Pass, Handled, Block }

/// <summary>Semantic UI interaction event dispatched before framework defaults (open window, double-click equip, context menu, drag).</summary>
public sealed class ItemInteractionEvent
{
    public IGameItem Item { get; }
    public ItemInteractionKind Kind { get; }
    public ToolTarget Target { get; }
    public int PointerButton { get; }
    public int ClickCount { get; }
    public float ScreenX { get; }
    public float ScreenY { get; }
    public bool IsReadOnly { get; }
    public bool Shift { get; }
    public bool Control { get; }
    public bool Alt { get; }

    public ItemInteractionEvent(
        IGameItem item,
        ItemInteractionKind kind,
        ToolTarget target = default,
        int pointerButton = 0,
        int clickCount = 1,
        float screenX = 0,
        float screenY = 0,
        bool isReadOnly = false,
        bool shift = false,
        bool control = false,
        bool alt = false)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        Kind = kind;
        Target = target;
        PointerButton = pointerButton;
        ClickCount = clickCount;
        ScreenX = screenX;
        ScreenY = screenY;
        IsReadOnly = isReadOnly;
        Shift = shift;
        Control = control;
        Alt = alt;
    }
}

public delegate ItemInteractionResult ItemInteractionHandler(ItemInteractionEvent interaction);

public interface IItemInteractionListener : IItemComponent
{
    ItemInteractionHandlers OnInteraction { get; }
}

internal sealed class ItemHandlerChain<THandler> where THandler : Delegate
{
    private readonly IItemOwnedComponent host;
    private THandler[] listeners = Array.Empty<THandler>();
    private bool hooked;

    internal ItemHandlerChain(IItemOwnedComponent host) =>
        this.host = host ?? throw new ArgumentNullException(nameof(host));

    internal THandler[] Snapshot => listeners;

    internal IGameItem Owner => host.Owner;

    internal void EnsureLifetimeHook()
    {
        if (!hooked && listeners.Length > 0 && host.Owner is { } owner && owner.Lifecycle != ItemLifecycle.Destroyed)
        {
            owner.Destroyed += Clear;
            hooked = true;
        }
    }

    internal void Subscribe(THandler handler)
    {
        if (handler == null) throw new ArgumentNullException(nameof(handler));
        if (host.Owner?.Lifecycle == ItemLifecycle.Destroyed)
            throw new InvalidOperationException("Cannot subscribe on a destroyed item.");
        var next = new THandler[listeners.Length + 1];
        listeners.CopyTo(next, 0);
        next[listeners.Length] = handler;
        listeners = next;
        EnsureLifetimeHook();
    }

    internal void Unsubscribe(THandler handler)
    {
        int index = Array.LastIndexOf(listeners, handler);
        if (index < 0) return;
        var next = new THandler[listeners.Length - 1];
        Array.Copy(listeners, 0, next, 0, index);
        Array.Copy(listeners, index + 1, next, index, next.Length - index);
        listeners = next;
        if (next.Length == 0 && hooked && host.Owner is { } owner)
        {
            owner.Destroyed -= Clear;
            hooked = false;
        }
    }

    private void Clear(IGameItem _)
    {
        listeners = Array.Empty<THandler>();
        hooked = false;
    }
}

/// <summary>Ordered raw input handler slot attached to one component.</summary>
public sealed class ItemInputHandlers
{
    private readonly ItemHandlerChain<ItemInputHandler> chain;

    public ItemInputHandlers(IItemOwnedComponent host) => chain = new ItemHandlerChain<ItemInputHandler>(host);

    public void Subscribe(ItemInputHandler handler) => chain.Subscribe(handler);
    public void Unsubscribe(ItemInputHandler handler) => chain.Unsubscribe(handler);

    public ItemInputResult Invoke(ItemInputEvent input)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));
        if (chain.Owner?.Lifecycle != ItemLifecycle.Alive) return ItemInputResult.Pass;
        chain.EnsureLifetimeHook();
        foreach (var listener in chain.Snapshot)
        {
            var result = listener(input);
            if (result != ItemInputResult.Pass) return result;
            if (chain.Owner?.Lifecycle != ItemLifecycle.Alive) return ItemInputResult.Block;
        }
        return ItemInputResult.Pass;
    }
}

/// <summary>Ordered semantic interaction handler slot attached to one component.</summary>
public sealed class ItemInteractionHandlers
{
    private readonly ItemHandlerChain<ItemInteractionHandler> chain;

    public ItemInteractionHandlers(IItemOwnedComponent host) => chain = new ItemHandlerChain<ItemInteractionHandler>(host);

    public void Subscribe(ItemInteractionHandler handler) => chain.Subscribe(handler);
    public void Unsubscribe(ItemInteractionHandler handler) => chain.Unsubscribe(handler);

    public ItemInteractionResult Invoke(ItemInteractionEvent interaction)
    {
        if (interaction == null) throw new ArgumentNullException(nameof(interaction));
        if (chain.Owner?.Lifecycle != ItemLifecycle.Alive) return ItemInteractionResult.Pass;
        chain.EnsureLifetimeHook();
        foreach (var listener in chain.Snapshot)
        {
            var result = listener(interaction);
            if (result != ItemInteractionResult.Pass) return result;
            if (chain.Owner?.Lifecycle != ItemLifecycle.Alive) return ItemInteractionResult.Handled;
        }
        return ItemInteractionResult.Pass;
    }
}

/// <summary>Default raw input listener component attached to an item via <see cref="For"/>.</summary>
public sealed class ItemInputListener : ItemComponent, IItemInputListener
{
    public ItemInputHandlers OnInput { get; }
    public ItemInputListener() => OnInput = new ItemInputHandlers(this);

    public static IItemInputListener For(ItemBuilder builder)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        if (builder.TryGet<IItemInputListener>(out var existing)) return existing;
        var created = new ItemInputListener();
        builder.Add<IItemInputListener>(created);
        return created;
    }
}

/// <summary>Default semantic interaction listener component attached to an item via <see cref="For"/>.</summary>
public sealed class ItemInteractionListener : ItemComponent, IItemInteractionListener
{
    public ItemInteractionHandlers OnInteraction { get; }
    public ItemInteractionListener() => OnInteraction = new ItemInteractionHandlers(this);

    public static IItemInteractionListener For(ItemBuilder builder)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        if (builder.TryGet<IItemInteractionListener>(out var existing)) return existing;
        var created = new ItemInteractionListener();
        builder.Add<IItemInteractionListener>(created);
        return created;
    }
}

/// <summary>Host entry points to dispatch raw and semantic interaction events across all listeners on an item.</summary>
public static class ItemInteractions
{
    public static ItemInputResult DispatchInput(IGameItem item, ItemInputEvent input)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));
        if (item?.Lifecycle != ItemLifecycle.Alive) return ItemInputResult.Pass;
        foreach (var component in item.Components.Instances)
        {
            if (component is not IItemInputListener listener) continue;
            var result = listener.OnInput.Invoke(input);
            if (result != ItemInputResult.Pass) return result;
            if (item.Lifecycle != ItemLifecycle.Alive) return ItemInputResult.Block;
        }
        return ItemInputResult.Pass;
    }

    public static ItemInteractionResult DispatchInteraction(IGameItem item, ItemInteractionEvent interaction)
    {
        if (interaction == null) throw new ArgumentNullException(nameof(interaction));
        if (item?.Lifecycle != ItemLifecycle.Alive) return ItemInteractionResult.Pass;
        foreach (var component in item.Components.Instances)
        {
            if (component is not IItemInteractionListener listener) continue;
            var result = listener.OnInteraction.Invoke(interaction);
            if (result != ItemInteractionResult.Pass) return result;
            if (item.Lifecycle != ItemLifecycle.Alive) return ItemInteractionResult.Handled;
        }
        return ItemInteractionResult.Pass;
    }
}
