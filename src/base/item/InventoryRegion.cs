using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Physical placements within one inventory grid. Transfers obey the owning holder's access rules.</summary>
internal readonly struct InventoryRegion
{
    internal SlotStorage Storage { get; }
    internal SlotGrid Grid { get; }
    internal InventoryRegion(SlotStorage storage, SlotGrid grid) { Storage = storage; Grid = grid; }
    internal static InventoryRegion Of(IGameItem item) => item.Slots() is { } slots && slots.GridOf(item) is SlotGrid grid ?
        new InventoryRegion(slots, grid) : default;

    public List<IGameItem> Residents()
    {
        var items = new List<IGameItem>();
        if (Storage != null)
            foreach (var p in Storage.Contents)
                if (p.IsGrid && Grid.ContainsIndex(p.OriginIndex)) items.Add(p.Item);
        return items;
    }

    public bool Contains(IGameItem item) => Storage != null && Storage.TryGetPlacement(item, out var p) &&
        p.IsGrid && Grid.ContainsIndex(p.OriginIndex);

    public bool TryPlace(IGameItem item)
    {
        if (Storage == null || item?.Lifecycle != ItemLifecycle.Alive) return false;
        var shape = item.Shape;
        for (int y = 0; y < Grid.Height; y++)
            for (int x = 0; x < Grid.Width; x++)
                if (TryPlaceAt(item, x, y, shape.Rotation)) return true;
        return false;
    }

    internal bool TryPlaceAt(IGameItem item, int x, int y, int rotation)
    {
        if (Storage == null) return false;
        if (Storage.Holder is not IItemSlotTransfer holder) return Storage.TryPutGrid(item, Grid, x, y, rotation);
        if (item?.Lifecycle != ItemLifecycle.Alive) return false;
        var grid = item.Shape.Grid;
        if (!Grid.Fits(x, y, grid.GetWidth(rotation), grid.GetHeight(rotation))) return false;
        return holder.TryPutItem(item, Grid.Index(x, y), rotation);
    }

    internal bool TryTransfer(IGameItem item, InventoryRegion destination)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        if (destination.Storage == null || Storage == null || item == null || !TryLocate(item, out _)) return false;

        // A nested machine can use its containing holder's persisted recovery queue.
        // Without one we cannot promise custody after an arbitrary holder callback.
        var recovery = item.FindHolder<IItemTransferRecovery>();
        if (recovery == null) return false;

        var shape = item.Shape;
        int rotation = shape.Rotation;
        int lastX = destination.Grid.Width - shape.Grid.GetWidth(rotation);
        int lastY = destination.Grid.Height - shape.Grid.GetHeight(rotation);
        for (int y = 0; y <= lastY; y++)
            for (int x = 0; x <= lastX; x++)
            {
                if (!TryLocate(item, out var original)) return false;
                if (TryTransferAt(item, original, rotation, destination, x, y, recovery)) return true;
            }
        return false;
    }

    private bool TryTransferAt(IGameItem item, SlotPlacement original, int rotation,
        InventoryRegion destination, int x, int y, IItemTransferRecovery recovery)
    {
        int slot = destination.Grid.Index(x, y);
        var receiver = destination.Storage.Holder as IItemPutReceiver;
        var request = new SlotPutRequest(item, slot, rotation, allowReplacement: false);
        IGameItem exported = null;
        Exception failure = null;
        try
        {
            bool allowed = receiver != null ? receiver.PreviewPut(request).Accepted :
                destination.Storage.Holder is IItemSlotAdmission admission ? admission.CanPutItem(item, slot, rotation) :
                destination.Storage.CanPutGrid(item, destination.Grid, x, y, rotation);
            // Even a misbehaving preflight cannot turn a stale index into authorization to move another item.
            if (!allowed || !TryLocate(item, out var current) || current.MainIndex != original.MainIndex ||
                current.OriginIndex != original.OriginIndex || item.Shape.Rotation != rotation) return false;

            bool removed = Storage.Holder is IItemSlotTransfer source
                ? source.TryExportItem(current.MainIndex, out exported)
                : Storage.TryExport(current.MainIndex, out exported);
            if (exported != null && !ReferenceEquals(exported, item))
                throw new InvalidOperationException("The holder exported a different item during an automatic move.");
            if (!removed || !ReferenceEquals(exported, item) || !IsDetached(item)) return false;
            bool placed = receiver != null ? receiver.TryPut(request).Accepted : destination.TryPlaceAt(item, x, y, rotation);
            return placed && !IsDetached(item) || destination.Contains(item);
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            try
            {
                // Even an invalid holder response must not strand a different exported instance.
                if (!ReferenceEquals(exported, item) && IsDetached(exported))
                    KeepInRecovery(exported, recovery);
            }
            catch (Exception error)
            {
                failure = failure == null ? error : new AggregateException(failure, error);
                throw failure;
            }
            finally
            {
                try { RestoreDetached(item, original, rotation, recovery); }
                catch (Exception error) when (failure != null) { throw new AggregateException(failure, error); }
            }
        }
    }

    private bool TryLocate(IGameItem item, out SlotPlacement place) =>
        Storage.TryGetPlacement(item, out place) && place.IsGrid && Grid.ContainsIndex(place.OriginIndex);

    private void RestoreDetached(IGameItem item, SlotPlacement original, int rotation, IItemTransferRecovery recovery)
    {
        if (!IsDetached(item)) return;
        try
        {
            if (Storage.Holder is IItemSlotRestore restore)
                restore.TryRestoreItem(item, original, Grid);
            else
            {
                int offset = original.OriginIndex - Grid.Start;
                TryPlaceAt(item, offset % Grid.Width, offset / Grid.Width, rotation);
            }
        }
        finally
        {
            if (IsDetached(item)) KeepInRecovery(item, recovery);
        }
    }

    private static bool IsDetached(IGameItem item) => item?.Lifecycle == ItemLifecycle.Alive && !item.IsHeld();
    private static void KeepInRecovery(IGameItem item, IItemTransferRecovery recovery)
    {
        recovery.KeepDetachedTransferItem(item);
        if (IsDetached(item)) throw new InvalidOperationException("The recovery holder did not take custody of the item.");
    }
}
