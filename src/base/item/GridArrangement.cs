using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Items;

public readonly struct GridMove
{
    public IGameItem Item { get; }
    public int Origin { get; }
    public int Rotation { get; }
    public bool Flipped { get; }
    public GridMove(IGameItem item, int origin, int rotation, bool flipped)
    { Item = item; Origin = origin; Rotation = rotation; Flipped = flipped; }
}

/// <summary>Rearrange existing instances within their own grid region without custody transfers.</summary>
public interface IRearrangeableGrid : IItemGridStorage, IItemContents
{
    bool TryRearrange(IReadOnlyList<GridMove> moves);
}

/// <summary>Rearrange the contents of one rectangular tray in a multi-section storage.</summary>
public interface ISectionGridArrangement
{
    bool TryRearrange(SlotGrid region, IReadOnlyList<GridMove> moves);
}

public sealed partial class SlotStorage
{
    public bool TryRearrange(IReadOnlyList<GridMove> moves) => TryRearrange(moves, null);

    internal bool TryRearrange(IReadOnlyList<GridMove> moves, SlotGrid? section)
    {
        using var transfer = ItemPossession.BeginTransfer();
        RequireMutationThread();
        if (moves == null || moves.Count == 0 || moves.Count > placements.Count) return false;
        var moving = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        var occupied = new bool[slots.Count];
        var staged = new (GridMove Move, Placement Placement, ShapeGrid Grid, int[] Cells, bool BeforeFlip)[moves.Count];
        for (int i = 0; i < staged.Length; i++)
        {
            var move = moves[i];
            if (!IsLive(move.Item) || !moving.Add(move.Item) || !placements.TryGetValue(move.Item, out var p) ||
                !p.IsGrid || !p.Grid.ContainsIndex(move.Origin) || (uint)move.Rotation > 3 ||
                Holder is IItemExportPolicy policy && !policy.CanExportItem(move.Item)) return false;
            var bounds = section ?? p.Grid;
            if (bounds.Start != p.Grid.Start || bounds.Width != p.Grid.Width || bounds.Height > p.Grid.Height ||
                !bounds.ContainsIndex(p.Origin) || !bounds.ContainsIndex(move.Origin)) return false;
            int sourceRow = (p.Origin - bounds.Start) / bounds.Width;
            if (p.Footprint.GetHeight(p.Rotation) > bounds.Height - sourceRow) return false;
            var shape = move.Item.Shape;
            bool flipped = shape.Flip?.Flipped == true;
            if (move.Flipped && shape.Flip == null) return false;
            var grid = flipped == move.Flipped ? shape.Grid : shape.Grid.Mirrored();
            int pos = move.Origin - p.Grid.Start;
            if (!bounds.Fits(pos % bounds.Width, pos / bounds.Width, grid.GetWidth(move.Rotation), grid.GetHeight(move.Rotation))) return false;
            staged[i] = (move, p, grid, GridIndices(grid, move.Rotation, p.Grid, move.Origin), flipped);
        }
        foreach (var entry in staged)
            foreach (int index in entry.Cells)
            {
                var cell = slots[index];
                var underlying = cell is ModuleOccupy marker ? marker.Slot : cell;
                if (occupied[index] || underlying is not BasicSlot || underlying is LockableSlot { IsLocked: true } ||
                    entry.Placement.Usable?.Invoke(index) == false || Occupant(cell) is { } other && !moving.Contains(other)) return false;
                occupied[index] = true;
            }

        // Stage every orientation before touching live occupancy. Custom shapes may reject a setter.
        int changed = 0;
        try
        {
            for (; changed < staged.Length; changed++)
            {
                var entry = staged[changed];
                var shape = entry.Move.Item.Shape;
                if (entry.BeforeFlip != entry.Move.Flipped) shape.Flip.Flipped = entry.Move.Flipped;
                if (shape.Rotation != entry.Move.Rotation) shape.Rotation = entry.Move.Rotation;
            }
        }
        catch
        {
            for (int i = Math.Min(changed, staged.Length - 1); i >= 0; i--)
            {
                var entry = staged[i]; var shape = entry.Move.Item.Shape;
                if (shape.Flip is { } flip && flip.Flipped != entry.BeforeFlip) flip.Flipped = entry.BeforeFlip;
                if (shape.Rotation != entry.Placement.Rotation) shape.Rotation = entry.Placement.Rotation;
            }
            throw;
        }
        foreach (var entry in staged) ClearCells(entry.Placement.Indices);
        foreach (var entry in staged)
        {
            var p = entry.Placement;
            OccupyCells(p.Item, entry.Cells);
            p.Origin = entry.Move.Origin; p.Indices = entry.Cells; p.Footprint = entry.Grid; p.Rotation = entry.Move.Rotation;
        }
        NotifyHolderChanged();
        foreach (var entry in staged)
        {
            var p = entry.Placement;
            if (!p.Attached) continue;
            UpdateTemperature(p.Item, p.Origin, sameStorage: true);
            p.Item.Components.NotifyInformationChanged();
            ItemPlaced?.Invoke(p.Item, p.Origin);
        }
        return true;
    }
}
