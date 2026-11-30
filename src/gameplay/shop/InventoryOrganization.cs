using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public enum InventoryOrder { Top, Bottom, Left, Right }

public static class InventoryOrganization
{
    private static readonly ResourceId Pinned = new("ps", "category", "pinned");
    public static bool IsPinned(IGameItem item) => item?.Categories.Contains(Pinned) == true;
    public static bool SetPinned(ShopSession shop, IGameItem item, bool value)
    {
        if (item == null || !shop.CanUseHeldItem(item) || item.Definition.DefaultCategoryRegistry?.TryGet(Pinned, out var category) != true) return false;
        return item.Categories.Set(category, value);
    }

    private sealed class Candidate
    {
        internal IGameItem Item;
        internal bool IsModule;
        internal int Start;
        internal (ShapeGrid Shape, int Rotation, bool Flipped)[] Forms;
    }

    // One invocation operates on a single visible page. All trial placements use scratch cells.
    public static bool TrySort(IRearrangeableGrid storage, SlotGrid region, InventoryOrder order,
        bool rotate, out IReadOnlyList<GridMove> undo)
    {
        undo = null;
        if (storage == null || storage is ILockableStorage { IsLocked: true } ||
            region.Width < 1 || region.Height < 1 || !Enum.IsDefined(typeof(InventoryOrder), order)) return false;
        var available = storage.Grid;
        if (storage is IExpandableStorageBay pages)
        {
            if (region.Start < 0) return false;
            int number = region.Start / checked(available.Width * available.Height);
            if (number >= pages.PageCount) return false;
            available = pages.PageRegion(number);
        }
        if (region.Start != available.Start || region.Width != available.Width || region.Height != available.Height) return false;
        var blocked = new bool[checked(region.Width * region.Height)];
        var items = new List<Candidate>();
        var previous = new List<GridMove>();
        bool vertical = order is InventoryOrder.Left or InventoryOrder.Right;
        for (int i = 0; i < blocked.Length; i++)
        {
            var cell = storage.GetSlot(region.Start + i);
            var item = cell is ModuleOccupy occupied ? occupied.MainSlot.Item : cell?.Item;
            if (cell == null || cell is LockableSlot { IsLocked: true } || item != null &&
                (IsPinned(item) || !ShopGrid.CanLift(item) || storage is IItemExportPolicy policy && !policy.CanExportItem(item)))
            { blocked[i] = true; continue; }
            if (cell?.Item == null || !storage.TryGetPlacement(item, out var placement)) continue;
            var shape = item.Shape;
            var forms = new List<(ShapeGrid Shape, int Rotation, bool Flipped)>();
            bool before = shape.Flip?.Flipped == true;
            void Orient(ShapeGrid geometry, bool flip)
            {
                int limit = rotate ? 4 : 1;
                for (int r = 0; r < limit; r++)
                {
                    int angle = (shape.Rotation + r) % 4;
                    if (r >= 2 && geometry.OccupiedCount == geometry.Width * geometry.Height) break;
                    forms.Add((geometry, angle, flip));
                }
            }
            Orient(shape.Grid, before);
            if (rotate && shape.Flip != null)
            {
                var mirror = shape.Grid.Mirrored();
                if (mirror != shape.Grid) Orient(mirror, !before);
            }
            items.Add(new Candidate { Item = item, IsModule = item.TryGet<IMachineModule>(out _), Start = placement.OriginIndex, Forms = forms.ToArray() });
            previous.Add(new GridMove(item, placement.OriginIndex, shape.Rotation, before));
        }
        if (items.Count == 0) return false;
        items.Sort((a, b) =>
        {
            int bySize = b.Item.Shape.Grid.OccupiedCount.CompareTo(a.Item.Shape.Grid.OccupiedCount);
            if (bySize != 0) return bySize;
            int byType = string.CompareOrdinal(a.Item.Definition.Id.FullId, b.Item.Definition.Id.FullId);
            return byType != 0 ? byType : a.Start.CompareTo(b.Start);
        });
        var moves = new List<GridMove>(items.Count);
        var packed = new bool[items.Count];
        bool Fits(ShapeGrid shape, int rotation, int x, int y)
        {
            int width = shape.GetWidth(rotation), height = shape.GetHeight(rotation);
            if (!region.Fits(x, y, width, height)) return false;
            for (int dy = 0; dy < height; dy++) for (int dx = 0; dx < width; dx++)
                    if (shape.Contains(dx, dy, rotation) && blocked[(y + dy) * region.Width + x + dx]) return false;
            return true;
        }
        void Mark(ShapeGrid shape, int rotation, int x, int y, bool value)
        {
            for (int dy = 0; dy < shape.GetHeight(rotation); dy++)
                for (int dx = 0; dx < shape.GetWidth(rotation); dx++)
                    if (shape.Contains(dx, dy, rotation)) blocked[(y + dy) * region.Width + x + dx] = value;
        }

        bool PackPartner(int index, int ox, int oy, int width, int height)
        {
            for (int j = index + 1; j < items.Count; j++)
            {
                var candidate = items[j];
                if (packed[j] || !candidate.IsModule) continue;
                int area = items[index].Item.Shape.Grid.OccupiedCount + candidate.Item.Shape.Grid.OccupiedCount;
                foreach (var form in candidate.Forms)
                {
                    int w = form.Shape.GetWidth(form.Rotation), h = form.Shape.GetHeight(form.Rotation);
                    for (int y = Math.Max(0, oy - h + 1); y < oy + height; y++)
                        for (int x = Math.Max(0, ox - w + 1); x < ox + width; x++)
                        {
                            int bounds = (Math.Max(ox + width, x + w) - Math.Min(ox, x)) *
                                (Math.Max(oy + height, y + h) - Math.Min(oy, y));
                            if (bounds != area || !Fits(form.Shape, form.Rotation, x, y)) continue;
                            Mark(form.Shape, form.Rotation, x, y, true);
                            moves.Add(new GridMove(candidate.Item, region.Index(x, y), form.Rotation, form.Flipped));
                            packed[j] = true;
                            return true;
                        }
                }
            }
            return false;
        }

        bool Pack(int index)
        {
            var current = items[index];
            for (int scan = 0; scan < blocked.Length; scan++)
            {
                int x = vertical ? scan / region.Height : scan % region.Width;
                int y = vertical ? scan % region.Height : scan / region.Width;
                if (order == InventoryOrder.Right) x = region.Width - 1 - x;
                if (order == InventoryOrder.Bottom) y = region.Height - 1 - y;

                (ShapeGrid Shape, int Rotation, bool Flipped) first = default;
                int firstX = 0, firstY = 0;
                foreach (var form in current.Forms)
                {
                    int width = form.Shape.GetWidth(form.Rotation), height = form.Shape.GetHeight(form.Rotation);
                    int ox = order == InventoryOrder.Right ? x - width + 1 : x;
                    int oy = order == InventoryOrder.Bottom ? y - height + 1 : y;
                    if (!Fits(form.Shape, form.Rotation, ox, oy)) continue;
                    if (first.Shape == null) { first = form; firstX = ox; firstY = oy; }
                    if (!current.IsModule || form.Shape.OccupiedCount == width * height) break;
                    // Trial orientations only touch scratch cells. Two interlocking modules retain both identities.
                    Mark(form.Shape, form.Rotation, ox, oy, true);
                    if (PackPartner(index, ox, oy, width, height))
                    {
                        moves.Add(new GridMove(current.Item, region.Index(ox, oy), form.Rotation, form.Flipped));
                        return true;
                    }
                    Mark(form.Shape, form.Rotation, ox, oy, false);
                }
                if (first.Shape == null) continue;
                Mark(first.Shape, first.Rotation, firstX, firstY, true);
                moves.Add(new GridMove(current.Item, region.Index(firstX, firstY), first.Rotation, first.Flipped));
                return true;
            }
            return false;
        }
        for (int i = 0; i < items.Count; i++) if (!packed[i] && !Pack(i)) return false;
        if (!storage.TryRearrange(moves)) return false;
        undo = previous;
        return true;
    }
}
