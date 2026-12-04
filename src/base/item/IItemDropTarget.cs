using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Actions offered by the currently selected item, in display order.</summary>
public interface IItemCommands : IItemComponent
{
    int Count { get; }
    string Label(int index);
    string LabelKey(int index);
    bool CanExecute(int index);
    bool Execute(int index);
}

public enum ItemDropPhase { Preview, Use }
public enum ItemDropResult { Pass, Reject, Accept }

/// <summary>Preview is side-effect free. Pass leaves the incoming item available for another interaction.</summary>
public delegate ItemDropResult ItemDropHandler(IGameItem incoming, ItemDropPhase phase);

public interface IItemDropTarget : IItemComponent
{
    ItemDropHandlers OnDropItem { get; }
}

/// <summary>Listeners receive the actual incoming item in subscription order. The first decision wins.</summary>
public sealed class ItemDropHandlers
{
    private readonly IItemOwnedComponent host;
    private readonly ItemDropHandler ordinaryAction;
    private ItemDropHandler[] listeners = Array.Empty<ItemDropHandler>();

    public ItemDropHandlers(IItemOwnedComponent host, Func<IGameItem, bool> use = null, Predicate<IGameItem> preview = null)
    {
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        if (use != null) ordinaryAction = (item, phase) =>
        {
            if (!CanInteract(item)) return ItemDropResult.Reject;
            bool accepted = phase == ItemDropPhase.Preview ? preview == null || preview(item) : use(item);
            return accepted ? ItemDropResult.Accept : ItemDropResult.Pass;
        };
    }

    public void Subscribe(ItemDropHandler handler)
    {
        if (handler == null) throw new ArgumentNullException(nameof(handler));
        var owner = host.Owner;
        if (owner == null || owner.Lifecycle == ItemLifecycle.Destroyed)
            throw new InvalidOperationException("Subscribe after the component is attached.");
        if (listeners.Length == 0) owner.Destroyed += Clear;
        var next = new ItemDropHandler[listeners.Length + 1];
        listeners.CopyTo(next, 0);
        next[listeners.Length] = handler;
        listeners = next;
        if (owner.Lifecycle == ItemLifecycle.Alive) owner.Components.NotifyInformationChanged();
    }

    public void Unsubscribe(ItemDropHandler handler)
    {
        int index = Array.LastIndexOf(listeners, handler);
        if (index < 0) return;
        var next = new ItemDropHandler[listeners.Length - 1];
        Array.Copy(listeners, 0, next, 0, index);
        Array.Copy(listeners, index + 1, next, index, next.Length - index);
        listeners = next;
        if (host.Owner is { } owner)
        {
            if (next.Length == 0) owner.Destroyed -= Clear;
            if (owner.Lifecycle == ItemLifecycle.Alive) owner.Components.NotifyInformationChanged();
        }
    }

    private void Clear(IGameItem owner) => listeners = Array.Empty<ItemDropHandler>();

    private bool CanInteract(IGameItem item) => host.Owner?.Lifecycle == ItemLifecycle.Alive &&
        item?.Lifecycle == ItemLifecycle.Alive && !ReferenceEquals(item, host.Owner);

    /// <summary>Offer to listeners first. On Pass the coordinator may try sockets or the source tool
    /// before invoking the returned ordinary action for this same item and phase.</summary>
    public ItemDropResult Offer(IGameItem item, ItemDropPhase phase, out ItemDropHandler next)
    {
        next = null;
        if (!CanInteract(item)) return ItemDropResult.Reject;
        foreach (var listener in listeners)
        {
            var result = listener(item, phase);
            if (result != ItemDropResult.Pass) return result;
            if (!CanInteract(item)) return ItemDropResult.Reject;
        }
        next = ordinaryAction;
        return ItemDropResult.Pass;
    }

    /// <summary>Dispatch directly when the caller has no intervening socket or source-tool action.</summary>
    public ItemDropResult Invoke(IGameItem item, ItemDropPhase phase)
    {
        var result = Offer(item, phase, out var next);
        return next == null ? result : next(item, phase);
    }
}

/// <summary>Install a listener-only target if the item does not already provide a drop target.</summary>
public sealed class ItemDropTarget : ItemComponent, IItemDropTarget
{
    public ItemDropHandlers OnDropItem { get; }
    public ItemDropTarget() => OnDropItem = new ItemDropHandlers(this);

    /// <summary>Offer an item to a target's listeners. An item without a target passes immediately.</summary>
    public static ItemDropResult Offer(IGameItem target, IGameItem item, ItemDropPhase phase, out ItemDropHandler next)
    {
        if (target.TryGet<IItemDropTarget>(out var receiver)) return receiver.OnDropItem.Offer(item, phase, out next);
        next = null;
        return ItemDropResult.Pass;
    }

    public static IItemDropTarget For(ItemBuilder builder)
    {
        if (builder.TryGet<IItemDropTarget>(out var target)) return target;
        var created = new ItemDropTarget();
        builder.Add<IItemDropTarget>(created);
        return created;
    }

    // The target receiver has already been offered this drop. Run only the dragged item's own action.
    internal static bool SourceAction(IGameItem source, IGameItem target, ItemDropPhase phase)
    {
        var tool = source.TryGet<IItemTargetTool>(out var registered) ? registered :
            source.TryGet<IEquippable>(out var equippable) ? equippable : null;
        if (tool == null) return false;
        if (tool is IItemDropSource direct) return direct.UseOnDrop(target, phase);
        return phase == ItemDropPhase.Preview ? tool.CanUseOn(target) : tool.TryUseOn(target);
    }
}

/// <summary>A tool whose targeted-click action also uses the receiver. A drop supplies the receiver separately.</summary>
public interface IItemDropSource : IItemTargetTool
{
    bool UseOnDrop(IGameItem target, ItemDropPhase phase);
}

/// <summary>An action belonging to the dragged tool, invoked on the selected item in the player's shop.</summary>
public interface IItemTargetTool : IItemComponent
{
    bool CanUseOn(IGameItem target);
    bool TryUseOn(IGameItem target);
}

/// <summary>Optional availability shared by one-shot selection and persistent equipment.
/// Notify the item's information listeners when charges or another prerequisite changes.</summary>
public interface IItemToolAvailability : IItemComponent
{
    bool CanSelect { get; }
}

/// <summary>Reads a sample or observation from goods that are still in the customer's custody.</summary>
public interface IItemInspectionTool : IItemComponent
{
    bool CanInspect(IGameItem goods);
    bool TryInspect(IGameItem goods);
}

/// <summary>A single equipment slot. The caller hands over a detached item after checking the fit.</summary>
public interface IItemSocket : IItemComponent
{
    IGameItem Installed { get; }
    bool CanInstall(IGameItem item);
    bool TryInstall(IGameItem item);
    bool TryRemove(out IGameItem item);
}

/// <summary>Independent equipment sockets exposed by one item, in quick-transfer order.</summary>
public interface IItemSockets : IItemComponent
{
    IReadOnlyList<IItemSocket> Sockets { get; }
}
