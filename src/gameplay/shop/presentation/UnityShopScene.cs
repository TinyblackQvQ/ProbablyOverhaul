using ProbablyOverhaul.Presentation;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Shop controls on the installed window canvas. Placements are owned by the new session.</summary>
public partial class UnityShopScene : IUnityWindowScene, IShopWindowScene, ILanguageRoot
{
    /// <summary>Original shop paper styling for windows mounted through this scene's window host.</summary>
    public PaperFormControls PaperForm => visuals.PaperForm;
    private MenuResources resources;
    private ItemRuntimeContext runtime;
    private ShopSession shop;
    private readonly List<Action> deferredUi = new();
    private bool flushingUi;

    /// <summary>Defers repeated UI refreshes emitted during fixed-step simulation ticks until the frame update.</summary>
    public Action CoalesceUi(Action refresh)
    {
        if (refresh == null) throw new ArgumentNullException(nameof(refresh));
        bool queued = false;
        Action run = () =>
        {
            if (!queued) return;
            queued = false;
            refresh();
        };
        return () =>
        {
            if (runtime?.Loop.IsInFixedStep == true)
            {
                if (queued) return;
                queued = true;
                deferredUi.Add(run);
                return;
            }
            queued = false;
            refresh();
        };
    }

    private void FlushDeferredUi()
    {
        if (flushingUi || deferredUi.Count == 0) return;
        flushingUi = true;
        try
        {
            for (int i = 0; i < deferredUi.Count; i++) deferredUi[i]();
        }
        finally
        {
            deferredUi.Clear();
            flushingUi = false;
        }
    }
    private ShopViewResources visuals;
    private Action save, leave;
    private IDisposable soundListener;
    private RectTransform root;
    private RectTransform actions;
    private RectTransform windowLayer;
    private readonly WindowInput windowInput = new();
    private CanvasGroup frontCounterInput;
    private ShopShutter shutter;
    private GameObject powerShade;
    private readonly GridView[] views = new GridView[(int)ShopArea.Facilities + 1];
    private ShopStatusPanel statusPanel;
    private ShopConsoleView console;
    private Manufacturing.Editor.GunModEditorWindow gunModEditor;
    private ShopCounterConversation counterConversation;
    private ShopWindowTarget quickTool;
    private bool quickToolSticky;
    private ShopSpriteHighlight spriteHighlight;
    private ShopItemLayers itemLayers;
    private readonly Dictionary<Resources.ResourceId, SceneAnchorEntry> anchors = new();
    private static KeyCode[] dispatchableKeys;
    private ShopInputEvent inputEvent;
    private int scrollConsumedFrame = -1;
    public ShopItemLayers ItemLayers => itemLayers;
    public ShopSpriteHighlight SpriteHighlight => spriteHighlight;
    public ShopItemTooltip Tooltip => tooltip;
    public IReadOnlyDictionary<Resources.ResourceId, SceneAnchorEntry> Anchors => anchors;
    public bool TryGetAnchor(Resources.ResourceId id, out SceneAnchorEntry anchor) => anchors.TryGetValue(id, out anchor);
    public void RegisterAnchor(SceneAnchorEntry anchor)
    {
        if (anchor == null) throw new ArgumentNullException(nameof(anchor));
        anchors[anchor.Id] = anchor;
    }
    /// <summary>Mounts a GameObject under the requested scene anchor (e.g., <see cref="ShopAnchors.ShutterFrame"/>) copying its sorting layer.</summary>
    public GameObject MountWorldBanner(string name, Resources.ResourceId anchorId, int sortingOffset = -1, Resources.ResourceId? sortingSourceAnchor = null)
    {
        if (!TryGetAnchor(anchorId, out var anchor) || anchor.Transform == null) return null;
        var go = new GameObject(string.IsNullOrEmpty(name) ? "ShopBanner" : name, typeof(UnityEngine.Rendering.SortingGroup));
        go.transform.SetParent(anchor.Transform, false);
        go.layer = anchor.GameObjectLayer;
        var sort = anchor;
        if (sortingSourceAnchor is { } srcId && TryGetAnchor(srcId, out var srcAnchor)) sort = srcAnchor;
        var sg = go.GetComponent<UnityEngine.Rendering.SortingGroup>();
        sg.sortingLayerID = sort.SortingLayerID;
        sg.sortingOrder = sort.SortingOrder + sortingOffset;
        return go;
    }

    public GameObject ViewRoot => root != null ? root.gameObject : null;
    public ShopSession Session => shop;
    public bool IsMounted => root != null;
    public bool IsDraggingItem => moving || dragInventory != null;
    public bool IsAlternateCounterView => counterMode != CounterViewMode.Shop;
    public bool IsQuickToolActive => quickTool != null;
    public bool TryEquipQuickTool(ShopWindowTarget target, bool sticky = false) => SetQuickTool(target, sticky);
    public WindowHost Windows { get; private set; }
    public RectTransform WindowRoot => windowLayer;
    public ShopShutter Shutter => shutter;
    /// <summary>Raised at the end of <see cref="Mount"/>, before <see cref="SceneDefinition{TScene}.Extend"/> extensions mount. Extensions should initialize in <see cref="ISceneExtension.Mount"/> instead of subscribing here.</summary>
    public event Action<UnityShopScene> SceneMounted;
    public event Action<UnityShopScene> SceneUnmounting;
    public event Action<bool> ShutterChanged;
    public event Action<IGameItem> HoveredItemChanged;
    public event Action SceneTicked;
    public IGameItem CurrentHoveredItem { get; private set; }
    public Audio.AudioSystem Audio { get; private set; }
    private IDisposable shopSounds, languageRoot;
    internal UnityShopScene() { }
    internal UnityShopScene(MenuResources resources, ShopSession shop, Action save, Action leave, ShopViewResources visuals)
        => Attach(resources, shop, save, leave, visuals);

    internal void Attach(MenuResources resources, ShopSession shop, Action save, Action leave, ShopViewResources visuals)
    {
        this.resources = resources;
        this.shop = shop;
        this.save = save;
        this.leave = leave;
        this.visuals = visuals ?? throw new ArgumentNullException(nameof(visuals));
    }

    public void Mount(ItemRuntimeContext runtime)
    {
        runtime.RequireMainThread();
        this.runtime = runtime;
        WindowUI.DefaultFont = visuals.Font;
        if (visuals.Dialogue == null) throw new InvalidOperationException("Shop dialogue layout is missing.");
        if (visuals.Pause == null) throw new InvalidOperationException("Shop pause layout is missing.");
        shop.Localize = visuals.Translate;
        if (resources.TextEffects != null && resources.TextEffects.TryGetValue(Content.StandardTextEffects.Typewriter, out var effect))
            visuals.RevealText = effect.Effect;
        root = WindowUI.Stretch(visuals.Canvas.transform, "ProbablyOverhaul Shop");
        if (visuals.PowerShadeTint is { } tint)
        {
            var shade = WindowUI.Image(WindowUI.Stretch(root, "Power outage"), visuals.PowerShadeArt, tint);
            shade.raycastTarget = false;
            powerShade = shade.gameObject;
            powerShade.SetActive(!shop.Get<ShopNightServices>().PowerOn);
        }
        PreparePointerViews();
        // Inventory icons share this queue while either the shop or an outside counter is visible.
        itemLayers = new ShopItemLayers(runtime.Get<Visuals.ItemRenderQueue>(), visuals, CoalesceUi);
        spriteHighlight = new ShopSpriteHighlight(root, visuals.Silhouette);
        windowLayer = WindowUI.Stretch(root, "Shop windows");
        Windows = new WindowHost(this, windowLayer.SetAsLastSibling, CoalesceUi);
        Windows.Closed += ReleaseComponentWindow;
        Audio = runtime.Get<Audio.AudioSystem>();
        if (visuals.ControlSkin != null) visuals.ControlSkin.ClickSound = PlayControlClick;
        shopSounds = Audio.Bind(visuals.Sounds, visuals.FindSound);
        var frontCounter = AddGrid(ShopArea.FrontCounter, "Front counter", .01f, true);
        frontCounterInput = frontCounter.Root.gameObject.AddComponent<CanvasGroup>();
        var counter = AddGrid(ShopArea.Counter, "Back counter", .15f, false);
        var storage = AddGrid(ShopArea.Storage, "Player storage", 1f, true);
        anchors.Clear();
        foreach (var pair in visuals.Anchors) anchors[pair.Key] = pair.Value;
        RegisterAnchor(new SceneAnchorEntry(ShopAnchors.FrontCounter, frontCounter.Root) { Canvas = visuals.Canvas, Camera = visuals.CounterCamera });
        RegisterAnchor(new SceneAnchorEntry(ShopAnchors.BackCounter, counter.Root) { Canvas = visuals.Canvas, Camera = visuals.CounterCamera });
        RegisterAnchor(new SceneAnchorEntry(ShopAnchors.Storage, storage.Root) { Canvas = visuals.Canvas, Camera = visuals.CounterCamera });
        RegisterAnchor(new SceneAnchorEntry(ShopAnchors.WindowRoot, windowLayer) { Canvas = visuals.Canvas });
        if (visuals.OverlayCanvas != null)
            RegisterAnchor(new SceneAnchorEntry(ShopAnchors.OverlayCanvas, visuals.OverlayCanvas.transform) { Canvas = visuals.OverlayCanvas });
        if (pointerLayer != null)
            RegisterAnchor(new SceneAnchorEntry(ShopAnchors.PointerLayer, pointerLayer) { Canvas = pointerCanvas });
        var layout = root.gameObject.AddComponent<ShopWindowLayout>();
        layout.Storage = storage.Root;
        layout.Counter = counter.Root;
        layout.FrontCounter = frontCounter.Root;
        if (visuals.Shutter != null)
        {
            shutter = visuals.Shutter.Control.AddComponent<ShopShutter>();
            shutter.Initialize(visuals.Shutter, Audio.Channel<Audio.EffectsChannel>());
            shutter.Bind(frontCounter.Root, ToggleShutter, HideClosedFrontCounter);
        }
        var background = Audio.Channel<Audio.BackgroundChannel>();
        if (background.Play(Gameplay.GameAudio.Shop) == null) background.Stop();
        visuals.BindCounterTransfer?.Invoke(() => { Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.Transfer); ReturnCounterStock(); });
        MountFixtures(layout);
        MountFacilities(layout);
        counterConversation = new ShopCounterConversation(root, visuals, shop, spriteHighlight,
            () => PerformVisitAction(shop.Conversation.Advance), index => PerformVisitAction(() => shop.Conversation.Choose(index)),
            OpenTrade, Audio);
        shop.Get<CounterSecuritySession>().ShotStarted += OnShotStarted;
        shop.Player.Get<Story.StoryFlags>().Changed += OnStoryFlagChanged;
        BindServices();
        shop.DealAccepted += PlayTradeSound;
        shop.TradeTabletRequested += EnsureTradeOpen;
        UpdateShutter(false);

        actions = WindowUI.Column(root, "Shop actions", 220, 170);
        actions.anchorMin = actions.anchorMax = new Vector2(1, 1);
        actions.pivot = new Vector2(1, 1);
        actions.anchoredPosition = new Vector2(-12, -12);
        actions.GetComponent<LayoutElement>().preferredHeight = -1;
        actions.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        MountShopPanels();
        soundListener = runtime.Events.Subscribe<Gameplay.ItemSound>(cue =>
            PlayItemEffect(cue.Clip));
        statusPanel = pointerLayer.gameObject.AddComponent<ShopStatusPanel>();
        BindTravel(runtime);
        BindStorageRoots();
        console = new ShopConsoleView(shop, runtime, pointerLayer, visuals.Font, () =>
        {
            RefreshChangedGrids();
            RefreshCalendar();
            RefreshSidearm();
        }, ToggleGunModEditor);
        statusPanel.Mount(visuals.DrawNotification, visuals.NotificationDuration, console.Log);
        shop.Feedback += OnFeedback;
        shop.ConfirmationChanged += RefreshActionConfirmation;
        RefreshActionConfirmation();
        Canvas.ForceUpdateCanvases();
        layout.Align();
        EventSystem.current.SetSelectedGameObject(shop.IsOutside ? null : storage.Cells[0, 0].gameObject);
        foreach (var view in views) RefreshItems(view);
        RefreshSidearm();
        shop.TimedEndingReached += ShowEnding;
        if (shop.Ending != null) ShowEnding();
        languageRoot = shop.Texts.MountRoot(this);
        SceneMounted?.Invoke(this);
    }

    private void UpdatePointerAndCounter()
    {
        bool editorOpen = gunModEditor != null && gunModEditor.IsOpen;
        bool keyboardConsumed = !editorOpen && !shop.IsOutside && !console.Visible && shop.PendingConfirmation == null &&
            !Windows.IsOpen(ShopWindows.Pause) && HandleWindowKeyboard();
        if (bellKeyDown || Input.anyKeyDown)
            UpdateBellKey(!editorOpen && !keyboardConsumed && !shop.IsOutside && !console.Visible && shop.PendingConfirmation == null && !Windows.IsOpen(ShopWindows.Pause));
        if (shop.PendingConfirmation is { } request)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) shop.AnswerConfirmation(request, false);
            return;
        }
        if (!keyboardConsumed && !console.Visible && Input.GetKeyDown(KeyCode.F9) && visuals.DeveloperToolsEnabled?.Invoke() == true)
        {
            ToggleGunModEditor();
            HideItemHover();
            return;
        }
        if (!keyboardConsumed && (Input.GetKeyDown(KeyCode.BackQuote) || console.Visible && Input.GetKeyDown(KeyCode.Escape)))
        {
            console.Toggle(HoveredItem());
            HideItemHover();
            return;
        }
        if (console.Visible || editorOpen) return;
        bool scrollConsumed = false;
        if (Mathf.Abs(Input.mouseScrollDelta.y) > 0.001f && DispatchShopScrollInput(Input.mouseScrollDelta.y))
        {
            scrollConsumed = true;
            scrollConsumedFrame = Time.frameCount;
        }
        if (!keyboardConsumed && Input.anyKeyDown && DispatchShopInput()) keyboardConsumed = true;
        if (!keyboardConsumed && (Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2)))
            DispatchShopPointerUp();
        if (!keyboardConsumed && quickTool != null && !IsTextInputFocused())
        {
            if (Input.anyKeyDown)
            {
                for (int i = 0; i < 9; i++)
                {
                    var key = (KeyCode)((int)KeyCode.Alpha1 + i);
                    if (Input.GetKeyDown(key) && DispatchEquippedInput(Gameplay.ItemInputKind.KeyDown, (int)key, key.ToString()) == Gameplay.ItemInputResult.Block)
                    { keyboardConsumed = true; break; }
                }
                if (!keyboardConsumed && Input.GetKeyDown(KeyCode.Escape) &&
                    DispatchEquippedInput(Gameplay.ItemInputKind.KeyDown, (int)KeyCode.Escape, KeyCode.Escape.ToString()) == Gameplay.ItemInputResult.Block)
                    keyboardConsumed = true;
            }
            if (!keyboardConsumed && !scrollConsumed && Mathf.Abs(Input.mouseScrollDelta.y) > 0.001f)
                DispatchEquippedInput(Gameplay.ItemInputKind.Scroll, scrollDelta: Input.mouseScrollDelta.y);
        }
        if (!keyboardConsumed && Input.GetKeyDown(KeyCode.F5)) Save();
        if (selectedInventory != null && dragInventory == null && bandCompletedFrame != Time.frameCount && Input.GetMouseButtonUp(0)) ClearInventorySelection();
        if (!keyboardConsumed && Input.GetKeyDown(KeyCode.Escape) && (WindowUI.TryDismissDropdown() || shop.CancelPicking() || ClearQuickTool())) return;
        windowInput.Update(Windows);
        UpdateShopPanels(keyboardConsumed);
        if (Windows.IsOpen(ShopWindows.Pause)) return;
        if (!keyboardConsumed && !moving && !banding && dragInventory == null && quickTool != null && Input.GetMouseButtonDown(0) &&
            PickEmptyBackground(Input.mousePosition)) return;
        StepOutsideBand(keyboardConsumed);
        if (!keyboardConsumed && Input.GetKeyDown(KeyCode.S) && !moving && dragInventory == null && quickTool == null && HoveredItem() == null &&
            !IsTextInputFocused())
        {
            if (hoverInnerSlot != null) ShowItemMenu(hoverInnerSlot,Input.mousePosition);
            else if (hoverSurface != null)
            {
                var area=hoverSurface.Area; var grid=shop.GetGrid(area);
                ShowOrganization(grid,grid.Grid,Input.mousePosition,() => shop.CanOrganize(area));
            }
        }
        if (!keyboardConsumed && Input.anyKeyDown && !shop.Conversation.IsActive && !Input.GetMouseButtonDown(0) &&
            !IsTextInputFocused() && Windows.Top is not ShopPhoneWindow)
            for (int i=0; i<9; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i)))
                {
                    var tool = shop.QuickTool(i);
                    if (tool == null || ReferenceEquals(tool.Item, quickTool?.Item)) ClearQuickTool();
                    else SetQuickTool(tool, sticky: true);
                    break;
                }
        if (TabletVisible && (tabletTrading != shop.CanDiscussTrade || tabletVisitor != shop.CurrentVisit || weighedVersion != shop.Counter.PlacementVersion || offerVersion != shop.FrontCounter.PlacementVersion ||
            tabletCredits != shop.Player.Credits || tabletBudget != shop.CustomerBudget || tabletBargainBonus != shop.CurrentVisit?.GetBargainBonus() ||
            PriceEffectsChanged())) RefreshTablet();
        if (moving && dragPointer != null) UpdateDragOrientation();
        else if (dragInventory != null && !innerBand) UpdateInnerOrientation();
        if (moving && dragPointer != null && preview.HasValue &&
            (previewPrecise != (formation.Changed || group.Count == 1 || groupArea == preview.Value.Area || PreciseModifier()) ||
             TargetChanged || previewPolicyVersion != shop.PlacementPolicyVersion || previewSourceVersion != GetView(groupArea).Grid.PlacementVersion ||
             previewDestinationVersion != GetView(preview.Value.Area).Grid.PlacementVersion)) UpdatePointerDrag(dragPointer);
        if ((watchingPut || nestedPreviewValid && (TargetChanged || previewPolicyVersion != shop.PlacementPolicyVersion)) && (innerPointer ?? dragPointer) is { } activeDrag) PreviewInventoryDrag(activeDrag);
        RefreshFacilities();
        DrawItemHover();
        SceneTicked?.Invoke();
        counterConversation.Draw(serviceWindow != null && serviceWindow.Root.gameObject.activeSelf);
        spriteHighlight.Sync();
    }

    private static bool IsTextInputFocused()
    {
        var es = EventSystem.current;
        if (es == null) return false;
        var selected = es.currentSelectedGameObject;
        return selected != null && selected.GetComponent<TMP_InputField>() != null;
    }

    private bool DispatchShopScrollInput(float scrollDelta)
    {
        bool textInput = IsTextInputFocused();
        var modifiers = ShopItemTooltip.ReadModifiers(false);
        var hovered = HoveredItem();
        var controlId = hovered == null ? fixtureHint?.ResolveControlId() : null;
        var pos = Input.mousePosition;
        inputEvent ??= new ShopInputEvent(shop);
        inputEvent.Reset(ShopInputKind.Scroll, KeyCode.None, -1, scrollDelta, pos.x, pos.y, modifiers, hovered, controlId, textInput);
        shop.Events.Publish(inputEvent);
        return inputEvent.Consumed;
    }

    private bool DispatchShopInput()
    {
        dispatchableKeys ??= BuildDispatchableKeys();
        bool textInput = IsTextInputFocused();
        var modifiers = ShopItemTooltip.ReadModifiers(false);
        var hovered = HoveredItem();
        var controlId = hovered == null ? fixtureHint?.ResolveControlId() : null;
        var pos = Input.mousePosition;
        inputEvent ??= new ShopInputEvent(shop);
        for (int i = 0; i < dispatchableKeys.Length; i++)
        {
            var key = dispatchableKeys[i];
            if (!Input.GetKeyDown(key)) continue;
            inputEvent.Reset(key, modifiers, hovered, textInput, controlId, pos.x, pos.y);
            shop.Events.Publish(inputEvent);
            if (inputEvent.Consumed) return true;
        }
        return false;
    }

    private void DispatchShopPointerUp()
    {
        bool textInput = IsTextInputFocused();
        var modifiers = ShopItemTooltip.ReadModifiers(false);
        var hovered = HoveredItem();
        var controlId = hovered == null ? fixtureHint?.ResolveControlId() : null;
        var pos = Input.mousePosition;
        inputEvent ??= new ShopInputEvent(shop);
        for (int button = 0; button <= 2; button++)
        {
            if (!Input.GetMouseButtonUp(button)) continue;
            inputEvent.Reset(ShopInputKind.PointerUp, KeyCode.Mouse0 + button, button, 0f, pos.x, pos.y, modifiers, hovered, controlId, textInput);
            shop.Events.Publish(inputEvent);
        }
    }

    private static KeyCode[] BuildDispatchableKeys()
    {
        var all = (KeyCode[])Enum.GetValues(typeof(KeyCode));
        var keys = new List<KeyCode>(all.Length);
        for (int i = 0; i < all.Length; i++)
        {
            var k = all[i];
            if (k > KeyCode.None && !keys.Contains(k)) keys.Add(k);
        }
        return keys.ToArray();
    }

    private RectTransform endingOverlay;

    private void ShowEnding()
    {
        if (endingOverlay != null) return;
        var overlay = endingOverlay = WindowUI.Stretch(root, "Shop ending");
        overlay.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .94f);
        string description = null;
        if (shop.Ending.Contains("::"))
        {
            var ending = Resources.ResourceId.Parse(shop.Ending);
            shop.Texts.ForSource(ending.Source).TryGet(ending.LocalId + ":description", out description);
        }
        var column = WindowUI.Column(overlay, "Ending", 460, string.IsNullOrEmpty(description) ? 200 : 315);
        string key = "mech_end_" + shop.Ending + "_reason";
        string reason = shop.Ending.Contains("::") ? shop.Texts.Bind(ProbablyOverhaul.Resources.ResourceId.Parse(shop.Ending), "reason").Value :
            visuals.Translate?.Invoke("Mechanic", key) ?? shop.Ending;
        WindowUI.Text(column, visuals.Font, reason, 20, 80);
        if (!string.IsNullOrEmpty(description)) WindowUI.Text(column, visuals.Font, description, 16, 115);
        if (shop.CanResumeAfterPurchase())
            AddAction(column, "Continue playing", () =>
            {
                if (shop.ResumeAfterPurchase()) UnityEngine.Object.Destroy(overlay.gameObject);
            });
        var back = AddAction(column, "Return to main menu", leave);
        EventSystem.current.SetSelectedGameObject(back.gameObject);
    }

    private GridView AddGrid(ShopArea area, string title, float opacity, bool framed, Sprite gridSprite = null, ShopGrid model = null, RectTransform parent = null)
    {
        var grid = model ?? shop.HomeGrid(area);
        var origin = WindowUI.Stretch(parent ?? root, title);
        origin.anchorMin = origin.anchorMax = new Vector2(.5f, 1);
        origin.pivot = new Vector2(.5f, 1);
        origin.sizeDelta = new Vector2(grid.Width * visuals.CellSize, grid.Height * visuals.CellSize);
        if (gridSprite == null) AddFrame(origin, "Fill", visuals.Fill, 2, area == ShopArea.DisplayCase ? .01f : opacity, true);
        if (framed)
        {
            AddFrame(origin, "Outside border", visuals.Border, 2, opacity, false);
            AddFrame(origin, "Inside border", visuals.Inside, 1, opacity, false);
        }

        var view = new GridView(area, grid, origin);
        views[(int)area] = view;
        grid.LayoutChanged += InvalidateGrids;
        var surface = WindowUI.Stretch(origin, "Grid surface");
        var background = surface.gameObject.AddComponent<Image>();
        background.sprite = gridSprite ?? visuals.Grid;
        background.type = Image.Type.Tiled;
        background.color = new Color(1f, 1f, 1f, opacity);
        surface.gameObject.AddComponent<ShopGridPointer>().Bind(this, area);
        ResizeGrid(view);
        return view;
    }

    private void ResizeGrid(GridView view)
    {
        var grid = view.Grid;
        var previous = view.Cells;
        if (grid.Width == previous.GetLength(0) && grid.Height == previous.GetLength(1)) return;
        var size = new Vector2(grid.Width, grid.Height) * visuals.CellSize;
        if (view.Window != null) view.Window.FitContent(view.Root, size);
        else view.Root.sizeDelta = size;
        var area = view.Area;
        view.Cells = new Button[grid.Width, grid.Height];
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
            {
                if (x < previous.GetLength(0) && y < previous.GetLength(1)) { view.Cells[x, y] = previous[x, y]; continue; }
                var cell = new GameObject($"{area} {x},{y}", typeof(RectTransform), typeof(Image), typeof(Button));
                var rect = (RectTransform)cell.transform;
                rect.SetParent(view.Root, false);
                Position(rect, x, y, 1, 1);
                var button = cell.GetComponent<Button>();
                var image = cell.GetComponent<Image>();
                image.sprite = visuals.Highlight;
                image.raycastTarget = false;
                image.enabled = false;
                button.targetGraphic = image;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(ClearGroup);
                cell.AddComponent<MenuCancel>().Callback = () =>
                {
                    if (Input.GetKeyDown(KeyCode.Escape)) return;
                    if (!Windows.CloseTop()) CancelSelection();
                };
                view.Cells[x, y] = button;
            }
    }

    private static void AddFrame(RectTransform parent, string name, Sprite sprite, int margin, float alpha, bool center)
    {
        var rect = WindowUI.Stretch(parent, name);
        rect.offsetMin = new Vector2(-margin, -margin);
        rect.offsetMax = new Vector2(margin, margin);
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.fillCenter = center;
        image.color = new Color(1, 1, 1, alpha);
        image.raycastTarget = false;
    }

    /// <summary>Add a button to the shop's action column for the current visit.</summary>
    public Button AddAction(string label, Action callback)
    {
        if (actions == null) throw new InvalidOperationException("Shop actions require a mounted scene.");
        return AddAction(actions, label, callback);
    }

    private Button AddAction(Transform parent, string label, Action callback)
    {
        var button = resources.Button(parent, label, callback);
        button.image.sprite = visuals.ButtonNormal;
        button.image.type = Image.Type.Sliced;
        button.image.color = Color.white;
        button.transition = Selectable.Transition.SpriteSwap;
        button.spriteState = new SpriteState
        {
            highlightedSprite = visuals.ButtonHover,
            selectedSprite = visuals.ButtonHover,
            pressedSprite = visuals.ButtonPressed
        };
        button.GetComponent<LayoutElement>().preferredHeight = 30;
        var text = button.GetComponentInChildren<TMP_Text>();
        text.font = visuals.Font;
        text.fontSize = 17;
        text.color = visuals.ButtonTextColor;
        ShopHoverOutline.Bind(button);
        return button;
    }

    private GridView GetView(ShopArea area) => views[(int)area];

    internal void EndDay()
    {
        if (shop.GetLease()?.Due(shop.Day) == true) { statusPanel.ShowMessage(visuals.Ui("rent_due")); return; }
        if (!shop.CanEndDay) return;
        if (nightFade == null) nightFade = root.gameObject.AddComponent<ShopNightTransition>();
        nightFade.Play(root, AdvanceDay);
    }

    private ShopNightTransition nightFade;
    private void AdvanceDay()
    {
        if (!shop.CanEndDay || !RunShopAction(() => { shop.EndDay(); return true; })) return;
        Save();
        RefreshSidearm();
        CancelSelection();
        foreach (var view in views) RefreshItems(view);
        if (serviceWindow != null && serviceWindow.Root.gameObject.activeSelf) RefreshServices();
        if (Windows.IsRegistered(ShopWindows.Calendar) && Windows.Open(ShopWindows.Calendar) is IMorningReportWindow report)
        {
            report.ShowReport();
            Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.CalendarOpen);
        }
    }

    private void ToggleShutter()
    {
        if (shop.IsOutside) return;
        if (shop.IsShutterOpen && !shop.CanCloseShutter || shop.ClosedForDay) return;
        if (shop.IsShutterOpen && shop.WaitingCustomers > 0 && Windows.IsRegistered(ShopWindows.ShutterConfirmation))
        {
            Windows.Open(ShopWindows.ShutterConfirmation);
            return;
        }
        ApplyShutter(!shop.IsShutterOpen);
    }

    internal void ApplyShutter(bool open)
    {
        if (shop.IsOutside || shop.IsShutterOpen == open) return;
        shop.SetShutterOpen(open);
        if (shop.IsShutterOpen != open) return;
        CancelSelection(); UpdateShutter(true);
    }

    private void UpdateShutter(bool animate)
    {
        bool open = shop.IsShutterOpen;
        frontCounterInput.interactable = open;
        frontCounterInput.blocksRaycasts = open;
        frontCounterInput.gameObject.SetActive(open || (animate && shutter != null));
        shutter?.Show(open, animate);
        ShutterChanged?.Invoke(open);
    }

    private void HideClosedFrontCounter()
    {
        if (frontCounterInput != null) frontCounterInput.gameObject.SetActive(false);
    }

    private void ReturnCounterStock()
    {
        CancelSelection();
        try { shop.ReturnCounterStock(); }
        catch (Exception error) { Debug.LogException(error); }
        RefreshItems(GetView(ShopArea.FrontCounter));
        RefreshItems(GetView(ShopArea.Counter));
        RefreshItems(GetView(ShopArea.Storage));
    }

    private void CancelSelection()
    {
        ReleaseLayoutPreview();
        InvalidateToolTargets();
        if (dragInventory == null) ClearInventorySelection();
        ClearGroup();
    }

    private bool gridsChanged;
    private void InvalidateGrids() => gridsChanged = true;

    // Slot callbacks may run between the two sides of a transfer. Paint the completed layout before rendering.
    private void RefreshChangedGrids()
    {
        if (!gridsChanged) return;
        gridsChanged = false;
        foreach (var view in views)
        {
            if (view == null || view.DrawnPlacementVersion == view.Grid.PlacementVersion) continue;
            RefreshItems(view);
            if (moving && view.Area == groupArea) ShowOriginals(view, false);
        }
    }

    private void RefreshItems(GridView view)
    {
        ResizeGrid(view);
        int index = 0;
        int usedArea = 0;
        view.ItemImages.Clear();
        foreach (var placement in view.Grid.Placed)
        {
            if (index == view.Icons.Count)
            {
                var iconRoot = new GameObject("Item sprite", typeof(RectTransform), typeof(Image));
                iconRoot.transform.SetParent(view.Root, false);
                var icon = iconRoot.GetComponent<Image>();
                icon.raycastTarget = false;
                icon.preserveAspect = true;
                view.Icons.Add(icon);
            }
            var image = view.Icons[index++];
            view.ItemImages.Add(placement.Item, image);
            image.gameObject.SetActive(true);
            image.gameObject.name = "Item " + placement.Item.Definition.Id.Id;
            image.sprite = visuals.SpriteFor(placement.Item);
            itemLayers.Show(image, placement.Item);
            var shape = placement.Item.Shape;
            if (view.Fixture != null) usedArea += shape.Grid.Width * shape.Grid.Height;
            PositionIcon(image.rectTransform, placement.OriginIndex % view.Grid.Width, placement.OriginIndex / view.Grid.Width,
                shape.Grid, shape.Rotation, shape.Flip?.Flipped == true);
        }
        for (; index < view.Icons.Count; index++) { itemLayers.Show(view.Icons[index], null); view.Icons[index].gameObject.SetActive(false); }
        if (view.Fixture != null) RefreshFixtureSprite(view, usedArea);
        bool placementChanged = view.DrawnPlacementVersion != view.Grid.PlacementVersion;
        if (placementChanged) InvalidateToolTargets();
        view.DrawnPlacementVersion = view.Grid.PlacementVersion;
        if (group.Count != 0 && view.Area == groupArea)
        {
            bool pruned = group.RemoveWhere(item => !view.Grid.Contains(item)) > 0;
            if (pruned || placementChanged)
            {
                if (group.Count == 0 || (pruned && moving))
                {
                    bool hadRemaining = group.Count != 0;
                    ClearGroup();
                    if (!hadRemaining && pruned) SelectionChanged?.Invoke();
                }
                else
                {
                    SetSelectionCells(view, !moving || group.Count > 1);
                    if (pruned) SelectionChanged?.Invoke();
                }
            }
        }
        if (placementChanged && view.Grid == shop.GetGrid(ShopArea.DisplayCase) &&
            Windows.TryGetOpen(ShopWindows.Clientele, out var window) && window is IShopClienteleWindow clientele)
            clientele.Refresh();
    }

    internal void PositionIcon(RectTransform rect, int left, int top, ShapeGrid grid, int rotation, bool flipped)
    {
        rect.anchorMin = rect.anchorMax = Vector2.up;
        rect.pivot = new Vector2(.5f,.5f);
        rect.sizeDelta = new Vector2(grid.Width,grid.Height) * visuals.CellSize;
        rect.anchoredPosition = new Vector2(left + grid.GetWidth(rotation) * .5f, -top - grid.GetHeight(rotation) * .5f) * visuals.CellSize;
        rect.localRotation = Quaternion.Euler(0, 0, -90 * rotation);
        rect.localScale = new Vector3(flipped ? -1 : 1, 1, 1);
    }

    private void Position(RectTransform rect, int x, int y, int width, int height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x * visuals.CellSize, -y * visuals.CellSize);
        rect.sizeDelta = new Vector2(width * visuals.CellSize, height * visuals.CellSize);
    }

    private void OnStoryFlagChanged(string id)
    {
        if (id == null || id == Story.Content.ShopStoryContent.SidearmUnlocked) RefreshSidearm();
    }

    private void RefreshSidearm() => visuals.ShowSidearm?.Invoke(shop.Get<CounterSecuritySession>().SidearmUnlocked && !shop.IsOutside);

    private bool ToggleGunModEditor()
    {
        if (gunModEditor == null)
            gunModEditor = Manufacturing.Editor.GunModEditorWindow.Attach(pointerLayer, shop, visuals.Font, ResolveGunEditorSprite, console.Log);
        bool opened = gunModEditor.Toggle();
        if (opened && console != null && console.Visible)
            console.Toggle(null);
        return opened;
    }

    private Sprite ResolveGunEditorSprite(string gunId)
    {
        if (string.IsNullOrEmpty(gunId)) return null;
        var editorState = gunModEditor?.State;
        var staged = editorState?.StageGun;
        if (staged != null && string.Equals(Manufacturing.Editor.GunModEditorState.FormatItemKey(staged.Definition.Id), gunId, StringComparison.Ordinal))
            return visuals.SpriteFor(staged);
        if (editorState == null || !editorState.TryResolveItemId(gunId, out var rid)) return null;
        using var probe = shop.ItemFactory.Create(rid);
        return visuals.SpriteFor(probe);
    }

    void ILanguageRoot.OnLanguageChanged(LanguageChange change)
    {
        WindowUI.DefaultFont = visuals.Font;
        WindowLanguageChanged?.Invoke();
        if (actionConfirmation) RefreshActionConfirmation();
        shownDay = 0;
        tooltip?.Invalidate(visuals.Font);
        hintText = null;
        ClearPlacementPreview();
        counterConversation?.Invalidate();
    }

    internal void Save()
    {
        try { save(); statusPanel.ShowMessage(visuals.Ui("saved")); }
        catch (Exception error) { Debug.LogException(error); statusPanel.ShowMessage(visuals.Ui("save_failed")); }
    }

    private void OnFeedback(Dialogue.DialogueText text, Resources.ResourceId? clip, bool warning)
    {
        if (clip.HasValue) PlayItemEffect(clip.Value);
        statusPanel.ShowMessage(text.Resolve(shop.Text), warning);
    }

    private void PlayItemEffect(Resources.ResourceId key)
    {
        var voice = Audio.Channel<Audio.EffectsChannel>().Play(key);
        if (voice != null) voice.Gain = visuals.GetEffectsVolume?.Invoke() ?? 1;
    }

    public void Unmount()
    {
        SceneUnmounting?.Invoke(this);
        UnbindStorageRoots();
        shop.TimedEndingReached -= ShowEnding;
        if (root == null) { deferredUi.Clear(); runtime = null; return; }
        shop.Get<CounterSecuritySession>().ShotStarted -= OnShotStarted;
        if (counterMode != CounterViewMode.Shop) SetCounterView(CounterViewMode.Shop);
        visuals.ShotView?.ShowBody(false);
        inspectedVisit = null;
        closeupLayer = null;
        closeupTransition = null;
        shopSurface = null;
        ReleaseControlHold();
        if (visuals.ControlSkin != null) visuals.ControlSkin.ClickSound = null;
        ReleaseLayoutPreview(); inventorySettings=null;
        shop.AnswerConfirmation(shop.PendingConfirmation, false);
        shop.ConfirmationChanged -= RefreshActionConfirmation;
        languageRoot?.Dispose();
        languageRoot = null;
        shop.Feedback -= OnFeedback;
        shop.Player.Get<Story.StoryFlags>().Changed -= OnStoryFlagChanged;
        ClearQuickTool();
        Windows?.Dispose();
        ReleaseTravel();
        deferredUi.Clear();
        runtime = null;
        foreach (var view in views)
            if (view != null) view.Grid.LayoutChanged -= InvalidateGrids;
        gridsChanged = false;
        foreach (var hint in visuals.Hints) if (hint != null) hint.Hover = null;
        foreach (var hint in customHints) if (hint != null) hint.Hover = null;
        customHints.Clear();
        anchors.Clear();
        fixtureHint = null;
        hoverSurface = null;
        hoverInnerSlot = null;
        lastClickedItem = null;
        handledItem = null;
        hoverPointer = null;
        HideItemHover();
        if (gunModEditor != null)
        {
            gunModEditor.Close();
            UnityEngine.Object.Destroy(gunModEditor.gameObject);
            gunModEditor = null;
        }
        console = null;
        if (shutter != null) { shutter.enabled = false; UnityEngine.Object.Destroy(shutter); shutter = null; }
        soundListener?.Dispose();
        stopDeckFeedback?.Invoke(); stopDeckFeedback = null;
        stopTapeStorageFeedback?.Invoke(); stopTapeStorageFeedback = null;
        deck?.Stop(); deck = null; deckSuspended = false;
        shopSounds?.Dispose(); shopSounds = null;
        shop.DealAccepted -= PlayTradeSound;
        shop.TradeTabletRequested -= EnsureTradeOpen;
        UnbindFacilities();
        shop.Get<ShopOrderBoard>().OrdersChanged -= RefreshOrderMail;
        shop.NetworkServicesRequested -= OpenNetwork;
        root.gameObject.SetActive(false);
        counterConversation?.Unmount();
        counterConversation = null;
        spriteHighlight = null;
        tooltip = null;
        ClearGroup();
        drawPage = null;
        readingTarget = null;
        customWindows.Clear();
        componentWindows.Clear();
        openInventories.Clear();
        closedInventories.Clear();
        itemLayers?.Dispose();
        serviceWindow = null;
        if (pointerLayer != null) UnityEngine.Object.Destroy(pointerLayer.gameObject);
        UnityEngine.Object.Destroy(root.gameObject);
        powerShade = null;
        root = null;
        actions = null;
        frontCounterInput = null;
        Array.Clear(views, 0, views.Length);
        statusPanel = null;
    }

    private sealed class GridView
    {
        internal readonly ShopGrid Grid;
        internal int DrawnPlacementVersion { get; set; }
        internal readonly RectTransform Root;
        internal ShopArea Area { get; }
        internal Button[,] Cells = new Button[0, 0];
        internal readonly List<Image> Icons = new List<Image>();
        internal readonly Dictionary<IGameItem, Image> ItemImages = new Dictionary<IGameItem, Image>(ItemReferenceComparer.Instance);
        internal Button Fixture;
        internal Sprite[] FixtureSprites;
        internal ShopFloatingWindow Window;

        internal GridView(ShopArea area, ShopGrid grid, RectTransform root)
        {
            Grid = grid;
            Root = root;
            Area = area;
        }
    }
}

internal sealed class ShopWindowLayout : MonoBehaviour
{
    internal RectTransform Storage, Counter, FrontCounter, DisplayCase, HiddenStash, Trash, Dossier, TrashWindow, DossierWindow, Cassettes, CassetteWindow, Faucet, Drain;
    private bool placedFixtures;

    private void OnRectTransformDimensionsChange() => Align();

    internal void Align()
    {
        if (Storage == null || Counter == null || FrontCounter == null) return;
        var viewport = ((RectTransform)transform).rect;
        int scale = Mathf.FloorToInt(viewport.height / 100);
        int width = (int)viewport.width;
        const float padding = 2f;
        Storage.anchoredPosition = new Vector2(0, -scale * 73 - padding);
        Counter.anchoredPosition = new Vector2(0, -scale * 52.2f - padding);
        FrontCounter.anchoredPosition = Counter.anchoredPosition + new Vector2(0, FrontCounter.sizeDelta.y + padding * 2);
        if (DossierWindow == null) return;
        DisplayCase.anchoredPosition = new Vector2(width / 7.599f + padding, -scale * 25.9f - padding);
        HiddenStash.anchoredPosition = new Vector2(width / 1.2195f + padding, -scale * 17.5f - padding);
        Trash.anchoredPosition = new Vector2(width / 5.2f + padding, -scale * 69 - padding);
        Dossier.anchoredPosition = new Vector2(width / 1.2435f + padding, -scale * 39 - padding);
        Cassettes.anchoredPosition = new Vector2(width / 1.0928f + padding, -scale * 49 - padding);
        if (Faucet != null) Faucet.anchoredPosition = new Vector2(width / 12.4f + padding,-scale * 52 - padding);
        if (Drain != null) Drain.anchoredPosition = new Vector2(width / 100 * 7 + padding,-scale * 91 - padding);
        PlaceWindow(CassetteWindow, Cassettes, viewport, placedFixtures);
        PlaceWindow(TrashWindow, Trash, viewport, placedFixtures);
        PlaceWindow(DossierWindow, Dossier, viewport, placedFixtures);
        placedFixtures = true;
    }

    private static void PlaceWindow(RectTransform window, RectTransform fixture, Rect viewport, bool alreadyPlaced)
    {
        var size = window.sizeDelta;
        var position = alreadyPlaced ? window.anchoredPosition : fixture.anchoredPosition + new Vector2(0, size.y + 18);
        window.anchoredPosition = ShopFloatingWindow.ClampPosition(position, size, viewport.size, 4);
    }
}
