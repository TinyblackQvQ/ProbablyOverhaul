using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Gameplay;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private UnitySceneApplication inventorySettings;
    internal void BindInventorySettings(UnitySceneApplication settings)
    {
        inventorySettings=settings;
        if (shop!=null) shop.FollowStorageLayout=settings.FollowStorageLayout.AppliedValue;
    }
    private InventorySurface suggestedFrom,suggestedTo;
    private System.Collections.Generic.IReadOnlyList<GridMove> suggested;
    private int sourceLayoutRevision, targetLayoutRevision, suggestedPolicy, previewPolicyVersion;
    private void ReleaseLayoutPreview()
    {
        suggested = null;
        suggestedFrom = default;
        suggestedTo = default;
    }
    private System.Collections.Generic.IReadOnlyList<GridMove> LayoutPreview(InventorySurface from,InventorySurface to,System.Collections.Generic.ISet<IGameItem> items)
    {
        int src=from.Panel?.Revision??from.Root.Revision, dst=to.Panel?.Revision??to.Root.Revision;
        if (suggested!=null && suggestedPolicy==shop.PlacementPolicyVersion && src==sourceLayoutRevision && dst==targetLayoutRevision &&
            from.Root==suggestedFrom.Root && from.Storage==suggestedFrom.Storage && from.Section==suggestedFrom.Section &&
            to.Root==suggestedTo.Root && to.Storage==suggestedTo.Storage && to.Section==suggestedTo.Section) return suggested;
        suggestedFrom=from; suggestedTo=to; suggestedPolicy=shop.PlacementPolicyVersion;
        sourceLayoutRevision=src; targetLayoutRevision=dst;
        return suggested=shop.SuggestPlacement(from,to,items);
    }
    private void PaintSuggested(InventorySurface to,System.Collections.Generic.IReadOnlyList<GridMove> plan)
    {
        foreach (var move in plan)
        {
            if (move.Item==null || (uint)move.Rotation>3 || !to.Region.ContainsIndex(move.Origin)) continue;
            var shape=move.Item.Shape;
            var grid=move.Flipped==(shape.Flip?.Flipped==true)?shape.Grid:shape.Grid.Mirrored();
            int start=move.Origin-to.Region.Start;
            for (int y=0;y<grid.GetHeight(move.Rotation);y++)
                for (int x=0;x<grid.GetWidth(move.Rotation);x++)
                    if (grid.Contains(x,y,move.Rotation)) PaintInventoryCell(to,start%to.Region.Width+x,start/to.Region.Width+y,true);
        }
    }
    private string slotPutHint;
    private bool watchingPut;
    private SlotPutResult lastPut;
    private ShopInnerSlot lastInnerPreview;
    private (ShopArea Area, Vector2Int Cell)? lastOuterPreview;
    private int innerSourceVersion, innerDestinationVersion;
    private Vector2Int lastNestedOffset;
    private bool nestedPreviewValid, nestedPrecise, lastSuggestedLayout;

    private bool DragSurfaces(PointerEventData pointer, out InventorySurface from, out InventorySurface to,
        out Vector2Int delta, out ShopInnerSlot slot, out (ShopArea Area, Vector2Int Cell)? outer)
    {
        from = dragInventory == null ? new InventorySurface(shop, groupArea) :
            new InventorySurface(shop, dragInventory.Target, dragInventory.Layout, dragInventory.Storage, EffectiveInnerSection(dragInventory, innerStart.Section));
        slot = pointer.pointerCurrentRaycast.gameObject?.GetComponentInParent<ShopInnerSlot>();
        outer = slot == null ? DropCell(pointer) : null;
        var pivot = dragInventory == null ? grab : innerPivot;
        if (slot != null && slot.Index >= 0 && openInventories.TryGetValue(slot.Target.Item, out var inventory))
        {
            to = new InventorySurface(shop, inventory.Target, inventory.Layout, inventory.Storage, slot.Section);
            int cell = slot.Index - to.Region.Start;
            var cellPosition = new Vector2Int(cell % to.Region.Width, cell / to.Region.Width);
            delta = cellPosition - pivot;
            if (formation.Centered && !to.IsSocket && ghostImages.Count > 0)
            {
                var rect = (RectTransform)slot.transform;
                var point = LocalPoint(rect, GhostCenterScreen(), pointer.enterEventCamera);
                var within = new Vector2((point.x - rect.rect.xMin) / rect.rect.width, (rect.rect.yMax - point.y) / rect.rect.height);
                delta = CenteredOffset(cellPosition + within, singleSpan, pivot);
            }
            return true;
        }
        if (outer.HasValue)
        {
            to = new InventorySurface(shop, outer.Value.Area);
            delta = PlacementOffset(GetView(outer.Value.Area), outer.Value.Cell, pivot, pointer);
            return true;
        }
        to = default; delta = default; return false;
    }

    private bool TryExchangeAtPointer(PointerEventData pointer)
    {
        if (!DragSurfaces(pointer, out var from, out var to, out _, out var slot, out _) || slot == null ||
            slot.Item == null || to.Storage is not IItemPutReceiver) return false;
        var selection = dragInventory?.Selection ?? group;
        if (selection.Count != 1) return false;
        foreach (var item in selection)
            return shop.MayTransfer(from, to, item) &&
                ItemDropTarget.Offer(slot.Item, item, ItemDropPhase.Preview, out _) == ItemDropResult.Pass &&
                shop.TryExchangeAt(from, to, item, slot.Index, formation);
        return false;
    }

    private void PlaceInventorySelection(PointerEventData pointer)
    {
        if (!DragSurfaces(pointer, out var from, out var to, out var delta, out var hit, out var outer)) return;
        var items = dragInventory?.Selection ?? group;
        bool empty=hit!=null?hit.Item==null:outer.HasValue && to.At(outer.Value.Cell.x,outer.Value.Cell.y)==null;
        if (empty && !formation.Changed && !PreciseModifier() && shop.UsesLayout(from,to))
        {
            shop.PlaceSuggested(from, to, items, LayoutPreview(from, to, items));
            RefreshItems(GetView(from.Area)); if (from.Area!=to.Area) RefreshItems(GetView(to.Area));
            UpdateInventories(); return;
        }
        bool multiSection = from.Section < 0;
        if (items.Count > 1 && (multiSection || from.Window != to.Window && !formation.Changed && !PreciseModifier()))
            shop.PackSelection(from, to, items);
        else shop.TryPlaceSelection(from, to, items, formation, delta.x, delta.y);
        RefreshItems(GetView(from.Area));
        if (to.Area != from.Area) RefreshItems(GetView(to.Area));
        UpdateInventories();
    }

    private void PreviewInventoryDrag(PointerEventData pointer)
    {
        if (!DragSurfaces(pointer, out var from, out var to, out var delta, out var slot, out var outer))
        {
            if (nestedPreviewValid) ClearPlacementPreview();
            return;
        }
        var items = dragInventory?.Selection ?? group;
        bool multiSection = from.Section < 0;
        bool precise = !multiSection && (items.Count == 1 || formation.Changed || PreciseModifier() || from.Window == to.Window);
        int sv = from.Panel?.Revision ?? from.Root.PlacementVersion, dv = to.Panel?.Revision ?? to.Root.PlacementVersion;
        // An external admission rule can change without moving either item. Query only the active single-item drop.
        bool suggestedLayout = (slot == null || slot.Item == null) && !formation.Changed && !PreciseModifier() && shop.UsesLayout(from,to);
        bool checkPut = !suggestedLayout && slot != null && items.Count == 1 && to.Storage is IItemPutReceiver;
        bool checkExchange = checkPut && slot.Item != null && !items.Contains(slot.Item);
        SlotPutResult put = default;
        if (checkPut)
            foreach (var item in items)
            {
                if (!from.Locate(item, out var placed) || !shop.MayTransfer(from, to, item))
                { put = SlotPutResult.Reject("transfer_unavailable"); break; }
                var srcRegion = from.RegionFor(placed.OriginIndex);
                if (srcRegion.Width <= 0) { put = SlotPutResult.Reject("transfer_unavailable"); break; }
                int origin = placed.OriginIndex - srcRegion.Start;
                var p = formation.Project(item.Shape, origin % srcRegion.Width, origin / srcRegion.Width, delta.x, delta.y);
                if (checkExchange) put = shop.PreviewExchange(from, to, item, slot.Index, p.Rotation, p.Grid);
                else if (to.IsSocket || to.Region.Contains(p.X,p.Y))
                {
                    int index = to.IsSocket ? slot.Index : to.Region.Index(p.X,p.Y);
                    put = ((IItemPutReceiver)to.Storage).PreviewPut(new SlotPutRequest(item, index, p.Rotation, false, p.Grid));
                }
                else put = SlotPutResult.InsufficientSpace();
            }
        if (lastNestedOffset == delta && lastSuggestedLayout == suggestedLayout && watchingPut == checkPut && put.Status == lastPut.Status && put.Reason == lastPut.Reason &&
            ReferenceEquals(put.ReturnedItem, lastPut.ReturnedItem) && nestedPreviewValid && slot == lastInnerPreview && outer == lastOuterPreview &&
            sv == innerSourceVersion && dv == innerDestinationVersion && nestedPrecise == precise &&
            previewPolicyVersion == shop.PlacementPolicyVersion && !TargetChanged) return;
        previewPolicyVersion = shop.PlacementPolicyVersion;
        ClearPlacementPreview();
        lastNestedOffset = delta;
        watchingPut = checkPut;
        lastSuggestedLayout = suggestedLayout;
        lastPut = put;
        if (checkPut && !checkExchange && !put.Accepted) slotPutHint = visuals.Ui(put.Reason ?? "transfer_unavailable");
        nestedPreviewValid = true; lastInnerPreview = slot; lastOuterPreview = outer;
        innerSourceVersion = sv; innerDestinationVersion = dv; nestedPrecise = precise;
        int hoveredCell = slot == null ? 0 : slot.Index - to.Region.Start;
        var cursor = slot == null ? outer.Value.Cell : new Vector2Int(hoveredCell % to.Region.Width, hoveredCell / to.Region.Width);
        var occupant = to.At(cursor.x, cursor.y);
        if (occupant != null && !items.Contains(occupant))
        {
            WatchDropTarget(occupant);
            bool usable = false;
            if (checkExchange && !put.Accepted && to.IsSocket) slotPutHint = visuals.Ui(put.Reason ?? "transfer_unavailable");
            foreach (var item in items)
            {
                if (from.Storage is IItemExportPolicy policy && !policy.CanExportItem(item)) continue;
                if (VisitTradeStock.Contains(shop.CurrentVisit, item) || to.Window != null && !shop.Get<ShopItemActions>().CanOpenWindow(to.Window, readOnly: true)) continue;
                bool inspecting = VisitTradeStock.Contains(shop.CurrentVisit, occupant) || to.Window != null && VisitTradeStock.Contains(shop.CurrentVisit, to.Window.Root);
                if (inspecting && shop.Get<ShopItemActions>().TryCommissionWork(occupant, item, out _) && ShopItemActions.MayDropOn(item, occupant)) { usable = true; break; }
                if (!inspecting && checkExchange && put.Accepted)
                {
                    var result = ItemDropTarget.Offer(occupant, item, ItemDropPhase.Preview, out _);
                    usable = result != ItemDropResult.Reject;
                    slotPutHint = result == ItemDropResult.Pass ? visuals.Ui("put_exchange") + " " + put.ReturnedItem.DisplayName : null;
                    break;
                }
                if (inspecting ? item.TryGet<Gameplay.IItemInspectionTool>(out var tool) && tool.CanInspect(occupant)
                    : ShopItemActions.MayDropOn(item, occupant)) { slotPutHint = null; usable = true; break; }
            }
            if (!to.Locate(occupant, out var placement)) return;
            int pos = placement.OriginIndex - to.Region.Start;
            var shape = occupant.Shape;
            for (int y = 0; y < (to.IsSocket ? 1 : shape.Grid.GetHeight(shape.Rotation)); y++)
                for (int x = 0; x < (to.IsSocket ? 1 : shape.Grid.GetWidth(shape.Rotation)); x++)
                    if (to.IsSocket || shape.Grid.Contains(x,y,shape.Rotation)) PaintInventoryCell(to, pos % to.Region.Width+x, pos / to.Region.Width+y, usable);
            return;
        }
        if (suggestedLayout)
        { PaintSuggested(to,LayoutPreview(from,to,items)); return; }
        if (!precise && (from.Window != to.Window || multiSection))
        {
            bool accepts = false;
            foreach (var item in items)
                if (shop.MayTransfer(from,to,item) && (to.Storage == null || to.FindPackInput(item) >= 0)) { accepts = true; break; }
            for (int y = 0; y < to.Region.Height; y++)
                for (int x = 0; x < to.Width; x++)
                    PaintInventoryCell(to, x, y, accepts && to.At(x,y) == null);
            return;
        }
        foreach (var item in items)
        {
            if (!from.Locate(item, out var original)) continue;
            var srcRegion = from.RegionFor(original.OriginIndex);
            if (srcRegion.Width <= 0) continue;
            int origin = original.OriginIndex - srcRegion.Start;
            var p = formation.Project(item.Shape, origin % srcRegion.Width, origin / srcRegion.Width, delta.x, delta.y);
            bool overlapsSelection = false;
            int pw = to.IsSocket ? 1 : p.Grid.GetWidth(p.Rotation), ph = to.IsSocket ? 1 : p.Grid.GetHeight(p.Rotation);
            bool inBounds = to.IsSocket || p.X >= 0 && p.Y >= 0 && pw <= to.Width - p.X && ph <= to.Region.Height - p.Y;
            if (!to.IsSocket && inBounds)
            {
                for (int sy = 0; sy < ph && !overlapsSelection; sy++)
                    for (int sx = 0; sx < pw; sx++)
                        if (p.Grid.Contains(sx, sy, p.Rotation) && to.At(p.X + sx, p.Y + sy) is { } held && items.Contains(held))
                        { overlapsSelection = true; break; }
            }
            bool admitted = inBounds && shop.MayTransfer(from, to, item) && (!checkPut || put.Accepted || overlapsSelection && put.Status == SlotPutStatus.InsufficientSpace);
            if (admitted && !checkPut && to.Storage != null)
            {
                int targetIndex = to.IsSocket ? slot.Index : to.Region.Index(p.X, p.Y);
                bool flippedChanged = p.Flipped != (item.Shape.Flip?.Flipped == true);
                admitted = to.CanAcceptAt(item, targetIndex, p.Rotation, p.Grid, overlapsSelection, flippedChanged);
            }
            if (to.IsSocket)
            {
                PaintInventoryCell(to,0,0,admitted && items.Count == 1 && (checkPut ? put.Accepted : to.FindPackInput(item) >= 0 || items.Contains(to.At(0,0))));
                continue;
            }
            for (int y = 0; y < p.Grid.GetHeight(p.Rotation); y++)
                for (int x = 0; x < p.Grid.GetWidth(p.Rotation); x++)
                {
                    int col = p.X+x, row = p.Y+y;
                    if ((uint)col >= to.Width || (uint)row >= to.Region.Height || !p.Grid.Contains(x,y,p.Rotation)) continue;
                    var held = to.At(col,row);
                    PaintInventoryCell(to,col,row,admitted && (held == null || items.Contains(held)));
                }
        }
    }

    internal void PaintInventoryCell(InventorySurface surface, int x, int y, bool valid)
    {
        if ((uint)x >= surface.Width || (uint)y >= surface.Region.Height) return;
        if (surface.Window == null) { PaintCell(GetView(surface.Area), x, y, valid); return; }
        var slot = openInventories[surface.Window.Item].CellsByIndex[surface.Region.Index(x,y)];
        if (slot.Preview == null)
        {
            slot.Preview = WindowUI.Stretch((RectTransform)slot.transform, "Drop preview").gameObject.AddComponent<Image>();
            slot.Preview.raycastTarget = false;
        }
        slot.Preview.enabled = true; slot.Preview.sprite = valid ? visuals.Highlight : visuals.BlockedCell;
        slot.Preview.color = visuals.CellInk;
        placementCells.Add(slot.Preview);
    }
}
