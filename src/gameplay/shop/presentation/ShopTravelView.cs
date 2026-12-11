using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Items;
using System;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene : IUpdatable, IFixedUpdatable, ILateUpdatable
{
    private static readonly ShapeGrid noBackpackChoice = ShapeGrid.Rectangle(3, 3);
    private SceneHost outsideHost;
    private RectTransform travelLayer;
    internal RectTransform TravelLayer => travelLayer;

    private OutingGridInput hoverTravel;
    private UnityEngine.EventSystems.PointerEventData travelPointer;
    internal void HoverTravelGrid(OutingGridInput grid, UnityEngine.EventSystems.PointerEventData pointer)
    {
        if (pointer == null && hoverTravel != grid) return;
        hoverTravel = pointer == null ? null : grid;
        travelPointer = pointer;
        if (pointer == null) HideItemHover();
    }
    internal Vector2Int TravelPlacementOffset(OutingGridInput target, Vector2Int cell, Vector2Int pivot,
        UnityEngine.EventSystems.PointerEventData pointer) =>
        target.IsGrid && formation.Centered && ghostImages.Count > 0
            ? CenteredOffset(target.GridPoint(GhostCenterScreen(), pointer.enterEventCamera), singleSpan, pivot)
            : cell - pivot;

    internal bool TryTravelDropSurface(GameObject hit, UnityEngine.EventSystems.PointerEventData pointer,
        Vector2 ghostCenter, Vector2Int pivot, Vector2Int? span, out InventorySurface surface, out Vector2Int offset)
    {
        Vector2 point;
        if (hit.GetComponentInParent<ShopGridPointer>() is { } grid)
        {
            surface = new InventorySurface(shop, grid.Area);
            point = GridPoint(GetView(grid.Area), span.HasValue ? ghostCenter : pointer.position, pointer.enterEventCamera);
        }
        else if (hit.GetComponentInParent<ShopInnerSlot>() is { } slot &&
            openInventories.TryGetValue(slot.Target.Item, out var window) && window.Layout != null)
        {
            surface = new InventorySurface(shop, slot.Target, window.Layout, window.Storage, slot.Section);
            int index = slot.Index - surface.Region.Start;
            if ((uint)index >= surface.Region.Width * surface.Region.Height) { offset = default; return false; }
            var rect = (RectTransform)slot.transform;
            var p = LocalPoint(rect, span.HasValue && !surface.IsSocket ? ghostCenter : pointer.position, pointer.enterEventCamera);
            point = new Vector2(index % surface.Region.Width + (p.x - rect.rect.xMin) / rect.rect.width,
                index / surface.Region.Width + (rect.rect.yMax - p.y) / rect.rect.height);
        }
        else { surface = default; offset = default; return false; }

        offset = span.HasValue && !surface.IsSocket ? CenteredOffset(point, span.Value, pivot) : Vector2Int.FloorToInt(point) - pivot;
        return true;
    }
    internal void UseTravelItem(ShopWindowTarget target,RectTransform anchor, Vector2 screenPoint)
    {
        if (DispatchPointerInteraction(target, Gameplay.ItemInteractionKind.DoubleClick,
            Gameplay.ToolTarget.ForItem(target.Item), 0, 2, screenPoint) != Gameplay.ItemInteractionResult.Pass) return;
        if (!PresentItemWindow(target,anchor,screenPoint: screenPoint)) shop.Get<ShopItemActions>().TryActivate(target);
    }
    private void BindTravel(ItemRuntimeContext runtime)
    {
        if (shop.SceneRegistry != null) outsideHost = new SceneHost(shop.SceneRegistry, runtime, shop.Get<ShopTravel>().PrepareDestinationScene);
        travelLayer = WindowUI.Stretch(root.parent, "After hours");
        shop.Get<ShopTravel>().DestinationChanged += ShowDestination;
        if (shop.Get<ShopTravel>().IsOutside) ShowDestination();
    }
    private void ShowTransit()
    {
        if (!shop.Get<ShopTravel>().CanOpenTransit) return;
        if (!Windows.Close(ShopWindows.Transit)) ToggleWindow(ShopWindows.TravelPacking);
    }

    internal IWindow CreatePackingWindow()
    {
        var bags = shop.Get<ShopTravel>().GetTravelBackpacks();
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
        if (!shop.Get<ShopTravel>().CanOpenTransit) return;
        if (!Windows.IsOpen(ShopWindows.Transit)) PlayItemEffect(ShopSounds.Door);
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
        if (!shop.Get<ShopTravel>().CanTravelTo(route)) return;
        var fade = travelLayer.GetComponent<ShopNightTransition>() ?? travelLayer.gameObject.AddComponent<ShopNightTransition>();
        fade.Play(travelLayer, () =>
        {
            if (!shop.Get<ShopTravel>().TryTravelTo(route.Id, selected) && shop.Get<ShopTravel>().CanOpenTransit) Windows.Open(ShopWindows.TravelPacking);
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
        if (visible) RefreshSidearm();
        pointerLayer.gameObject.SetActive(true);
    }

    private Scenes.IWindow activityWindow;
    private GameObject stage, returnControl;
    private MerchantStageLayout merchantArtwork;
    private TMPro.TMP_Text merchantBalance, merchantReturn;
    private long? shownMerchantBalance;
    private int merchantLanguageRevision;
    private void ClearStage()
    {
        if (stage != null) { stage.SetActive(false); UnityEngine.Object.Destroy(stage); }
        if (returnControl != null) { returnControl.SetActive(false); UnityEngine.Object.Destroy(returnControl); }
        if (merchantArtwork != null)
        {
            if (merchantArtwork.SceneryRenderer != null)
                merchantArtwork.SceneryRenderer.sprite = merchantArtwork.DefaultBackdrop;
            merchantArtwork.Scenery.SetActive(false);
        }
        merchantArtwork = null;
        merchantBalance = merchantReturn = null;
        shownMerchantBalance = null;
        stage = returnControl = null;
    }
    private void ShowDestination()
    {
        while (Windows.Count > 0) Windows.CloseTop();
        activityWindow = null;
        if (homeStockView != null) ClearMerchantView();
        var destination = shop.Get<ShopTravel>().CurrentDestination;
        if (destination != null && visuals.Transit == null) throw new InvalidOperationException("Shop travel layout is missing.");
        outsideHost?.Close();
        if (destination?.SceneId is { } id)
        {
            if (outsideHost == null) throw new InvalidOperationException("This shop has no registered scene host.");
            outsideHost.Open(shop.SceneRegistry.Get(id));
        }
        if (destination == null)
        {
            var background = Audio.Channel<Audio.BackgroundChannel>();
            if (background.Play(Gameplay.GameAudio.Shop) == null) background.Stop();
        }
        else if (destination.Ambience is { } cue) Audio.Channel<Audio.BackgroundChannel>().Play(cue);
        UpdateDeck();
        SetShopVisible(destination == null);
        ClearStage();
        if (destination == null)
        {
            InvalidateGrids();
            RefreshChangedGrids();
            return;
        }
        var backdropOverride = !destination.SceneId.HasValue
            ? (visuals.Assets ?? shop.Catalog.Results.Get(Content.BuiltInFlows.Assets))?.GetSprite(destination.StageBackdropSprite ?? ShopArtwork.DestinationBackdrop(destination.Id))
            : null;
        if (!destination.SceneId.HasValue && destination.StageArtwork != null && shop.Get<ShopTravel>().HasMerchantCounters &&
            visuals.Transit.TradeAreas.TryGetValue(destination.StageArtwork, out merchantArtwork))
        {
            if (backdropOverride != null && merchantArtwork.SceneryRenderer != null)
                merchantArtwork.SceneryRenderer.sprite = backdropOverride;
            merchantArtwork.Scenery.SetActive(true);
        }
        else if (!destination.SceneId.HasValue)
        {
            Sprite backdrop = backdropOverride ?? (destination.StageArtwork != null &&
                visuals.Transit.Backdrops.TryGetValue(destination.StageArtwork, out var fallback) ? fallback : null);
            if (backdrop != null)
            {
                var surface = WindowUI.Stretch(travelLayer, destination.StageArtwork ?? destination.Id.Id);
                surface.SetAsFirstSibling();
                var aspect = surface.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
                aspect.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent;
                aspect.aspectRatio = backdrop.rect.width / backdrop.rect.height;
                WindowUI.Image(surface, backdrop, Color.white);
                stage = surface.gameObject;
            }
        }
        if (shop.Get<ShopTravel>().HasMerchantCounters) ShowMerchantView();
        if (destination.Activity != null || destination.UsesCarriedInventory)
            Windows.Open(ShopWindows.Outing);
        windowLayer.SetAsLastSibling(); pointerLayer.SetAsLastSibling();
        if (destination.ActivityWindow is { } windowId && Windows.IsRegistered(windowId))
        {
            activityWindow = Windows.Open(windowId);
            return;
        }
        if (merchantArtwork != null) return;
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
        GridView Table(ShopArea area, Vector2 anchor)
        {
            bool stock = area == ShopArea.FrontCounter;
            var view = AddGrid(area, area.ToString(), stock ? .01f : .15f, stock, model: shop.GetGrid(area), parent: merchantSurface);
            view.Root.anchorMin = view.Root.anchorMax = anchor;
            view.Root.pivot = Vector2.up;
            view.Root.anchoredPosition = Vector2.zero;
            RefreshItems(view);
            return view;
        }
        var stock = Table(ShopArea.FrontCounter, new Vector2(.785f,.90f));
        var counter = Table(ShopArea.Counter, new Vector2(.32f,.45f));
        if (merchantArtwork == null)
            merchantSurface.gameObject.AddComponent<FallbackMerchantStockClamp>().Bind(merchantSurface, travelLayer, stock.Root);
        if (merchantArtwork != null)
        {
            var art = merchantArtwork;
            var tablet = WindowUI.Stretch(merchantSurface,"Trade tablet");
            tablet.SetAsFirstSibling();
            WindowUI.Button(WindowUI.Image(tablet,null,Color.clear),OpenTrade);
            var controls = WindowUI.Box(merchantSurface,"Merchant controls",0,0,0,0);
            controls.anchorMin = controls.anchorMax = controls.pivot = new Vector2(.5f,.5f);
            controls.anchoredPosition = Vector2.zero;
            var leave = art.ReturnButton.Build(controls, "ReturnButton");
            merchantReturn = art.ReturnCaption.Build((RectTransform)leave.transform, "Return caption");
            var ink = leave.gameObject.AddComponent<MerchantReturnInk>();
            ink.Bind(merchantReturn, art.ReturnInk);
            WindowControls.Bind(leave, RequestReturn);
            merchantBalance = art.Balance.Build(controls,"Merchant balance");
            merchantBalance.rectTransform.anchoredPosition = art.BalancePosition;
            merchantBalance.color = art.BalanceInk;
            merchantLanguageRevision = -1;
            DrawMerchantLabels();
            var placement = merchantSurface.gameObject.AddComponent<MerchantCounterLayout>();
            placement.Bind(art, tablet, controls, (area,position) =>
            {
                var table = area == ShopArea.FrontCounter ? stock.Root : counter.Root;
                table.anchorMin = table.anchorMax = Vector2.up;
                table.anchoredPosition = position + new Vector2(2,-2);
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
    private void DrawMerchantLabels()
    {
        if (merchantArtwork == null) return;
        if (shownMerchantBalance != shop.Player.Get<IPlayerWallet>().Balance)
        {
            shownMerchantBalance = shop.Player.Get<IPlayerWallet>().Balance;
            merchantBalance.text = shownMerchantBalance.Value + merchantArtwork.Currency;
        }
        if (merchantLanguageRevision == shop.Texts.Revision) return;
        merchantLanguageRevision = shop.Texts.Revision;
        merchantReturn.text = merchantArtwork.ReturnLabel();
    }
    private void ClearMerchantView()
    {
        ClearGroup();
        ClearInventorySelection();
        hoverSurface = null; hoverInnerSlot = null; hoverPointer = null; HideItemHover();
        foreach (var area in new[] { ShopArea.FrontCounter, ShopArea.Counter })
        {
            var view = GetView(area);
            view.Grid.LayoutChanged -= InvalidateGrids;
            foreach (var icon in view.Icons) itemLayers.Show(icon, null);
        }
        views[(int)ShopArea.Counter] = homeCounterView;
        views[(int)ShopArea.FrontCounter] = homeStockView;
        homeCounterView = homeStockView = null;
        merchantSurface.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(merchantSurface.gameObject);
    }
    internal void RequestReturn()
    {
        if (shop.Get<ShopTravel>().OutingGround?.IsEmpty == false)
        {
            if (Windows.Open(ShopWindows.Outing) is IOutingWindow window) window.ConfirmLeave();
        }
        else ReturnFromTrip(false);
    }
    internal void ReturnFromTrip(bool abandon)
    {
        var fade = travelLayer.GetComponent<ShopNightTransition>() ?? travelLayer.gameObject.AddComponent<ShopNightTransition>();
        fade.Play(travelLayer, () => { if (shop.Get<ShopTravel>().TryReturnFromOutside(abandon)) PlayItemEffect(ShopSounds.Door); });
    }
    private void ReleaseTravel()
    {
        if (homeStockView != null) ClearMerchantView();
        shop.Get<ShopTravel>().DestinationChanged -= ShowDestination;
        outsideHost?.Dispose();
        outsideHost = null;
        ClearStage();
        if (suspendedShop.Count != 0) SetShopVisible(true);
        if (travelLayer != null) UnityEngine.Object.Destroy(travelLayer.gameObject);
    }
    public void OnUpdate(double elapsedSeconds)
    {
        FlushDeferredUi();
        if (homeStockView != null)
        {
            DrawMerchantLabels();
            var counter = GetView(ShopArea.Counter);
            var stock = GetView(ShopArea.FrontCounter);
            if (TabletVisible && (weighedVersion != counter.Grid.PlacementVersion || offerVersion != stock.Grid.PlacementVersion ||
                tabletCredits != shop.Player.Get<IPlayerWallet>().Balance || tabletBudget != shop.Get<ShopCounterTrade>().CustomerBudget)) RefreshTablet();
            if (moving && dragPointer != null) UpdateDragOrientation();
            else if (dragInventory != null && !innerBand) UpdateInnerOrientation();
        }
        if (shop.Get<ShopTravel>().IsOutside && Windows != null)
        {
            UpdateDeck();
            bool keyboardConsumed = !Windows.IsOpen(ShopWindows.Pause) && HandleWindowKeyboard();
            Windows.TryGetOpen(ShopWindows.Outing,out var inventory);
            if (!keyboardConsumed && Input.GetKeyDown(KeyCode.Escape) && shop.Get<RunOutcome>().Ending == null)
            {
                bool dismissed = inventory is IOutingConfirmationWindow outing && outing.CancelConfirmation();
                if (!dismissed && visuals.Pause?.CloseSettings?.Invoke() != true && !WindowUI.TryDismissDropdown() && !shop.Get<ShopItemActions>().CancelPicking() && !ClearQuickTool())
                {
                    if (Windows.Top != null && Windows.Top != activityWindow && Windows.Top != inventory) Windows.CloseTop();
                    else TogglePause();
                }
            }
            windowInput.Update(Windows);
            UpdateInventories();
            DrawItemHover();
            spriteHighlight.Sync();
        }
        double uiElapsed = runtime?.Loop is { IsUpdating: true } loop ? loop.RealFrameSeconds : elapsedSeconds;
        Windows?.Update(uiElapsed);
        outsideHost?.UpdateMounted(elapsedSeconds);
    }
    public void OnFixedUpdate(double elapsedSeconds)
    {
        shop?.OnFixedUpdate(elapsedSeconds);
        outsideHost?.OnFixedUpdate(elapsedSeconds);
    }
    public void OnLateUpdate(double elapsedSeconds)
    {
        FlushDeferredUi();
        outsideHost?.OnLateUpdate(elapsedSeconds);
        RefreshChangedGrids();
        if (!root) return;
        // The installed inventory canvas is switched off for both customer close-ups.
        if (UpdateCounterView()) return;
        if (root.gameObject.activeInHierarchy) UpdatePointerAndCounter();
    }
}

internal sealed class MerchantCounterLayout : MonoBehaviour
{
    private MerchantStageLayout layout;
    private Action<ShopArea,Vector2> place;
    private RectTransform tablet, controls;

    internal void Bind(MerchantStageLayout layout,RectTransform tablet,RectTransform controls,Action<ShopArea,Vector2> place)
    {
        this.layout = layout;
        this.place = place;
        this.tablet = tablet;
        this.controls = controls;
        OnRectTransformDimensionsChange();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (layout == null) return;
        var viewport = ((RectTransform)transform).rect.size;
        if (viewport.x <= 0 || viewport.y <= 0) return;
        layout.PositionCounters(viewport,place);
        var area = layout.TabletViewport();
        tablet.anchorMin = area.min; tablet.anchorMax = area.max;
        tablet.offsetMin = tablet.offsetMax = Vector2.zero;
        float scale = viewport.x / layout.ReferenceWidth;
        controls.sizeDelta = viewport / scale;
        controls.localScale = Vector3.one * scale;
    }
}

internal sealed class MerchantReturnInk : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler,
    UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler
{
    private TMPro.TMP_Text label;
    private UnityEngine.UI.ColorBlock ink;
    private bool hovered;
    internal void Bind(TMPro.TMP_Text label, UnityEngine.UI.ColorBlock ink)
    { this.label = label; this.ink = ink; label.color = ink.normalColor; }
    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData _) { hovered = true; label.color = ink.highlightedColor; }
    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData _) { hovered = false; label.color = ink.normalColor; }
    public void OnPointerDown(UnityEngine.EventSystems.PointerEventData _) => label.color = ink.pressedColor;
    public void OnPointerUp(UnityEngine.EventSystems.PointerEventData _) => label.color = hovered ? ink.highlightedColor : ink.normalColor;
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

internal sealed class FallbackMerchantStockClamp : MonoBehaviour
{
    private RectTransform surface, fallback, stock;
    internal void Bind(RectTransform merchantSurface, RectTransform travelLayer, RectTransform stockRoot)
    {
        surface = merchantSurface;
        fallback = travelLayer;
        stock = stockRoot;
        Apply();
    }
    private void OnRectTransformDimensionsChange() => Apply();
    private void Apply()
    {
        if (stock == null) return;
        float viewportW = surface != null && surface.rect.width > 0f ? surface.rect.width : fallback != null ? fallback.rect.width : 0f;
        float gridW = stock.sizeDelta.x * Mathf.Abs(stock.localScale.x);
        if (viewportW <= 0f || gridW <= 0f) return;
        bool overflow = viewportW * .785f + gridW > viewportW * .985f;
        stock.anchorMin = stock.anchorMax = new Vector2(overflow ? .985f : .785f, .90f);
        stock.pivot = new Vector2(overflow ? 1f : 0f, 1f);
    }
}
