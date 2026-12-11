using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

// The root grid owns top-level stock. Nested panels expose a view of the item's own storage.
internal readonly struct InventorySurface
{
    internal readonly ShopGrid Root;
    internal ShopArea Area { get; }
    internal readonly ShopWindowTarget Window;
    internal readonly IItemInventoryPanel Panel;
    internal readonly IItemStorageAccess Storage;
    internal readonly SlotGrid Region;
    internal int Section { get; }
    internal bool Outing { get; }
    internal InventorySurface(ShopSession shop, Players.CarrySlot slot) : this()
    {
        Root = shop.Get<ShopTravel>().OutingGround;
        Storage = shop.Player.Get<PlayerCarryInventory>(); Region = new SlotGrid((int)slot,1,1); Outing = true;
    }
    internal InventorySurface(ShopGrid ground, IItemGridStorage contents) : this()
    {
        Root = ground; Storage = contents; Outing = true;
        Region = contents?.Grid ?? new SlotGrid(0,ground.Width,ground.Height);
    }
    internal int Width => Panel == null ? Region.Width : System.Math.Clamp(Panel.VisibleWidth(Section), 0, Region.Width);
    internal bool IsSocket => Storage is ISocketStorage sockets && Region.Width == 1 && Region.Height == 1 && sockets.IsSocketSlot(Region.Index(0,0));
    internal InventorySurface(ShopSession shop, ShopArea area) : this()
    {
        Root = shop.GetGrid(area); Area = area;
        Window = null; Panel = null; Storage = null; Section = 0;
        Region = new SlotGrid(0, Root.Width, Root.Height);
    }
    internal InventorySurface(ShopSession shop, ShopWindowTarget window, IItemInventoryPanel panel, IItemStorageAccess storage, int section) : this()
    {
        Window = window; Area = window.Area; Outing = window.Pocket.HasValue; Root = Outing ? shop.Get<ShopTravel>().OutingGround : shop.GetGrid(Area);
        Panel = panel; Storage = storage; Section = section; Region = section >= 0 ? panel.Region(section) : default;
    }
    internal InventorySurface(ShopSession shop, ShopWindowTarget target, IItemStorageAccess storage, int index) : this()
    {
        Window = target; Area = target.Area; Outing = target.Pocket.HasValue; Root = Outing ? shop.Get<ShopTravel>().OutingGround : shop.GetGrid(Area); Storage = storage;
        Region = new SlotGrid(index, 1, 1); Section = 0; Panel = null;
    }
    internal SlotGrid RegionFor(int index)
    {
        if (Section >= 0 || Panel == null) return Region;
        for (int s = 0; s < Panel.SectionCount; s++)
        {
            var region = Panel.Region(s);
            if (region.ContainsIndex(index)) return region;
        }
        return Region;
    }
    internal bool Locate(IGameItem item, out SlotPlacement placement)
    {
        placement = default;
        if (Storage is IItemGridStorage grid) return grid.TryGetPlacement(item, out placement) && (Section < 0 || Region.ContainsIndex(placement.OriginIndex));
        if (Panel != null) return Panel.TryGetPlacement(item, out placement) && (Section < 0 || Region.ContainsIndex(placement.OriginIndex));
        if (Window != null || Storage is Players.PlayerCarryInventory)
        {
            if (!ReferenceEquals(Storage.GetSlot(Region.Start)?.Item, item)) return false;
            placement = new SlotPlacement(item, Region.Start, Region.Start, false);
            return true;
        }
        if (!Root.Contains(item)) return false;
        placement = Root.Position(item); return true;
    }
    internal IGameItem At(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Region.Height) return null;
        if (Storage == null) return Root.GetItem(x, y);
        var slot = Storage.GetSlot(Region.Index(x, y));
        return slot is ModuleOccupy occupied ? occupied.MainSlot.Item : slot?.Item;
    }
    internal int FindPackInput(IGameItem item)
    {
        int preferred = Storage.FindInput(item);
        if (preferred < 0) return -1;
        var shape = item.Shape;
        bool socket = IsSocket;
        int lastX = Width - (socket ? 1 : shape.Grid.GetWidth(shape.Rotation));
        int lastY = Region.Height - (socket ? 1 : shape.Grid.GetHeight(shape.Rotation));
        if (Region.ContainsIndex(preferred))
        {
            int offset = preferred - Region.Start;
            if (offset % Region.Width <= lastX && offset / Region.Width <= lastY) return preferred;
        }
        if (Storage is not IItemSlotAdmission admission) return -1;
        for (int y = 0; y <= lastY; y++)
            for (int x = 0; x <= lastX; x++)
            {
                int index = Region.Index(x, y);
                if (admission.CanPutItem(item, index)) return index;
            }
        return -1;
    }
    internal bool Remove(SlotPlacement p) => Storage == null ? Root.Export(p.Item) : Storage.TryExportItem(p.MainIndex, out _);
    internal bool Put(IGameItem item, int index) => Storage == null ? Root.Place(item,index % Region.Width,index / Region.Width) :
        PutWithoutReplacement(Storage,item,index);
    internal bool Restore(SlotPlacement p) =>
        Put(p.Item, p.OriginIndex) ||
        Storage is IItemSlotRestore restore && restore.TryRestoreItem(p.Item, p, RegionFor(p.OriginIndex));
    internal bool IsExtractOnlySlot(int index) =>
        Window?.Item?.TryGet<IMachineSectionLayout>(out var layout) == true &&
        layout.TryGetSectionForSlot(index, out var type, out _) &&
        type.IsOutput && !type.IsInput && !type.IsService;
    internal bool CanAcceptAt(IGameItem item, int index, int rotation, ShapeGrid footprint, bool overlapsSelection, bool flippedChanged = false)
    {
        if (Storage == null) return true;
        if (Storage is IItemPutReceiver receiver)
        {
            var preview = receiver.PreviewPut(new SlotPutRequest(item, index, rotation, allowReplacement: false, previewFootprint: footprint), overlapsSelection ? item : null);
            return preview.Accepted || overlapsSelection && preview.Status == SlotPutStatus.InsufficientSpace;
        }
        if (Storage is ISlotItemCompatibility compat && !compat.AcceptsSlotItem(item, index))
            return false;
        if (Storage is IItemSlotAdmission admission)
        {
            if (!overlapsSelection && (!flippedChanged || IsSocket)) return admission.CanPutItem(item, index, rotation);
            if (Storage is ISlotItemCompatibility) return true;
            return !IsExtractOnlySlot(index);
        }
        return true;
    }
    internal static bool PutWithoutReplacement(IItemSlotTransfer storage, IGameItem item, int index) =>
        storage is IItemPutReceiver receiver ? receiver.TryPut(new SlotPutRequest(item, index, allowReplacement: false)).Accepted :
        storage.TryPutItem(item, index);
}

public partial class ShopSession
{
    internal sealed class InventoryMove
    {
        internal SlotPlacement From;
        internal int To { get; set; }
        internal int Rotation { get; set; }
        internal int OldRotation { get; set; }
        internal bool Flipped { get; set; }
        internal bool OldFlipped { get; set; }
        internal bool Removed { get; set; }
        internal void Orient(bool restore)
        {
            var shape = From.Item.Shape;
            shape.Rotation = restore ? OldRotation : Rotation;
            if (shape.Flip is { } f) f.Flipped = restore ? OldFlipped : Flipped;
        }
    }

    internal bool MayTransfer(InventorySurface from, InventorySurface to, IGameItem item)
    {
        if (from.Outing || to.Outing)
        {
            bool Reachable(InventorySurface area)
            {
                if (!area.Outing)
                    return area.Root == GetGrid(area.Area) && CanAccess(area.Area) && (area.Window == null || Get<ShopItemActions>().CanOpenWindow(area.Window));
                if (!Get<ShopTravel>().IsOutside || Get<RunOutcome>().Ending != null) return false;
                if (area.Window != null) return Get<ShopItemActions>().CanOpenWindow(area.Window);
                return area.Root == Get<ShopTravel>().OutingGround && (area.Storage == null || area.Storage == Player.Get<PlayerCarryInventory>() || area.Storage == Get<ShopTravel>().OutingBag);
            }
            return Reachable(from) && Reachable(to) && (from.Window == null || from.Window.CanTake()) &&
                (from.Storage is not IItemExportPolicy export || export.CanExportItem(item)) &&
                !(to.Outing && Get<ShopTravel>().OutingBag != null && to.Storage == Get<ShopTravel>().OutingBag && item == Player.Get<PlayerCarryInventory>()[Players.CarrySlot.Backpack]) && !VisitTradeStock.Contains(CurrentVisit, item) && ShopGrid.CanLift(item) &&
                (to.Storage != null || (to.Outing ? Get<ShopTravel>().MayLeaveOnGround(item) : Accepts(item,to.Area))) &&
                to.Window?.Includes(item) != true && (to.Storage is not IStorageInputFilter admission || admission.AcceptsInput(item));
        }
        if (from.Root != GetGrid(from.Area) || to.Root != GetGrid(to.Area)) return false;
        if (from.Storage is IItemExportPolicy exportPolicy && !exportPolicy.CanExportItem(item)) return false;
        if (!CanAccess(from.Area) || !CanAccess(to.Area) || (to.Window == null && !Accepts(item, to.Area))) return false;
        if (from.Window != null && !Get<ShopItemActions>().CanOpenWindow(from.Window)) return false;
        if (to.Window == null) return true;
        if (!Get<ShopItemActions>().CanOpenWindow(to.Window) || VisitTradeStock.Contains(CurrentVisit, item) || to.Window.Includes(item)) return false;
        return to.Storage is not IStorageInputFilter filter || filter.AcceptsInput(item);
    }

    internal int PackSelection(InventorySurface from, InventorySurface to, ISet<IGameItem> selected)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (UsesLayout(from,to)) return PlaceSuggested(from,to,selected,SuggestPlacement(from,to,selected));
        int count = 0;
        var order = new List<SlotPlacement>(selected.Count);
        foreach (var item in selected)
            if (from.Locate(item, out var p)) order.Add(p);
        order.Sort((a,b) => a.MainIndex.CompareTo(b.MainIndex));
        var single = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        foreach (var placement in order)
        {
            var item = placement.Item;
            if (!MayTransfer(from,to,item)) continue;
            single.Clear(); single.Add(item);
            var srcRegion = from.RegionFor(placement.OriginIndex);
            int origin = placement.OriginIndex - srcRegion.Start;
            if (to.Storage != null)
            {
                int available = to.FindPackInput(item);
                if (available < 0) continue;
                int offset = available - to.Region.Start;
                if (TryPlaceSelection(from, to, single, default, offset % to.Region.Width - origin % srcRegion.Width,
                    offset / to.Region.Width - origin / srcRegion.Width)) count++;
                continue;
            }
            bool placed = false;
            for (int y = 0; y < to.Region.Height && !placed; y++)
                for (int x = 0; x < to.Width && !placed; x++)
                {
                    placed = TryPlaceSelection(from,to,single,default,x-origin%srcRegion.Width,y-origin/srcRegion.Width);
                }
            if (placed) count++;
        }
        return count;
    }

    internal bool TryPlaceSelection(InventorySurface from, InventorySurface to, ISet<IGameItem> items, ShopFormation formation, int dx, int dy, bool allowExchange = true)
    {
        RequireAccess();
        if (items.Count == 0) return false;
        changing = true;
        bool placed;
        try { placed = PlaceSelection(from, to, items, formation, dx, dy, allowExchange); }
        finally { changing = false; }
        if (placed && ActiveTrade != null && (!from.Outing && from.Window == null && IsTradeArea(from.Area) || !to.Outing && to.Window == null && IsTradeArea(to.Area)))
            foreach (var item in items) ActiveTrade.UpdateItem(Player,item);
        return placed;
    }

    private bool PlaceSelection(InventorySurface from, InventorySurface to, ISet<IGameItem> items, ShopFormation formation, int dx, int dy, bool allowExchange)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        var moves = new List<InventoryMove>(items.Count);
        HashSet<int> claimed = items.Count > 1 ? new HashSet<int>() : null;
        foreach (var item in items)
        {
            if (!MayTransfer(from, to, item) || !from.Locate(item, out var old)) return false;
            var shape = item.Shape;
            if (formation.Flip && shape.Flip == null) return false;
            var srcRegion = from.RegionFor(old.OriginIndex);
            if (srcRegion.Width <= 0 || to.Region.Width <= 0) return false;
            int origin = old.OriginIndex - srcRegion.Start;
            var p = formation.Project(shape, origin % srcRegion.Width, origin / srcRegion.Width, dx, dy);
            int x = to.IsSocket ? 0 : p.X, y = to.IsSocket ? 0 : p.Y;
            int w = to.IsSocket ? 1 : p.Grid.GetWidth(p.Rotation), h = to.IsSocket ? 1 : p.Grid.GetHeight(p.Rotation);
            if (to.IsSocket && items.Count != 1 || x < 0 || y < 0 || w > to.Width - x || h > to.Region.Height - y) return false;
            if (allowExchange && !from.Outing && !to.Outing && items.Count == 1 && to.Storage is IItemPutReceiver && to.At(x,y) is IGameItem occupant && occupant != item)
                return Exchange(from, to, new InventoryMove { From = old, To = to.Region.Index(x,y), Rotation = p.Rotation, Flipped = p.Flipped,
                    OldRotation = shape.Rotation, OldFlipped = shape.Flip?.Flipped == true });
            bool overlapsSelection = false;
            for (int sy = 0; sy < h; sy++)
                for (int sx = 0; sx < w; sx++)
                {
                    if (!to.IsSocket && !p.Grid.Contains(sx, sy, p.Rotation)) continue;
                    var occupied = to.At(x + sx, y + sy);
                    if (occupied != null)
                    {
                        if (!items.Contains(occupied)) return false;
                        overlapsSelection = true;
                    }
                    if (claimed != null && !claimed.Add(to.Region.Index(x + sx, y + sy))) return false;
                }
            int targetIndex = to.Region.Index(x, y);
            bool flippedChanged = p.Flipped != (shape.Flip?.Flipped == true);
            if (!to.CanAcceptAt(item, targetIndex, p.Rotation, p.Grid, overlapsSelection, flippedChanged)) return false;
            if (!from.Outing && !to.Outing)
            {
                int source = from.Window == null ? old.MainIndex : from.Root.Position(from.Window.Root).MainIndex;
                int target = to.Window == null ? targetIndex : to.Root.Position(to.Window.Root).MainIndex;
                if (!AllowsMove(item, from.Area, source % from.Root.Width, source / from.Root.Width, to.Area, target % to.Root.Width, target / to.Root.Width)) return false;
            }
            moves.Add(new InventoryMove { From = old, To = targetIndex, Rotation = p.Rotation, Flipped = p.Flipped,
                OldRotation = shape.Rotation, OldFlipped = shape.Flip?.Flipped == true });
        }
        if (from.Root == to.Root && ReferenceEquals(from.Storage, to.Storage) && from.Window == to.Window &&
            moves.TrueForAll(m => m.To == m.From.OriginIndex && m.Rotation == m.OldRotation && m.Flipped == m.OldFlipped))
            return false;
        bool complete = false;
        try
        {
            foreach (var move in moves)
            {
                try { if (!from.Remove(move.From)) return false; }
                finally { move.Removed = !from.Locate(move.From.Item,out _); }
            }
            foreach (var move in moves)
            {
                move.Orient(false);
                if (!to.Put(move.From.Item, move.To)) return false;
            }
            complete = true;
            return true;
        }
        finally
        {
            if (!complete) RestoreSelection(from,to,moves);
        }
    }

    private static void RestoreSelection(InventorySurface from, InventorySurface to, List<InventoryMove> moves)
    {
        List<System.Exception> errors = null;
        foreach (var move in moves)
        {
            if (!move.Removed || !to.Locate(move.From.Item,out var placed)) continue;
            try { to.Remove(placed); }
            catch (System.Exception e) { (errors ??= new()).Add(e); }
        }
        foreach (var move in moves)
        {
            var item = move.From.Item;
            if (!move.Removed || item.Lifecycle != ItemLifecycle.Alive || from.Locate(item,out _) || to.Locate(item,out _)) continue;
            try { move.Orient(true); from.Restore(move.From); }
            catch (System.Exception e) { (errors ??= new()).Add(e); }
            finally
            {
                if (item.Lifecycle == ItemLifecycle.Alive && !from.Locate(item,out _))
                {
                    if (from.Window != null) from.Root.RestoreDetached(item);
                    else from.Root.KeepPending(item, move.From.OriginIndex % from.Root.Width, move.From.OriginIndex / from.Root.Width);
                }
            }
        }
        if (errors != null) throw new System.AggregateException(errors);
    }
}
