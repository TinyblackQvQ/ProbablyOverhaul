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
        if (destination.Storage == null || Storage == null || !Storage.TryGetPlacement(item, out var here) ||
            !here.IsGrid || !Grid.ContainsIndex(here.OriginIndex)) return false;
        var shape = item.Shape;
        int lastX = destination.Grid.Width - shape.Grid.GetWidth(shape.Rotation);
        int lastY = destination.Grid.Height - shape.Grid.GetHeight(shape.Rotation);
        for (int y = 0; y <= lastY; y++)
            for (int x = 0; x <= lastX; x++)
            {
                int slot = destination.Grid.Index(x, y);
                var admission = destination.Storage.Holder as IItemSlotAdmission;
                if (!(admission != null ? admission.CanPutItem(item, slot, shape.Rotation) :
                    destination.Storage.CanPutGrid(item, destination.Grid, x, y, shape.Rotation))) continue;
                bool exported = Storage.Holder is IItemSlotTransfer source
                    ? source.TryExportItem(here.MainIndex, out _)
                    : Storage.TryExport(here.MainIndex, out _);
                if (!exported) return false;
                bool placed = false;
                try
                {
                    placed = destination.TryPlaceAt(item, x, y, shape.Rotation);
                    if (placed) return true;
                }
                finally
                {
                    if (!placed && !destination.Contains(item))
                        Storage.TryPutGrid(item, Grid, (here.OriginIndex - Grid.Start) % Grid.Width, (here.OriginIndex - Grid.Start) / Grid.Width, shape.Rotation);
                }
            }
        return false;
    }

}
