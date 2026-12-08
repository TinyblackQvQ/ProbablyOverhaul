using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Suggest poses within one destination page. A proposal is read-only and transfers are revalidated when dropped.
/// Omit items that do not fit. The caller retains the original instances and all unplaced items.</summary>
public interface IInventoryPlacementPolicy
{
    IReadOnlyList<GridMove> Suggest(IRearrangeableGrid destination, SlotGrid page, IReadOnlyList<IGameItem> arriving);
}

public partial class ShopSession
{
    private IInventoryPlacementPolicy placementPolicy = new ShelfPlacement();
    internal int PlacementPolicyVersion { get; private set; }
    public IInventoryPlacementPolicy InventoryPlacement
    {
        get => placementPolicy;
        set { RequireSessionThread(); placementPolicy = value; InvalidatePlacementPolicy(); }
    }
    /// <summary>Call after changing external placement preferences without replacing the policy.</summary>
    public void InvalidatePlacementPolicy() { RequireSessionThread(); unchecked { PlacementPolicyVersion++; } }
    private bool followLayout;
    public bool FollowStorageLayout
    {
        get => followLayout;
        set { if (value != followLayout) { followLayout = value; InvalidatePlacementPolicy(); } }
    }
    internal bool UsesLayout(InventorySurface from, InventorySurface to) => FollowStorageLayout && InventoryPlacement != null &&
        !from.Outing && !to.Outing && (to.Storage is IRearrangeableGrid || to.Window == null && to.Area == ShopArea.Storage) &&
        (from.Area != to.Area || from.Window != to.Window);
    internal IReadOnlyList<GridMove> SuggestPlacement(InventorySurface from, InventorySurface to, ISet<IGameItem> items)
    {
        var ordered = new List<IGameItem>(items.Count);
        foreach (var item in items)
            if (MayTransfer(from, to, item) && from.Locate(item, out _) && ShopGrid.CanLift(item) &&
                (from.Storage is not IItemExportPolicy export || export.CanExportItem(item))) ordered.Add(item);
        ordered.Sort((a, b) => { from.Locate(a, out var first); from.Locate(b, out var second); return first.MainIndex.CompareTo(second.MainIndex); });
        var grid = to.Storage as IRearrangeableGrid ?? to.Root;
        if (ordered.Count == 0) return Array.Empty<GridMove>();
        return InventoryPlacement.Suggest(grid, to.Region, ordered.AsReadOnly()) ?? Array.Empty<GridMove>();
    }
    internal int PlaceSuggested(InventorySurface from, InventorySurface to, ISet<IGameItem> selected, IReadOnlyList<GridMove> plan)
    {
        var one = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        int placed = 0;
        foreach (var move in plan)
        {
            if (move.Item == null || !selected.Contains(move.Item) || !to.Region.ContainsIndex(move.Origin) ||
                (uint)move.Rotation > 3 || !from.Locate(move.Item, out var old) || !MayTransfer(from, to, move.Item)) continue;
            var srcRegion = from.RegionFor(old.OriginIndex);
            if (srcRegion.Width <= 0 || to.Region.Width <= 0) continue;
            int before = old.OriginIndex - srcRegion.Start, after = move.Origin - to.Region.Start;
            var shape = move.Item.Shape;
            bool flip = move.Flipped != (shape.Flip?.Flipped == true);
            if (flip && shape.Flip == null) continue;
            var form = new ShopFormation(0, 0, move.Rotation - (flip ? -shape.Rotation : shape.Rotation), flip);
            var transformed = form.Project(shape, before % srcRegion.Width, before / srcRegion.Width);
            int x = after % to.Region.Width, y = after / to.Region.Width;
            one.Clear(); one.Add(move.Item);
            if (TryPlaceSelection(from, to, one, form, x - transformed.X, y - transformed.Y, allowExchange: false)) placed++;
        }
        return placed;
    }

    private sealed class ShelfPlacement : IInventoryPlacementPolicy
    {
        public IReadOnlyList<GridMove> Suggest(IRearrangeableGrid destination, SlotGrid page, IReadOnlyList<IGameItem> arriving)
        {
            var result = new List<GridMove>(arriving.Count);
            int width = page.Width, height = page.Height;
            var cells = new IGameItem[checked(width * height)];
            var blocked = new bool[cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                var slot = destination.GetSlot(page.Start + i);
                cells[i] = slot is ModuleOccupy marker ? marker.MainSlot.Item : slot?.Item;
                blocked[i] = slot == null || slot is LockableSlot { IsLocked: true };
            }
            foreach (var item in arriving)
            {
                long bestScore = long.MinValue;
                GridMove best = default;
                var shape = item.Shape;
                for (int turn = 0; turn < 4; turn++)
                {
                    int rotation = (shape.Rotation + turn) & 3;
                    int w = shape.Grid.GetWidth(rotation), h = shape.Grid.GetHeight(rotation);
                    for (int y = 0; y <= height - h; y++)
                        for (int x = 0; x <= width - w; x++)
                        {
                            long score = 0;
                            bool free = true;
                            for (int dy = 0; dy < h && free; dy++)
                                for (int dx = 0; dx < w && free; dx++)
                                {
                                    if (!shape.Grid.Contains(dx, dy, rotation)) continue;
                                    int cx = x + dx, cy = y + dy;
                                    if (blocked[cy * width + cx] || cells[cy * width + cx] != null) { free = false; break; }
                                    void Edge(int nx, int ny)
                                    {
                                        if ((uint)nx >= width || (uint)ny >= height) { score++; return; }
                                        var neighbor = cells[ny * width + nx];
                                        if (neighbor != null) score += neighbor.Definition == item.Definition ? 12 : 3;
                                    }
                                    Edge(cx - 1, cy); Edge(cx + 1, cy); Edge(cx, cy - 1); Edge(cx, cy + 1);
                                }
                            int origin = page.Index(x, y);
                            if (!free || score <= bestScore || destination is IItemSlotAdmission admission &&
                                !admission.CanPutItem(item, origin, rotation)) continue;
                            bestScore = score; best = new GridMove(item, origin, rotation, shape.Flip?.Flipped == true);
                        }
                }
                if (best.Item == null) continue;
                result.Add(best);
                int start = best.Origin - page.Start;
                for (int y = 0; y < shape.Grid.GetHeight(best.Rotation); y++)
                    for (int x = 0; x < shape.Grid.GetWidth(best.Rotation); x++)
                        if (shape.Grid.Contains(x, y, best.Rotation)) cells[start + y * width + x] = item;
            }
            return result;
        }
    }
}
