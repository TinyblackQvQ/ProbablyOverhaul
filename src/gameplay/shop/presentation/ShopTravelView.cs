using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Items;
using System;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

public sealed partial class UnityShopScene : IUpdatable, IFixedUpdatable, ILateUpdatable
{
    private static readonly ShapeGrid noBackpackChoice = ShapeGrid.Rectangle(3, 3);
    private SceneHost outsideHost;
    private RectTransform travelLayer;
    internal RectTransform TravelLayer => travelLayer;

    private IGameItem hoverTravel;
    private UnityEngine.EventSystems.PointerEventData travelPointer;
    internal void HoverTravelItem(IGameItem item,UnityEngine.EventSystems.PointerEventData pointer)
    { hoverTravel = item; travelPointer = pointer; }
    internal bool TryTravelDropSurface(GameObject hit,UnityEngine.EventSystems.PointerEventData pointer,out InventorySurface surface,out Vector2Int cell)
    {
        if (hit.GetComponentInParent<ShopGridPointer>() is { } grid)
        { surface = new InventorySurface(shop,grid.Area); cell = CellAt(GetView(grid.Area),pointer.position,pointer.pressEventCamera); return true; }
        if (hit.GetComponentInParent<ShopInnerSlot>() is { } slot && openInventories.TryGetValue(slot.Target.Item,out var window) && window.Layout != null)
        {
            surface = new InventorySurface(shop,slot.Target,window.Layout,window.Storage,slot.Section);
            int offset = slot.Index - surface.Region.Start;
            cell = new Vector2Int(offset % surface.Region.Width,offset / surface.Region.Width);
            return offset >= 0 && offset < surface.Region.Width * surface.Region.Height;
        }
        surface = default; cell = default; return false;
    }
    internal void UseTravelItem(ShopWindowTarget target,RectTransform anchor)
    {
        if (!PresentItemWindow(target,anchor)) shop.TryActivate(target);
    }
    private void BindTravel(ItemRuntimeContext runtime)
    {
        if (shop.SceneRegistry != null) outsideHost = new SceneHost(shop.SceneRegistry, runtime, shop.PrepareDestinationScene);
        travelLayer = WindowUI.Stretch(root.parent, "After hours");
        shop.DestinationChanged += ShowDestination;
        if (shop.IsOutside) ShowDestination();
    }
    private void ShowTransit()
    {
        if (!shop.CanOpenTransit) return;
        if (!Windows.Close(ShopWindows.Transit)) ToggleWindow(ShopWindows.TravelPacking);
    }

    internal IWindow CreatePackingWindow()
    {
        var bags = shop.GetTravelBackpacks();
        const int emptyChoice = 1;
        int cell = visuals.CellSize;
        const int columns = 24, rows = 12;
        var body = new GameObject("Travel choices", typeof(RectTransform)).GetComponent<RectTransform>();
        body.sizeDelta = new Vector2(columns * cell, rows * cell);
        var grid = WindowUI.Image(body, visuals.FixtureCell, visuals.CellInk);
        grid.type = UnityEngine.UI.Image.Type.Tiled;
        ShopFloatingWindow frame = null;
        void Close()
        {
            if (Windows.IsMounted(frame)) Windows.Close(frame);
            else if (frame.Root != null) UnityEngine.Object.Destroy(frame.Root.gameObject);
        }
        string title = shop.Text("Mechanic", "response_afterhours_title");
        frame = new ShopFloatingWindow(WindowRoot, body, visuals, title, Close);
        var size = frame.Root.sizeDelta;
        frame.Root.anchoredPosition = new Vector2((WindowRoot.rect.width-size.x)/2, (size.y-WindowRoot.rect.height)/2);
        // The REV13 response window packs item-shaped choices in row-major order.
        // Only the visual proxies live here. The selected item stays in its holder until departure.
        var occupied = new bool[columns * rows];
        var choiceHint = new GameObject("Choice hint",typeof(RectTransform)).GetComponent<RectTransform>();
        choiceHint.SetParent(body,false);
        var hintLabel = WindowUI.Label(WindowUI.Box(choiceHint,"Choice",0,0,columns*cell,cell*2),visuals.Font,11,TMPro.TextAlignmentOptions.Left);
        hintLabel.color = visuals.TextColor;
        hintLabel.raycastTarget = false;
        choiceHint.anchorMin = choiceHint.anchorMax = choiceHint.pivot = new Vector2(0,1);
        choiceHint.gameObject.SetActive(false);
        int pageStart = 0;
        var previous = new System.Collections.Generic.Stack<int>();
        var entries = new System.Collections.Generic.List<GameObject>();
        void Draw()
        {
            foreach (var obj in entries) { obj.SetActive(false); UnityEngine.Object.Destroy(obj); }
            entries.Clear(); Array.Clear(occupied, 0, occupied.Length);
            int next = pageStart;
            for (; next < bags.Count + emptyChoice; next++)
            {
                var bag = next < emptyChoice ? null : bags[next - emptyChoice];
                var sprite = bag == null ? visuals.Assets.GetSprite(new("ps", "sprite", "Items/items_container/bag")) : visuals.SpriteFor(bag);
                var shape = bag == null ? noBackpackChoice : bag.Shape.Grid;
                int w = shape.Width, h = shape.Height, index = -1;
                for (int y = 0; y <= rows-h && index < 0; y++)
                    for (int x = 0; x <= columns-w && index < 0; x++)
                    {
                        bool free = true;
                        for (int dy = 0; dy < h && free; dy++)
                            for (int dx = 0; dx < w; dx++)
                                if (shape.Contains(dx,dy) && occupied[(y+dy)*columns+x+dx]) { free = false; break; }
                        if (free) index = y*columns+x;
                    }
                if (index < 0) { if (next == pageStart) continue; break; }
                for (int dy = 0; dy < h; dy++)
                    for (int dx = 0; dx < w; dx++)
                        if (shape.Contains(dx,dy)) occupied[index+dy*columns+dx] = true;
                string title = bag == null ? shop.Text("Mechanic","response_afterhours_no_backpack") :
                    string.Format(shop.Text("Mechanic","response_afterhours_select_backpack"),bag.DisplayName);
                var zone = WindowUI.Box(body,title,index%columns*cell,index/columns*cell,w*cell,h*cell);
                entries.Add(zone.gameObject);
                var overlay = WindowUI.Stretch(zone,"Hovered cells");
                var cells = new System.Collections.Generic.List<UnityEngine.UI.Image>();
                for (int dy = 0; dy < h; dy++)
                    for (int dx = 0; dx < w; dx++)
                        if (shape.Contains(dx,dy))
                            cells.Add(WindowUI.Image(WindowUI.Box(overlay,"Cell",dx*cell,dy*cell,cell,cell),visuals.HoverCell,Color.white));
                overlay.gameObject.SetActive(false);
                var face = WindowUI.Image(WindowUI.Stretch(zone,"Item"),sprite,Color.white);
                face.preserveAspect = true;
                bool armed = false;
                var hint = zone.gameObject.AddComponent<PackingHint>();
                hint.Grid = shape;
                WindowUI.Button(face,() =>
                {
                    if (armed || visuals.SingleClickChoice?.Invoke() != false) { Windows.Close(frame); OpenTravelMap(bag); return; }
                    armed = true;
                    foreach (var tile in cells) tile.sprite = visuals.Highlight;
                    hintLabel.text = shop.Text("Mechanic","handler_activate_click_again") + shop.Text("Mechanic","handler_activate_confirm") +
                        shop.Text("Mechanic","handler_activate_activation_of") + title;
                }).transition = UnityEngine.UI.Selectable.Transition.None;
                hint.Show = show =>
                {
                    armed = false;
                    foreach (var tile in cells) tile.sprite = visuals.HoverCell;
                    overlay.gameObject.SetActive(show);
                    choiceHint.gameObject.SetActive(show);
                    if (!show) return;
                    hintLabel.text = title;
                    choiceHint.anchoredPosition = zone.anchoredPosition + Vector2.down*h*cell;
                    choiceHint.SetAsLastSibling();
                };
            }
            void Page(bool forward)
            {
                var zone = WindowUI.Box(body,"Page", (forward ? columns-2 : 0)*cell,rows*cell,cell*2,cell);
                entries.Add(zone.gameObject);
                WindowUI.Button(WindowUI.Image(zone,visuals.ButtonNormal,Color.white),() =>
                {
                    if (forward) { previous.Push(pageStart); pageStart = next; } else pageStart = previous.Pop();
                    Draw();
                });
                WindowUI.Label(WindowUI.Stretch(zone,"Page direction"),visuals.Font,12,TMPro.TextAlignmentOptions.Center).text = forward ? "▶" : "◀";
            }
            if (previous.Count > 0) Page(false);
            if (next < bags.Count + emptyChoice) Page(true);
        }
        Draw();
        return frame;
    }
    internal IWindow CreateTransitWindow() => new ShopTransitWindow(visuals.Transit, WindowRoot, shop, TravelTo);

    public void OpenTravelMap(IGameItem backpack = null)
    {
        if (!shop.CanOpenTransit) return;
        var window = Windows.Open(ShopWindows.Transit);
        if (window is ITravelDestinationWindow map) map.SelectBackpack(backpack);
        else if (backpack != null)
        {
            Windows.Close(window);
            throw new InvalidOperationException("A transit window accepting a selected backpack must implement ITravelDestinationWindow.");
        }
    }

    public void TravelTo(OutsideDestinationDefinition route, IGameItem selected = null)
    {
        if (!shop.CanTravelTo(route)) return;
        var fade = travelLayer.GetComponent<ShopNightTransition>() ?? travelLayer.gameObject.AddComponent<ShopNightTransition>();
        fade.Play(travelLayer, () =>
        {
            if (!shop.TryTravelTo(route.Id, selected) && shop.CanOpenTransit) Windows.Open(ShopWindows.TravelPacking);
        });
    }
    private readonly System.Collections.Generic.List<GameObject> suspendedShop = new();

    private void SetShopVisible(bool visible)
    {
        if (visible)
        {
            foreach (var obj in suspendedShop) if (obj != null) obj.SetActive(true);
            suspendedShop.Clear();
        }
        else
        {
            HideItemHover();
            foreach (var obj in visuals.ShopOnly)
                if (obj != null && obj.activeSelf) { suspendedShop.Add(obj); obj.SetActive(false); }
        }
        windowLayer.SetParent(visible ? root : travelLayer,false);
        root.gameObject.SetActive(visible);
        pointerLayer.gameObject.SetActive(true);
    }

    private Scenes.IWindow activityWindow;
    private GameObject stage, returnControl;
    private void ClearStage()
    {
        if (stage != null) { stage.SetActive(false); UnityEngine.Object.Destroy(stage); }
        if (returnControl != null) { returnControl.SetActive(false); UnityEngine.Object.Destroy(returnControl); }
        stage = returnControl = null;
    }
    private void ShowDestination()
    {
        while (Windows.Count > 0) Windows.CloseTop();
        activityWindow = null;
        if (homeStockView != null) ClearMerchantView();
        var destination = shop.CurrentDestination;
        if (destination != null && visuals.Transit == null) throw new InvalidOperationException("Shop travel layout is missing.");
        outsideHost?.Close();
        if (destination?.SceneId is { } id)
        {
            if (outsideHost == null) throw new InvalidOperationException("This shop has no registered scene host.");
            outsideHost.Open(shop.SceneRegistry.Get(id));
        }
        if (destination == null) Audio.Channel<Audio.BackgroundChannel>().Play(Gameplay.GameAudio.Shop);
        else if (destination.Ambience is { } cue) Audio.Channel<Audio.BackgroundChannel>().Play(cue);
        if (destination == null && statusPanel != null && statusPanel.transform.parent == travelLayer)
            statusPanel.transform.SetParent(actions,false);
        SetShopVisible(destination == null);
        ClearStage();
        if (destination == null)
        {
            foreach (var view in views)
                if (view.DrawnPlacementVersion != view.Grid.PlacementVersion) RefreshItems(view);
            return;
        }
        if (!destination.SceneId.HasValue && destination.StageArtwork != null &&
            visuals.Transit.Backdrops.TryGetValue(destination.StageArtwork, out var backdrop))
        {
            var surface = WindowUI.Stretch(travelLayer, destination.StageArtwork);
            surface.SetAsFirstSibling();
            var aspect = surface.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
            aspect.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio = backdrop.rect.width / backdrop.rect.height;
            WindowUI.Image(surface, backdrop, Color.white);
            if (shop.HasMerchantCounters && visuals.Transit.TradeAreas.TryGetValue(destination.StageArtwork,out var hotspot))
            {
                var tablet = WindowUI.Stretch(surface,"Trade tablet");
                tablet.anchorMin = hotspot.Tablet.min; tablet.anchorMax = hotspot.Tablet.max;
                tablet.offsetMin = tablet.offsetMax = Vector2.zero;
                WindowUI.Button(WindowUI.Image(tablet,null,Color.clear),OpenTrade);
            }
            stage = surface.gameObject;
        }
        if (shop.HasMerchantCounters) ShowMerchantView();
        if (destination.Activity != null || destination.UsesCarriedInventory && !shop.HasMerchantCounters)
            Windows.Open(ShopWindows.Outing);
        windowLayer.SetAsLastSibling(); pointerLayer.SetAsLastSibling();
        if (destination.ActivityWindow is { } windowId && Windows.IsRegistered(windowId))
        {
            activityWindow = Windows.Open(windowId);
            return;
        }
        var button = visuals.Transit.ReturnButton(travelLayer);
        returnControl = button.gameObject;
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
        rect.anchoredPosition = new Vector2(-10, 10); rect.localScale = Vector3.one * .5f;
        button.GetComponentInChildren<TMPro.TMP_Text>(true).text = shop.Text("UI", "afterhour_return_action");
        WindowControls.Bind(button, RequestReturn);
        button.interactable = true;
    }
    private GridView homeStockView, homeCounterView;
    private RectTransform merchantSurface;
    private void ShowMerchantView()
    {
        homeCounterView = GetView(ShopArea.Counter);
        homeStockView = GetView(ShopArea.FrontCounter);
        merchantSurface = WindowUI.Stretch(travelLayer, "Merchant counters");
        GridView Table(ShopArea area, Vector2 anchor, Vector2 pivot)
        {
            var view = AddGrid(area, area.ToString(), .85f, true, model: shop.GetGrid(area), parent: merchantSurface);
            view.Root.anchorMin = view.Root.anchorMax = anchor;
            view.Root.pivot = pivot;
            view.Root.anchoredPosition = Vector2.zero;
            RefreshItems(view);
            return view;
        }
        var stock = Table(ShopArea.FrontCounter, new Vector2(.785f,.90f), Vector2.up);
        var counter = Table(ShopArea.Counter, new Vector2(.32f,.45f), Vector2.up);
        if (shop.CurrentDestination.StageArtwork != null && visuals.Transit.TradeAreas.TryGetValue(shop.CurrentDestination.StageArtwork,out var layout))
        {
            var placement = merchantSurface.gameObject.AddComponent<MerchantCounterLayout>();
            placement.Bind(layout,(area,position) =>
            {
                var table = area == ShopArea.FrontCounter ? stock.Root : counter.Root;
                table.anchorMin = table.anchorMax = Vector2.up;
                table.anchoredPosition = position;
            });
            return;
        }
        var button = visuals.Transit.ReturnButton(merchantSurface);
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 0);
        rect.anchoredPosition = new Vector2(10,10); rect.localScale = Vector3.one * .5f;
        button.GetComponentInChildren<TMPro.TMP_Text>(true).text = visuals.Ui("trade");
        WindowControls.Bind(button, OpenTrade); button.interactable = true;
        windowLayer.SetParent(travelLayer, false);
        pointerLayer.gameObject.SetActive(true);
    }
    private void ClearMerchantView()
    {
        ClearGroup();
        ClearInventorySelection();
        hoverSurface = null; hoverInnerSlot = null; hoverPointer = null; HideItemHover();
        foreach (var area in new[] { ShopArea.FrontCounter, ShopArea.Counter })
            foreach (var icon in GetView(area).Icons) itemLayers.Show(icon, null);
        views[(int)ShopArea.Counter] = homeCounterView;
        views[(int)ShopArea.FrontCounter] = homeStockView;
        homeCounterView = homeStockView = null;
        merchantSurface.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(merchantSurface.gameObject);
    }
    internal void RequestReturn()
    {
        if (!shop.HasMerchantCounters && shop.OutingGround?.IsEmpty == false)
        {
            if (Windows.Open(ShopWindows.Outing) is IOutingWindow window) window.ConfirmLeave();
        }
        else ReturnFromTrip(false);
    }
    internal void ReturnFromTrip(bool abandon)
    {
        var fade = travelLayer.GetComponent<ShopNightTransition>() ?? travelLayer.gameObject.AddComponent<ShopNightTransition>();
        fade.Play(travelLayer, () => shop.TryReturnFromOutside(abandon));
    }
    private void ReleaseTravel()
    {
        if (homeStockView != null) ClearMerchantView();
        shop.DestinationChanged -= ShowDestination;
        outsideHost?.Dispose();
        outsideHost = null;
        ClearStage();
        if (suspendedShop.Count != 0) SetShopVisible(true);
        if (travelLayer != null) UnityEngine.Object.Destroy(travelLayer.gameObject);
    }
    public void OnUpdate(double elapsedSeconds)
    {
        if (homeStockView != null)
        {
            var counter = GetView(ShopArea.Counter);
            var stock = GetView(ShopArea.FrontCounter);
            bool refresh = counter.DrawnPlacementVersion != counter.Grid.PlacementVersion || stock.DrawnPlacementVersion != stock.Grid.PlacementVersion;
            if (counter.DrawnPlacementVersion != counter.Grid.PlacementVersion) RefreshItems(counter);
            if (stock.DrawnPlacementVersion != stock.Grid.PlacementVersion) RefreshItems(stock);
            if (TabletVisible && (refresh || weighedVersion != counter.Grid.PlacementVersion || offerVersion != stock.Grid.PlacementVersion ||
                tabletCredits != shop.Player.Credits || tabletBudget != shop.CustomerBudget)) RefreshTablet();
            if (moving && dragPointer != null) UpdateDragOrientation();
            else if (dragInventory != null && !innerBand) UpdateInnerOrientation();
        }
        if (shop.IsOutside && Windows != null)
        {
            Windows.TryGetOpen(ShopWindows.Outing,out var inventory);
            if (Input.GetKeyDown(KeyCode.Escape) && shop.Ending == null)
            {
                bool dismissed = inventory is OutingWindow ow && ow.CancelConfirmation();
                if (!dismissed && visuals.Pause?.CloseSettings?.Invoke() != true && !WindowUI.TryDismissDropdown() && !shop.CancelPicking() && !ClearQuickTool())
                {
                    if (Windows.Top != null && Windows.Top != activityWindow && Windows.Top != inventory) Windows.CloseTop();
                    else TogglePause();
                }
            }
            windowInput.Update(Windows);
            UpdateInventories();
            DrawItemHover();
        }
        Windows?.Update(elapsedSeconds);
        outsideHost?.UpdateMounted(elapsedSeconds);
    }
    public void OnFixedUpdate(double elapsedSeconds)
    {
        shop?.OnFixedUpdate(elapsedSeconds);
        outsideHost?.OnFixedUpdate(elapsedSeconds);
    }
    public void OnLateUpdate(double elapsedSeconds) => outsideHost?.OnLateUpdate(elapsedSeconds);
}

internal sealed class MerchantCounterLayout : MonoBehaviour
{
    private MerchantStageLayout layout;
    private Action<ShopArea,Vector2> place;

    internal void Bind(MerchantStageLayout layout,Action<ShopArea,Vector2> place)
    {
        this.layout = layout;
        this.place = place;
        OnRectTransformDimensionsChange();
    }

    private void OnRectTransformDimensionsChange() => layout?.PositionCounters(((RectTransform)transform).rect.size,place);
}

internal sealed class PackingHint : MonoBehaviour, ICanvasRaycastFilter, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
{
    internal ShapeGrid Grid;
    public bool IsRaycastLocationValid(Vector2 screen,Camera camera)
    {
        var rect = (RectTransform)transform;
        if (Grid == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,screen,camera,out var point)) return false;
        var bounds = rect.rect;
        int x = Mathf.FloorToInt((point.x-bounds.xMin)*Grid.Width/bounds.width);
        int y = Mathf.FloorToInt((bounds.yMax-point.y)*Grid.Height/bounds.height);
        return (uint)x < Grid.Width && (uint)y < Grid.Height && Grid.Contains(x,y);
    }
    internal Action<bool> Show;
    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData _) => Show?.Invoke(true);
    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData _) => Show?.Invoke(false);
}
