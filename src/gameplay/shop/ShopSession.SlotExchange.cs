using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    internal SlotPutResult PreviewExchange(InventorySurface from, InventorySurface to, IGameItem item, int index, int? rotation = null, ShapeGrid footprint = null)
    {
        if (to.Storage is not IItemPutReceiver receiver || ReferenceEquals(from.Storage, to.Storage) ||
            !MayTransfer(from, to, item) || !from.Locate(item, out var original))
            return SlotPutResult.Reject("transfer_unavailable");
        var preview = receiver.PreviewPut(new SlotPutRequest(item, index, rotation, previewFootprint: footprint));
        if (!preview.Accepted || preview.ReturnedItem == null) return SlotPutResult.Reject(preview.Reason ?? "no_exchange");
        var previous = preview.ReturnedItem;
        if (!MayTransfer(to, from, previous) || !to.Locate(previous, out var installed))
            return SlotPutResult.Reject("return_unavailable");
        int a = from.Window == null ? original.MainIndex : from.Root.Position(from.Window.Root).MainIndex;
        int b = to.Window == null ? installed.MainIndex : to.Root.Position(to.Window.Root).MainIndex;
        if (!AllowsMove(item, from.Area, a % from.Root.Width, a / from.Root.Width, to.Area, b % to.Root.Width, b / to.Root.Width) ||
            !AllowsMove(previous, to.Area, b % to.Root.Width, b / to.Root.Width, from.Area, a % from.Root.Width, a / from.Root.Width))
            return SlotPutResult.Reject("transfer_unavailable");
        bool fits;
        if (from.Window == null) fits = from.Root.CanReturn(previous, original.OriginIndex, item);
        else if (from.Storage is IItemPutReceiver source)
        {
            var back = source.PreviewPut(new SlotPutRequest(previous, original.OriginIndex), item);
            fits = back.Accepted && back.ReturnedItem == null;
        }
        else fits = false;
        return fits ? preview : SlotPutResult.Reject("no_return_space");
    }

    internal bool TryExchangeAt(InventorySurface from, InventorySurface to, IGameItem item, int index, ShopFormation formation)
    {
        RequireAccess();
        if (!from.Locate(item, out var origin)) return false;
        var shape = item.Shape;
        if (formation.Flip && shape.Flip == null) return false;
        var p = formation.Project(shape, 0, 0);
        var move = new InventoryMove { From = origin, To = index, Rotation = p.Rotation, Flipped = p.Flipped,
            OldRotation = shape.Rotation, OldFlipped = shape.Flip?.Flipped == true };
        changing = true;
        try { return Exchange(from, to, move); }
        finally { changing = false; }
    }

    private bool Exchange(InventorySurface from, InventorySurface to, InventoryMove move)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        var original = move.From;
        var item = original.Item;
        var grid = item.Shape.Grid;
        var preview = PreviewExchange(from, to, item, move.To, move.Rotation, move.Flipped == move.OldFlipped ? grid : grid.Mirrored());
        if (!preview.Accepted) return false;
        var receiver = (IItemPutReceiver)to.Storage;
        var request = new SlotPutRequest(item, move.To, move.Rotation);
        var previous = preview.ReturnedItem;
        bool completed = false, attempted = false;
        try
        {
            if (!from.Remove(original)) return false;
            move.Orient(false);
            var current = receiver.PreviewPut(request);
            if (!current.Accepted || !ReferenceEquals(current.ReturnedItem, previous)) return false;
            attempted = true;
            var result = receiver.TryPut(request);
            if (!result.Accepted) return false;
            if (!ReferenceEquals(result.ReturnedItem, previous))
            {
                previous = result.ReturnedItem;
                return false;
            }
            return completed = from.Put(previous, original.OriginIndex);
        }
        finally
        {
            if (!completed && !from.Locate(item, out _))
            {
                // A listener can throw after a slot changed. Inspect actual custody before restoring either item.
                try
                {
                    if (to.Locate(item, out var installed)) to.Remove(installed);
                    if (attempted && previous != null && previous.Lifecycle == ItemLifecycle.Alive)
                    {
                        if (from.Locate(previous, out var returned)) from.Remove(returned);
                        if (!to.Locate(previous, out _)) RestoreAt(to, previous, move.To);
                    }
                }
                finally
                {
                    move.Orient(true);
                    if (!to.Locate(item, out _)) RestoreAt(from, item, original.OriginIndex);
                }
            }
        }
    }

    private static void RestoreAt(InventorySurface surface, IGameItem item, int origin)
    {
        if (item.Lifecycle != ItemLifecycle.Alive) return;
        try { surface.Put(item, origin); }
        finally
        {
            if (!surface.Locate(item, out _))
            {
                if (surface.Window != null && !surface.Root.Contains(surface.Window.Root)) surface.Root.KeepForNextSpace(item);
                else
                {
                    int rootIndex = surface.Window == null ? origin : surface.Root.Position(surface.Window.Root).OriginIndex;
                    surface.Root.KeepPending(item, rootIndex % surface.Root.Width, rootIndex / surface.Root.Width);
                }
            }
        }
    }
}
