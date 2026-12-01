using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProbablyOverhaul.Unity;

public interface IOutingWindow : IWindow { void ConfirmLeave(); }

internal sealed class OutingWindow : IOutingWindow, Runtime.IUpdatable
{
    private readonly UnityShopScene scene;
    private ShopSession Shop => scene.Session;
    private ShopViewResources Art => scene.ViewResources;
    private int Cell => Art.CellSize;
    private RectTransform root, inventory, confirmation;
    private ShopItemLayers layers;
    private readonly Dictionary<IGameItem,Image> icons = new(ItemReferenceComparer.Instance);
    private readonly HashSet<IGameItem> selection = new(ItemReferenceComparer.Instance);
    private readonly Dictionary<IGameItem,Image> ghosts = new(ItemReferenceComparer.Instance);
    private OutingGridInput source;
    private Vector2Int pivot;
    private PointerEventData pointer;
    private ShopFormation formation;
    private RectTransform marquee;
    private RectInt selectedBounds;
    private bool selecting;
    private InventorySurface Grid(OutingGridInput input) =>
        Shop.TryOutingSurface(input.Pocket,out var surface) ? surface : default;
    internal bool DropFrom(InventorySurface from, ISet<IGameItem> items, ShopFormation orientation, Vector2Int origin,
        OutingGridInput target, PointerEventData pointer)
    {
        if (!Shop.TryOutingSurface(target.Pocket,out var surface) || !target.CellAt(pointer.position,pointer.pressEventCamera,out var cell)) return false;
        return Shop.TryPlaceSelection(from,surface,items,orientation,cell.x-origin.x,cell.y-origin.y);
    }
    private IGameItem dragged, equippedBag, leftHand, rightHand;
    private RectTransform preview;
    private OutingGridInput lastTarget;
    private Vector2Int lastCell;
    private int groundVersion, bagVersion;
    private IItemGridStorage bag;
    internal OutingWindow(UnityShopScene scene) { this.scene = scene; }
    public void Mount(WindowHost host)
    {
        if (!Shop.IsOutside) throw new InvalidOperationException("Open the outing inventory at a destination.");
        root = WindowUI.Stretch(scene.TravelLayer,"Outing inventory");
        layers = new ShopItemLayers(root.gameObject, Art);
        DrawInventory();
        var destination = Shop.CurrentDestination;
        if (destination?.Activity != null && !(destination.ActivityWindow is { } key && host.IsRegistered(key)))
            MountDefaultActions();
    }
    private void MountDefaultActions()
    {
        var activity = Shop.CurrentDestination.Activity;
        var content = WindowUI.Box(root,"Destination activity",0,0,180,0);
        int y = 0;
        foreach (var entry in activity.Describe(Shop))
        {
            var label = WindowUI.Label(WindowUI.Box(content,"Status",0,y,180,17),Art.Font,11,TextAlignmentOptions.Center);
            label.color = Art.TextColor; label.text = entry.Resolve(Shop.Text); y += 17;
        }
        var button = WindowUI.Box(content,"Action",0,y,180,20);
        var control = WindowUI.Button(WindowUI.Image(button,Art.ButtonNormal,Color.white),() =>
        {
            if (!Shop.TryDoOutingActivity()) return;
            Remove((RectTransform)content.parent); MountDefaultActions();
        });
        control.interactable = activity.Available(Shop);
        var caption = WindowUI.Label(WindowUI.Stretch(button,"Caption"),Art.Font,11,TextAlignmentOptions.Center);
        caption.text = activity.ActionName.Resolve(Shop.Text); caption.color = Art.ButtonTextColor; caption.raycastTarget = false;
        content.sizeDelta = new Vector2(180,y+20);
        var frame = new ShopFloatingWindow(root,content,Art,Shop.CurrentDestination.Title?.Resolve(Shop.Text) ?? Shop.CurrentDestination.Name,null,fixedWindow:true);
        frame.Root.anchorMin = frame.Root.anchorMax = frame.Root.pivot = Vector2.one;
        frame.Root.anchoredPosition = Vector2.zero; frame.Root.gameObject.SetActive(true);
    }
    private static void Remove(RectTransform rect)
    {
        if (!rect) return;
        rect.gameObject.SetActive(false);
        Object.Destroy(rect.gameObject);
    }
    public void Unmount()
    {
        CancelDrag();
        scene.HoverTravelItem(null,null);
        layers?.Dispose(); layers = null;
        Remove(confirmation); confirmation = null;
        Remove(root); root = null;
        icons.Clear();
    }
    public void OnUpdate(double elapsed)
    {
        if (pointer != null && dragged != null && UnityShopScene.RotateSelection(Art,selection,pivot.x,pivot.y,ref formation))
        {
            lastTarget = null; Drag(pointer,false);
        }
        var carry = Shop.Player.Carry;
        if (!Shop.IsOutside) { scene.Windows.Close(this); return; }
        if ((groundVersion != (Shop.OutingGround?.PlacementVersion ?? 0) ||
            equippedBag != carry[CarrySlot.Backpack] || leftHand != carry[CarrySlot.LeftHand] ||
            rightHand != carry[CarrySlot.RightHand] || !ReferenceEquals(bag,Shop.OutingBag) || bagVersion != (bag?.Revision ?? 0))) DrawInventory();
    }
    internal void DrawInventory()
    {
        CancelDrag();
        ClearSelection();
        foreach (var face in icons.Values) layers.Show(face,null);
        icons.Clear(); Remove(inventory);
        var ground = Shop.OutingGround;
        var carry = Shop.Player.Carry;
        equippedBag = carry[CarrySlot.Backpack]; leftHand = carry[CarrySlot.LeftHand]; rightHand = carry[CarrySlot.RightHand];
        bag = Shop.OutingBag;
        groundVersion = ground?.PlacementVersion ?? 0; bagVersion = bag?.Revision ?? 0;
        var body = WindowUI.Box(root,"Travel equipment",0,0,0,0);
        var row = new ShopMachinePanelRow(body,Art);
        int sectionCount = 0;
        if (ground != null)
        {
            var floor = row.Add(null,null,true);
            row.Measure(sectionCount++,ground.Width*Cell,ground.Height*Cell);
            BindGrid(floor,OutingPocket.Ground,ground.Width,ground.Height);
            foreach (var place in ground.Placed)
                AddItem(floor,place.Item,place.OriginIndex % ground.Width,place.OriginIndex / ground.Width);
        }
        Equipment(OutingPocket.LeftHand,"pocket1",leftHand);
        Equipment(OutingPocket.Backpack,"backpack",equippedBag);
        Equipment(OutingPocket.RightHand,"pocket2",rightHand);
        row.Arrange();
        var frame = new ShopFloatingWindow(root,body,Art,Shop.Text("UI","ui_afterhour_ground_title"),null,panelRow:true,fixedWindow:true);
        inventory = frame.Root;
        inventory.anchorMin = inventory.anchorMax = new Vector2(1f/2.1f,0);
        inventory.pivot = new Vector2(.5f,0);
        inventory.anchoredPosition = Vector2.zero;
        inventory.gameObject.SetActive(true);
        if (confirmation) confirmation.SetAsLastSibling();

        void Equipment(OutingPocket pocket,string key,IGameItem item)
        {
            var section = row.Add(Shop.Text("Item","item_expedition_box_label_"+key),null,true);
            var silhouette = pocket == OutingPocket.Backpack
                ? Art.Assets.GetSprite(new("ps", "sprite", "Items/items_backpack2/simple_backpack_medium"))
                : Art.Assets.GetSprite(new("ps", "sprite", "Items/items_container/pouch"));
            int fallbackSize = pocket == OutingPocket.Backpack ? 3*Cell : Cell;
            var shape = item?.Shape;
            Vector2 size = silhouette ? silhouette.rect.size : new Vector2(fallbackSize,fallbackSize);
            if (shape != null) size = new Vector2(shape.Grid.GetWidth(shape.Rotation),shape.Grid.GetHeight(shape.Rotation))*Cell;
            int w = Mathf.RoundToInt(size.x), h = Mathf.RoundToInt(size.y);
            var rect = WindowUI.Box(section,"Equipment",0,0,w,h);
            WindowUI.Image(rect,null,Color.clear).raycastTarget = true;
            var inset = WindowUI.Stretch(rect,"Socket");
            inset.offsetMin = Vector2.one; inset.offsetMax = -Vector2.one;
            WindowUI.Image(inset,Art.MachineSkin.Flat,Art.MachineSkin.SocketColor);
            BindInput(rect,pocket,Mathf.Max(1,w/Cell),Mathf.Max(1,h/Cell));
            if (item != null) AddItem(rect,item,0,0);
            else if (silhouette) WindowUI.Image(WindowUI.Stretch(rect,"Empty slot"),silhouette,new Color(.5f,.5f,.5f,.5f));

            if (pocket == OutingPocket.Backpack && bag != null)
            {
                var grid = bag.Grid;
                var contentsRect = WindowUI.Box(section,"Bag contents",w,0,grid.Width*Cell,grid.Height*Cell);
                BindGrid(contentsRect,OutingPocket.BagContents,grid.Width,grid.Height);
                for (int i = 0; i < grid.Width*grid.Height; i++)
                {
                    var child = bag.GetSlot(grid.Start+i)?.Item;
                    if (child == null || !bag.TryGetPlacement(child,out var place) || place.MainIndex != grid.Start+i) continue;
                    int offset = place.OriginIndex-grid.Start;
                    AddItem(contentsRect,child,offset%grid.Width,offset/grid.Width);
                }
                w += grid.Width*Cell;
                h = Mathf.Max(h,grid.Height*Cell);
            }
            row.Measure(sectionCount++,w,h);
        }
    }

    private void BindGrid(RectTransform rect,OutingPocket pocket,int width,int height)
    {
        WindowUI.Image(rect,null,Color.clear).raycastTarget = true;
        var input = BindInput(rect,pocket,width,height);
        input.Cells = new Image[width,height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                input.Cells[x,y] = WindowUI.Image(WindowUI.Box(rect,"Cell",x*Cell,y*Cell,Cell,Cell),Art.FixtureCell,Art.CellInk);
    }
    private OutingGridInput BindInput(RectTransform rect,OutingPocket pocket,int width,int height)
    {
        var input = rect.gameObject.AddComponent<OutingGridInput>();
        input.Owner = this; input.Pocket = pocket; input.Width = width; input.Height = height;
        return input;
    }
    private Image AddItem(RectTransform parent,IGameItem item,int x,int y,bool transient = false)
    {
        var image = WindowUI.Image(parent,item.DisplayName,Art.SpriteFor(item));
        var shape = item.Shape;
        scene.PositionIcon(image.rectTransform,x,y,shape.Grid,shape.Rotation,shape.Flip?.Flipped == true);
        image.preserveAspect = true; layers.Show(image,item);
        if (!transient) icons.Add(item,image);
        return image;
    }
    private IGameItem At(OutingGridInput input, Vector2Int pos) => input.IsGrid ? Grid(input).At(pos.x,pos.y) :
        input.Pocket == OutingPocket.Backpack ? equippedBag : input.Pocket == OutingPocket.LeftHand ? leftHand : rightHand;

    private ShopWindowTarget Target(OutingGridInput input, IGameItem item)
    {
        if (input.Pocket != OutingPocket.BagContents) return new ShopWindowTarget(input.Pocket,item);
        return bag.TryGetPlacement(item,out var p) ? new ShopWindowTarget(new ShopWindowTarget(OutingPocket.Backpack,equippedBag),bag,p.MainIndex,item) : null;
    }
    internal void Scroll(float delta) => scene.ScrollItemHover(delta);
    internal void Hover(OutingGridInput input, PointerEventData e)
    {
        var item = e != null && input.CellAt(e.position,e.enterEventCamera,out var cell) ? At(input,cell) : null;
        scene.HoverTravelItem(item,e);
    }
    internal void Click(OutingGridInput input, PointerEventData e)
    {
        if (confirmation || !input.CellAt(e.position,e.pressEventCamera,out var position)) return;
        if (e.button == PointerEventData.InputButton.Right && scene.ClearQuickTool()) return;
        if (At(input,position) is { } item && icons.TryGetValue(item,out var icon) && Target(input,item) is { } target)
        {
            var anchor = icon.rectTransform;
            if (e.button == PointerEventData.InputButton.Right) scene.ShowItemMenu(target,e.position,anchor);
            else if (e.button == PointerEventData.InputButton.Left)
            {
                if (scene.PickShopItem(target) || scene.QuickTransfer(Grid(input),item)) return;
                if (e.clickCount >= 2) scene.UseTravelItem(target,anchor);
            }
            return;
        }
        if (e.button == PointerEventData.InputButton.Left && !scene.PickShopItem(null))
            ClearSelection();
    }
    private void ClearSelection()
    {
        if (source && source.Cells != null)
            foreach (var item in selection) PaintSelection(item,false);
        selection.Clear();
    }
    private void PaintSelection(IGameItem item,bool selected)
    {
        var grid = Grid(source);
        if (!grid.Locate(item,out var placement)) return;
        int origin = placement.OriginIndex-grid.Region.Start;
        var shape = item.Shape;
        for (int y = 0; y < shape.Grid.GetHeight(shape.Rotation); y++)
            for (int x = 0; x < shape.Grid.GetWidth(shape.Rotation); x++)
                if (shape.Grid.Contains(x,y,shape.Rotation))
                    source.Cells[origin%source.Width+x,origin/source.Width+y].sprite = selected ? Art.SelectionCell : Art.FixtureCell;
    }
    internal void Begin(OutingGridInput input,PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left || confirmation || !input.CellAt(e.pressPosition,e.pressEventCamera,out var pos)) return;
        e.eligibleForClick = false;
        CancelDrag();
        var item = At(input,pos);
        if (source != input || item == null || !selection.Contains(item)) ClearSelection();
        source = input; pivot = pos;
        if (item == null && input.IsGrid)
        {
            selecting = true;
            selectedBounds = default;
            marquee = UnityShopScene.CreateSelectionBand(input.Rect);
            Drag(e,false); return;
        }
        if (!ShopGrid.CanLift(item) || !icons.ContainsKey(item)) return;
        selection.Add(item); dragged = item;
        scene.PlayHandling(item, true);
        formation = new ShopFormation(pos.x,pos.y,0,false,selection.Count == 1);
        foreach (var selected in selection)
        {
            var ghost = AddItem(root,selected,0,0,true);
            var group = ghost.gameObject.AddComponent<CanvasGroup>(); group.alpha = Art.DragOpacity; group.blocksRaycasts = false;
            ghosts.Add(selected,ghost);
            icons[selected].gameObject.SetActive(false);
        }
        Drag(e,false);
    }

    internal void Drag(PointerEventData e,bool commit)
    {
        if (selecting)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(source.Rect,e.position,e.pressEventCamera,out var local);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(source.Rect,e.pressPosition,e.pressEventCamera,out var start);
            var min = Vector2.Min(local,start);
            var max = Vector2.Max(local,start);
            var rect = source.Rect.rect;
            marquee.anchoredPosition = (max+min)*.5f-rect.center;
            marquee.sizeDelta = max-min;
            var low = Vector2Int.Max(Vector2Int.zero,Vector2Int.FloorToInt(new Vector2(min.x-rect.xMin,rect.yMax-max.y)/Cell));
            var high = Vector2Int.Min(new Vector2Int(source.Width,source.Height),Vector2Int.CeilToInt(new Vector2(max.x-rect.xMin,rect.yMax-min.y)/Cell));
            var bounds = high.x > low.x && high.y > low.y ? new RectInt(low, high-low) : default;
            if (!bounds.Equals(selectedBounds))
            {
                selectedBounds = bounds;
                ClearSelection();
                foreach (var cell in bounds.allPositionsWithin)
                    if (At(source,cell) is { } selected && ShopGrid.CanLift(selected) && selection.Add(selected))
                        PaintSelection(selected,true);
            }
            if (commit) CancelDrag();
            return;
        }
        if (dragged == null) return;
        pointer = e;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root,e.position,e.pressEventCamera,out var cursor);
        Vector2 anchor = new(cursor.x-root.rect.xMin,cursor.y-root.rect.yMax);
        var hit = e.pointerCurrentRaycast.gameObject;
        var target = hit ? hit.GetComponentInParent<OutingGridInput>() : null;
        if (target != null && target.Owner != this) target = null;
        var targetCell = Vector2Int.zero;
        if (target != null && target.IsGrid && !target.CellAt(e.position,e.pressEventCamera,out targetCell)) target = null;
        Vector2Int delta = targetCell-pivot;
        if (selection.Count == 1 && target != null && target.IsGrid)
        {
            var shape = dragged.Shape;
            var pose = formation.Project(shape,0,0);
            int w = pose.Grid.GetWidth(pose.Rotation), h = pose.Grid.GetHeight(pose.Rotation);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(target.Rect,e.position,e.pressEventCamera,out var p);
            delta = new Vector2Int(Mathf.RoundToInt((p.x-target.Rect.rect.xMin)/Cell-w*.5f)+w/2,
                Mathf.RoundToInt((target.Rect.rect.yMax-p.y)/Cell-h*.5f)+h/2)-pivot;
        }
        if (commit)
        {
            bool moved = false;
            try
            {
                if (target != null && Shop.TryOutingSurface(target.Pocket,out var to))
                    moved = Shop.TryPlaceSelection(Grid(source),to,selection,formation,delta.x,delta.y);
                else if (hit && scene.TryTravelDropSurface(hit,e,out var other,out var at))
                    moved = Shop.TryPlaceSelection(Grid(source),other,selection,formation,at.x-pivot.x,at.y-pivot.y);
            }
            finally { scene.PlayHandling(dragged,false); CancelDrag(); }
            if (moved) { scene.RefreshAfterInventoryAction(); DrawInventory(); }
            return;
        }
        bool repaint = lastTarget != target || lastCell != delta || !preview;
        if (repaint)
        {
            Remove(preview); preview = null; lastTarget = target; lastCell = delta;
            if (target != null) { preview = WindowUI.Stretch(target.Rect,"Placement"); preview.SetSiblingIndex(target.IsGrid ? target.Width*target.Height : 1); }
        }
        foreach (var selected in selection)
        {
            var shape = selected.Shape;
            int x = 0, y = 0;
            if (source.IsGrid)
            {
                var grid = Grid(source);
                if (!grid.Locate(selected,out var placement)) continue;
                int offset = placement.OriginIndex-grid.Region.Start; x = offset%grid.Width; y = offset/grid.Width;
            }
            var pos = formation.Project(shape,x,y,delta.x,delta.y);
            var icon = ghosts[selected].rectTransform;
            int w=pos.Grid.GetWidth(pos.Rotation), h=pos.Grid.GetHeight(pos.Rotation);
            scene.PositionIcon(icon,pos.X-targetCell.x,pos.Y-targetCell.y,pos.Grid,pos.Rotation,pos.Flipped);
            icon.anchoredPosition += anchor + (selection.Count == 1 ? new Vector2((w/2-w*.5f)*Cell,(h*.5f-h/2)*Cell) : new Vector2(-Cell*.5f,Cell*.5f));
            if (!repaint || !preview) continue;
            for (int sy=0; sy<(target.IsGrid?h:target.Height); sy++)
                for (int sx=0; sx<(target.IsGrid?w:target.Width); sx++)
                {
                    int tx=target.IsGrid?pos.X+sx:sx, ty=target.IsGrid?pos.Y+sy:sy;
                    if ((uint)tx >= target.Width || (uint)ty >= target.Height || target.IsGrid && !pos.Grid.Contains(sx,sy,pos.Rotation)) continue;
                    var other = At(target,new Vector2Int(tx,ty));
                    bool valid = target.IsGrid ? other == null || selection.Contains(other) : selection.Count == 1 && Shop.CanMoveOutingItem(selected,target.Pocket);
                    WindowUI.Image(WindowUI.Box(preview,"Cell",tx*Cell,ty*Cell,Cell,Cell),valid ? Art.Highlight : Art.BlockedCell,Color.white).raycastTarget = false;
                }
        }
    }
    private void CancelDrag()
    {
        foreach (var entry in ghosts)
        {
            layers.Show(entry.Value,null); Remove(entry.Value.rectTransform);
            if (icons.TryGetValue(entry.Key,out var icon)) icon.gameObject.SetActive(true);
        }
        ghosts.Clear();
        Remove(marquee); marquee = null; selecting = false;
        Remove(preview); preview = null; dragged = null; pointer = null; lastTarget = null;
    }
    internal bool CancelConfirmation()
    {
        if (!confirmation) return false;
        Remove(confirmation); confirmation = null; return true;
    }
    public void ConfirmLeave()
    {
        if (confirmation) return;
        CancelDrag();
        if (Art.ConfirmationPanel != null)
        {
            confirmation = ShopConfirmationOverlay.Open(scene.TravelLayer, Art, Shop.Text("Mechanic","afterhour_items_lost_warning"),
                Shop.Text("Mechanic","afterhour_confirm_leave"), Shop.Text("Mechanic","afterhour_confirm_cancel"),
                () => scene.ReturnFromTrip(true), Cancel);
            return;
        }
        var body = WindowUI.Box(root,"Leave",0,0,228,64);
        var message = WindowUI.Label(WindowUI.Box(body,"Warning",0,0,228,40),Art.Font,11,TextAlignmentOptions.Center);
        message.color = Art.TextColor; message.text = Shop.Text("Mechanic","afterhour_items_lost_warning");
        void Cancel() { Remove(confirmation); confirmation = null; }
        Choice(0,"afterhour_confirm_leave",() => scene.ReturnFromTrip(true)); Choice(115,"afterhour_confirm_cancel",Cancel);
        var frame = new ShopFloatingWindow(root,body,Art,Shop.Text("UI","afterhour_return_action"),Cancel);
        confirmation = frame.Root;
        confirmation.anchorMin = confirmation.anchorMax = confirmation.pivot = new Vector2(.5f,.5f);
        confirmation.anchoredPosition = Vector2.zero; confirmation.gameObject.SetActive(true);
        void Choice(int x,string key,Action act)
        {
            var rect = WindowUI.Box(body,key,x,42,113,22);
            WindowUI.Button(WindowUI.Image(rect,Art.ButtonNormal,Color.white),act);
            var label = WindowUI.Label(WindowUI.Stretch(rect,"Caption"),Art.Font,11,TextAlignmentOptions.Center);
            label.text = Shop.Text("Mechanic",key); label.color = Art.ButtonTextColor; label.raycastTarget = false;
        }
    }
}

internal sealed class OutingGridInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler, IScrollHandler
{
    internal OutingWindow Owner;
    internal OutingPocket Pocket;
    internal int Width, Height;
    internal Image[,] Cells;
    internal bool IsGrid => Pocket is OutingPocket.Ground or OutingPocket.BagContents;
    internal RectTransform Rect => (RectTransform)transform;
    internal bool CellAt(Vector2 screen, Camera camera,out Vector2Int cell)
    {
        cell = default;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Rect,screen,camera,out var p) || !Rect.rect.Contains(p)) return false;
        cell = new Vector2Int(Mathf.Clamp(Mathf.FloorToInt((p.x-Rect.rect.xMin)*Width/Rect.rect.width),0,Width-1),
            Mathf.Clamp(Mathf.FloorToInt((Rect.rect.yMax-p.y)*Height/Rect.rect.height),0,Height-1));
        return true;
    }
    public void OnPointerEnter(PointerEventData e) => Owner.Hover(this,e);
    public void OnPointerMove(PointerEventData e) => Owner.Hover(this,e);
    public void OnPointerExit(PointerEventData e) => Owner.Hover(this,null);
    public void OnScroll(PointerEventData e) => Owner.Scroll(e.scrollDelta.y);
    public void OnPointerClick(PointerEventData e) { if (!e.dragging) Owner.Click(this,e); }
    public void OnBeginDrag(PointerEventData e) => Owner.Begin(this,e);
    public void OnDrag(PointerEventData e) => Owner.Drag(e,false);
    public void OnEndDrag(PointerEventData e) => Owner.Drag(e,true);
}
