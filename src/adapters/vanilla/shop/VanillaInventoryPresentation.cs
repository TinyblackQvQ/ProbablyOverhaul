using DG.Tweening;
using System;
using System.Collections.Generic;
using EPOOutline;
using HarmonyLib;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Owns the transition between the installed menu and shop presentations.</summary>
public class VanillaInventoryPresentation : IDisposable
{
    internal const string SceneName = "InventoryScene";
    private readonly Scene menu;
    private readonly Resources.AssetCatalog assets;
    private readonly List<GameObject> suspendedMenuRoots = new List<GameObject>();
    private Scene shop;
    private Exception loadError;
    private static VanillaInventoryPresentation loading;
    private static readonly string PatchId = "tinyblack.probablyoverhaul.shop-presentation";
    private Harmony startupGuard;
    private bool abandoned;
    private CanvasScaler windowScaler, overlayScaler;

    private readonly Func<string, string> uiText;

    internal string TranslateVanillaOrMod(string table, string key)
    {
        if (table == "Mod") return uiText(key);
        var value = LocHelper.GetLocalizedOrDefault(table, key, key);
        return table is "Dialogue" or "PhoneDialogue" ? DialogueMarkup.Translate(value) : value;
    }

    public ShopViewResources Visuals { get; private set; }
    public EventSystem Input { get; }
    internal VanillaInventoryPresentation(Scene menu, EventSystem input, Resources.AssetCatalog assets, Func<string, string> uiText)
    {
        this.menu = menu;
        this.assets = assets;
        this.uiText = uiText;
        Input = input;
    }

    internal AsyncOperation Load()
    {
        if (loading != null || SceneManager.GetSceneByName(SceneName).isLoaded)
            throw new InvalidOperationException("The installed shop is already loading or open.");
        loadError = null;
        loading = this;
        try
        {
            startupGuard = new Harmony(PatchId);
            startupGuard.Patch(AccessTools.Method(typeof(EmporiumEntry), "Awake"),
                prefix: new HarmonyMethod(typeof(VanillaInventoryPresentation), nameof(AllowNativeShopStartup)));
            SceneManager.sceneLoaded += OnSceneLoaded;
            return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive) ??
                throw new InvalidOperationException("Unity could not load the installed shop scene.");
        }
        catch { EndLoad(); throw; }
    }

    private static bool AllowNativeShopStartup(EmporiumEntry __instance)
    {
        if (loading == null || __instance.gameObject.scene.name != SceneName) return true;
        __instance.enabled = false;
        return false;
    }

    private void EndLoad()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        loading = null;
        startupGuard?.UnpatchAll(PatchId);
        startupGuard = null;
    }

    private void SuspendMenu()
    {
        foreach (var root in menu.GetRootGameObjects())
            if (root.activeSelf && root != Input.gameObject && (root.GetComponent<Camera>() != null ||
                root.GetComponent<SpriteRenderer>() != null || root.name == "MenuThemeSource"))
            {
                suspendedMenuRoots.Add(root);
                root.SetActive(false);
            }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SceneName || mode != LoadSceneMode.Additive) return;
        EndLoad();
        shop = scene;
        if (abandoned) { Release(); return; }
        try
        {
            Func<string, AudioClip> findTrack = null;
            var renderer = RenderHandler.current;
            if (renderer == null || renderer.gameObject.scene != scene || renderer.windowUICanvas == null ||
                renderer.windowUICanvas.gameObject.scene != scene || UISettings.current == null ||
                renderer.tanSquare == null || renderer.fill == null || renderer.outside == null || renderer.inside == null)
                throw new InvalidOperationException("The installed shop did not load its window resources.");
            var prefabFont = renderer.renderNodeTextPrefab.GetComponent<TMP_Text>().font;
            TMP_FontAsset CurrentFont()
            {
                var fonts = FontLoader.Instance;
                var locale = LocalizationSettings.SelectedLocale;
                return fonts && locale ? fonts.GetFontByRole(FontLoader.FontRole.Noto_Sans, locale) ?? prefabFont : prefabFont;
            }
            Visuals = new ShopViewResources(renderer.windowUICanvas, UISettings.current.gridSize, renderer.tanSquare,
                renderer.greenSquare, renderer.fill, renderer.outside, renderer.inside, RenderHandler.unknownSprite,
                CurrentFont, renderer.textColorRed, MachineryStyle.ButtonNormal, MachineryStyle.ButtonHover,
                MachineryStyle.ButtonPressed, MachineryStyle.BUTTON_TEXT);
            Visuals.GetEffectsVolume = () => AudioManager.Exists && AudioManager.Instance.audioSource2 != null ? AudioManager.Instance.audioSource2.volume : 1;
            Visuals.GetMusicVolume = () => EmporiumOption.Instance.musicVolume;
            Visuals.SetMusicVolume = value =>
            {
                EmporiumOption.Instance.musicVolume = value;
                EmporiumOption.Instance.ApplyMusicVolume();
                EmporiumOption.Instance.SaveMusicVolume();
            };
            KeyCode ignoreDragScroll = KeyCode.None;
            int ReadWheelDelta()
            {
                var ignore = ignoreDragScroll != KeyCode.None ? ignoreDragScroll
                    : ItemMouseDragHandler.current != null ? ItemMouseDragHandler.current.scrollIgnoreKey : KeyCode.None;
                if (ignore != KeyCode.None && UnityEngine.Input.GetKey(ignore)) return 0;
                var scroll = UnityEngine.Input.mouseScrollDelta;
                return (int)(scroll.x + scroll.y);
            }
            Visuals.SecondaryPressed = () => KeyBindHelper.GetKeyDown("secondary_click");
            Visuals.SuppressHotkeys = () => KeyBindHelper.SuppressHotkeys;
            Visuals.DeveloperToolsEnabled = () => DevTools.IsEnabled;
            Visuals.ProductionStore = () => PlayerStore.Instance == null || PlayerStore.Instance.isProduction;
            Visuals.ReadGroupScrollDelta = ReadWheelDelta;
            Visuals.ReadDragKeys = () =>
            {
                bool swap = EmporiumOption.Instance.swapDragRotateFlip;
                bool secondary = Visuals.SecondaryPressed();
                int wheel = ReadWheelDelta();
                return (KeyBindHelper.GetKeyDown("rotate_cw") || swap && secondary || !swap && wheel < 0,
                    KeyBindHelper.GetKeyDown("rotate_ccw") || !swap && wheel > 0,
                    KeyBindHelper.GetKeyDown("flip_item") || KeyBindHelper.GetKeyDown("flip_item_alt") || !swap && secondary || swap && wheel != 0,
                    KeyBindHelper.GetKeyDown("reset_orientation"));
            };
            Visuals.Assets = assets;
            Visuals.TooltipFill = renderer.tan;
            Visuals.ControlTooltipPosition = VanillaTooltipPlacement.Control;
            Visuals.TooltipInk = renderer.textColorWhite;
            Visuals.TooltipFontSize = renderer.renderNodeTextPrefab.GetComponent<TMP_Text>().fontSize;
            Visuals.CharacterWidth = () => UISettings.current.effectiveFontWidth;
            Visuals.CellInk = renderer.renderNodePrefab.GetComponent<Image>().color;
            var silhouette = Shader.Find("Sprites/SolidBlend");
            if (silhouette != null)
            {
                Visuals.Silhouette = new Material(silhouette);
                Visuals.Silhouette.SetFloat("_SolidBlend", 1f);
                Visuals.Silhouette.SetColor("_SolidColor", new Color32(225, 209, 156, 255));
            }
            Visuals.EstimatedValue = (value, basis) => LocHelper.GetLocalizedMechanic("mech_tooltip_est_value", value, basis);
            Visuals.BoughtAt = price => LocHelper.GetLocalizedMechanic("mech_tooltip_bought_at", price);
            Visuals.OpenItemHint = () => LocHelper.GetLocalizedMechanic("mech_container_tooltip");
            Visuals.UnownedHint = () => LocHelper.GetLocalizedMechanic("mech_tooltip_not_owned");
            Visuals.PinnedHint = () => LocHelper.GetLocalizedMechanic("mech_pinned_tooltip");
            Visuals.WaitingHint = count => LocHelper.GetLocalizedUI("inte_client_counter", new Dictionary<string, object> { { "count", count } });
            Visuals.Translate = TranslateVanillaOrMod;
            var dialogue = DialogUIManager.Instance;
            if (dialogue != null)
            {
                var skins = StoreUIManager.Instance?.dialogBubbleList;
                Visuals.SpeechSkin = skins?.GetSprite("defaultp") ?? dialogue.clientBubble.backgroundImage.sprite;
                Visuals.SpeechText = dialogue.clientBubble.textfield.color;
                Visuals.PlayerSpeechSkin = dialogue.playerBubble.backgroundImage.sprite;
                Visuals.PlayerSpeechText = dialogue.playerBubble.textfield.color;
                Visuals.NameSkin = skins?.GetSprite("default") ?? dialogue.clientNameBubbleImage.sprite;
                Visuals.NameText = dialogue.clientNameTMP.color;
                if (dialogue.dialogChoiceBubbles.Count > 0)
                {
                    var reply = dialogue.dialogChoiceBubbles[0];
                    Visuals.ReplySkin = reply.GetComponent<Image>()?.sprite;
                    Visuals.ReplyText = reply.TMP.color;
                }
            }
            Visuals.UiText = uiText;
            Visuals.QuickMove = () => KeyBindHelper.GetKey("quick_move_inventory") ? ShopQuickMove.Inventory :
                KeyBindHelper.GetKey("quick_move_showcase") ? ShopQuickMove.Showcase :
                KeyBindHelper.GetKey("quick_move_storage") ? ShopQuickMove.Counter : null;
            Visuals.ReadTypewriter = () => EmporiumOption.Instance == null || EmporiumOption.Instance.enableTypewriterEffect;
            Visuals.OverlayCanvas = renderer.OverlayCanvas;
            windowScaler = Visuals.Canvas.GetComponent<CanvasScaler>();
            overlayScaler = Visuals.OverlayCanvas != null ? Visuals.OverlayCanvas.GetComponent<CanvasScaler>() : null;
            // The menu's CustomUIManager survives scene changes and owns the installed network window prefab.
            var menus = CustomUIManager.Instance;
            if (menus) Visuals.PaperForm = VanillaPaperForm.Read(menus);
            if (menus && menus.networkUIPrefab && menus.networkUIPrefab.TryGetComponent<WildNetworkFrame>(out var network))
                Visuals.Network = VanillaNetworkArtwork.Read(network);
            var roots = scene.GetRootGameObjects();
            bool hasCamera = false;
            EmporiumEntry entry = null;
            StoreShutterButton shutter = null;
            StoreTransferButton transfer = null;
            StorePoster poster = null;
            TMP_Text wallDay = null, wallCash = null;
            StoreBell bell = null;
            StoreDismissButton dismiss = null;
            StorePhoneObject phone = null;
            StoreDoor door = null;
            StoreClientMono actor = null;
            RepublicLogoUIManager checker = null;
            PaperUIManager paperTemplates = null;
            HandnoteUIManager handnotes = null;
            WaterStripUIManager waterStrip = null;
            PhoneUIManager phonePanel = null;
            DialoguePhoneUIManager phoneDialog = null;
            MapUIManager mapPanel = null;
            MultiPageUIManager guides = null;
            NegociationUIManager tabletLayout = null;
            EscapeUIManager pauseLayout = null;
            StoreUIManager storeLayout = null;
            foreach (var root in roots)
            {
                // Disable the scene's old game controllers before Unity calls Start.
                // Engine and package components continue to render the authored world and handle Unity input.
                foreach (var script in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (script == null) continue;
                    if (script is ItemTooltipHandler itemHints) Visuals.ItemTooltipOffset = itemHints.tooltipTranslation;
                    if (script is ItemMouseDragHandler dragKeys)
                    {
                        ignoreDragScroll = dragKeys.scrollIgnoreKey;
                        Visuals.DragSnapSpeed = dragKeys.dragSnapAnimationSpeed;
                        Visuals.DragTooltipOffset = dragKeys.tooltipTranslation;
                    }
                    if (script is PlantAnalyserUIManager plant && plant.UIPanel)
                        Visuals.PlantAnalyser = VanillaPanelArtwork.ReadSheet((RectTransform)plant.UIPanel.transform, null,
                            ("title", plant.titleTMP), ("range", plant.nutrimentRangeTMP),
                            ("nutrients", plant.nutrientUseTMP), ("sensitivity", plant.contaminantSensitivityTMP),
                            ("water", plant.waterUsageTMP), ("health", plant.body2TMP), ("gauge", plant.growthScoreImage),
                            ("fill", plant.growthScoreTilledImage));
                    if (script is ChemScannerUIManager chemical && chemical.panel)
                        Visuals.ChemicalScanner = VanillaPanelArtwork.ReadSheet((RectTransform)chemical.panel.transform,null,
                            ("name",chemical.productNameTMP),("tested",chemical.testedTMP),("claimed",chemical.labelTMP),
                            ("composition",chemical.contaminantTMP),("volume",chemical.totalVolumeTMP),
                            ("match",chemical.matchButton),("confront",chemical.confrontButton),
                            ("toxic",chemical.toxicityEffect),("toxic_text",chemical.toxicityEffect.effectTMP),
                            ("euphoria",chemical.euphoriaEffect),("euphoria_text",chemical.euphoriaEffect.effectTMP),
                            ("therapy",chemical.synaprestEffect),("therapy_text",chemical.synaprestEffect.effectTMP),
                            ("contraceptive",chemical.birthControlEffect),("contraceptive_text",chemical.birthControlEffect.effectTMP));
                    if (script is WaterScannerUIManager scanner && scanner.panel)
                        Visuals.WaterScanner = VanillaPanelArtwork.ReadSheet((RectTransform)scanner.panel.transform,null,
                            ("tested",scanner.testedTMP),("claimed",scanner.labelTMP),("composition",scanner.contaminantTMP),
                            ("match",scanner.matchButton),("confront",scanner.confrontButton));
                    if (script is NewsUIManager news && news.uiGameObject) Visuals.NewspaperSheet = VanillaPanelArtwork.ReadNews(news);
                    if (script is LabelerBlueUIManager blue && blue.panel && blue.inputField)
                        VanillaPanelArtwork.ReadNamePrinter(blue,Visuals);
                    if (script is LabelerUIManager printer && printer.panel) VanillaPanelArtwork.ReadPrinter(printer,Visuals);
                    if (script is InspectionUIManager inspection && inspection.panel != null && inspection.cigaretteUISmall != null) Visuals.Inspection = VanillaInspectionArtwork.Read(inspection);
                    if (script is RepublicLogoUIManager logo) checker = logo;
                    if (script is HandnoteUIManager written) handnotes = written;
                    if (script is PaperUIManager papers) paperTemplates = papers;
                    if (script is WaterStripUIManager strip) waterStrip = strip;
                    if (script is ReputationUIManager reputation)
                    {
                        Visuals.Reputation = VanillaReputationLayout.Read(reputation);
                        VanillaReputationLayout.BindNotification(reputation, Visuals);
                    }
                    if (script is PhoneUIManager dial) phonePanel = dial;
                    if (script is RecordUIManager record)
                        Visuals.SecurityRecord = VanillaPanelArtwork.ReadSheet((RectTransform)record.UIPanel.transform,null,
                            ("note",record.officerNoteTMP),("crimes",record.suspectedCrimeTMP),("officer",record.officerNameTMP),
                            ("action",record.recommandActionTMP),("operation",record.activeOperationTMP),
                            ("evidence",record.evidenceLevelTMP),("sentence",record.projectSentanceTMP));
                    if (script is ExchangeUIManager exchange)
                    {
                        var offers = new List<(string,Component)>();
                        foreach (var offer in exchange.promotionalSection.GetComponentsInChildren<ExchangeElement>(true))
                            if (VanillaPanelArtwork.ExchangeOfferId(offer.identifier) is string key)
                                offers.Add((new Resources.ResourceId("ps","exchange_offer",key).FullId,offer));
                        Visuals.ExchangeDirective = VanillaPanelArtwork.ReadLayoutSheet((RectTransform)exchange.panel.transform,offers.ToArray());
                    }
                    if (script is DialoguePhoneUIManager handset) phoneDialog = handset;
                    if (script is MapUIManager map) mapPanel = map;
                    if (script is MultiPageUIManager books) guides = books;
                    if (script is EmporiumEntry controller) entry = controller;
                    if (script is StoreShutterButton shutterButton) shutter = shutterButton;
                    if (script is StoreTransferButton transferButton) transfer = transferButton;
                    if (script is StorePoster storePoster) poster = storePoster;
                    if (script is StoreSecButton alarm)
                    {
                        Sound(ShopSounds.SecurityButton, alarm.audioSource);
                        Visuals.AlarmControl = VanillaShopControl.Style(alarm.gameObject);
                    }
                    if (script is Shotgun shotgun)
                    {
                        Visuals.SidearmControl = VanillaShopControl.Style(shotgun.gameObject);
                        Visuals.ShowSidearm = visible => { if (shotgun.gameObject.activeSelf != visible) shotgun.gameObject.SetActive(visible); };
                    }
                    if (script is StoreMagnifyingGlass viewport)
                        Visuals.CustomerViewportControl = VanillaShopControl.Style(viewport.gameObject);
                    if (script is StoreBell storeBell) bell = storeBell;
                    if (script is StoreDismissButton dismissButton) dismiss = dismissButton;
                    if (script is StorePhoneObject storePhone) phone = storePhone;
                    if (script is StoreDoor storeDoor) door = storeDoor;
                    if (script is StoreClientMono visitor) actor = visitor;
                    if (script is StoreBedroll bed) Visuals.BindBed = click => VanillaShopControl.Bind(bed.gameObject, click);
                    if (script is FeedbackBox box) Visuals.BindReputation = click => VanillaShopControl.Bind(box.gameObject, click);
                    if (script is StoreCalendar calendar)
                    {
                        wallDay = calendar.dayTMP;
                        Visuals.BindCalendar = click => VanillaShopControl.Bind(calendar.gameObject, click);
                    }
                    if (script is AdvCalendarUIManager agenda) Visuals.Calendar = VanillaCalendarLayout.Read(agenda,assets);
                    if (script is AudioDirectory directory)
                        findTrack = id => directory.HasAudioClip(id) ? directory.GetAudioClip(id) : null;
                    if (script is StoreUIManager manager && manager.closeShutterConfirmationPanel != null)
                        Visuals.ConfirmShutter = VanillaShopSurface.Confirmation(manager.closeShutterConfirmationPanel);
                    if (script is EscapeUIManager escape && escape.menuPanel != null) pauseLayout = escape;
                    if (script is StoreUIManager storeUI) storeLayout = storeUI;
                    if (script is DialogUIManager bubbles) Visuals.Dialogue = VanillaDialogueLayout.Read(bubbles);
                    if (script is StoreClientCounter counter)
                        Visuals.ShowWaiting = count =>
                        {
                            if (count.HasValue) VanillaShopSurface.Reveal(counter.clientCounterTMP.gameObject);
                            counter.clientCounterTMP.text = count?.ToString() ?? "";
                        };
                    if (script is StoreCreditDisplay cash)
                    {
                        wallCash = cash.creditDisplayText;
                        Visuals.BindCredits = click => VanillaShopControl.Bind(cash.gameObject, click);
                    }
                    if (script is StoreRecorder recorderButton) Visuals.BindRecorder = click => VanillaShopControl.Bind(recorderButton.gameObject,click);
                    if (script is StoreClienteleDisplay clienteleButton) Visuals.BindClientele = click => VanillaShopControl.Bind(clienteleButton.gameObject,click);
                    if (script is RecorderUIManager recorder && recorder.UIPanel && recorder.recorderElementPrefab && recorder.seperatorPrefab)
                    {
                        VanillaPanelArtwork.ReadRecorder(recorder,Visuals);
                        if (recorder.openAudio) Visuals.Sounds[ShopRecorderWindow.OpenSound] = ReadCue(recorder.openAudio);
                        if (recorder.closeAudio) Visuals.Sounds[ShopRecorderWindow.CloseSound] = ReadCue(recorder.closeAudio);
                    }
                    if (script is GenericConfirmationUIManager confirm && confirm.panel && confirm.confirmButton && confirm.cancelButton)
                    {
                        Visuals.ConfirmationPanel = VanillaPanelArtwork.Read((RectTransform)confirm.panel.transform,
                            ("body",confirm.bodyTMP),("acceptText",confirm.confirmButtonTMP),("cancelText",confirm.cancelButtonTMP),
                            ("accept",confirm.confirmButton.transform),("cancel",confirm.cancelButton.transform));
                        if (confirm.confirmationDarkness && confirm.confirmationDarkness.TryGetComponent<Image>(out var confirmationShade))
                            Visuals.ConfirmationShade = new TradeTabletArtwork.Plate(confirmationShade);
                    }
                    if (script is TooltipManager hints && hints.tooltipGameobject && hints.content &&
                        hints.tooltipGameobject.TryGetComponent<UnityEngine.UI.VerticalLayoutGroup>(out var tipLayout))
                    {
                        Visuals.LinkTooltip = VanillaPanelArtwork.Read((RectTransform)hints.tooltipGameobject.transform,("text",hints.content));
                        var padding = tipLayout.padding;
                        Visuals.LinkTooltipPadding = new RectOffset(padding.left,padding.right,padding.top,padding.bottom);
                    }
                    if (script is ClienteleUIManager clientele && clientele.panel) Visuals.Clientele = VanillaPanelArtwork.ReadSheet(
                        (RectTransform)clientele.panel.transform,null, ("merchandise",clientele.merchandiseCustomerTMP),
                        ("title",clientele.normalCustomerTitleTMP), ("arrivals",clientele.normalCustomerTMP));
                    if (script is BargainUIManager bargaining) Visuals.Bargaining = VanillaPanelArtwork.Bargain(bargaining.panelPrefab);
                    if (script is NegociationUIManager market && market.tabletPrefab != null)
                    {
                        tabletLayout = market;
                        if (market.audioSourceCashRegister != null) Visuals.Sounds[ShopWindows.CashRegister] = ReadCue(market.audioSourceCashRegister);
                    }
                    if (script is ScratcherUIManager scratch && scratch.ui && scratch.back && scratch.scratchInputs.Count == 3)
                    {
                        var parts = new List<(string,Component)> { ("back",scratch.back.transform) };
                        foreach (var input in scratch.scratchInputs) parts.Add(("spot"+input.slot,input));
                        foreach (var button in scratch.ui.GetComponentsInChildren<Button>(true))
                            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                                if (button.onClick.GetPersistentMethodName(i) == "OnTurnButtonClicked") parts.Add(("turn",button));
                        Visuals.ScratchArtwork = VanillaPanelArtwork.ReadSheet((RectTransform)scratch.ui.transform,null,parts.ToArray());
                        Visuals.ScratchSymbols = scratch.symbolTextures.ToArray();
                        Visuals.ScratchFoil = scratch.scratchInputs[0].GetComponentInChildren<RawImage>(true)?.material;
                    }
                    if (script is PCUIManager orders) VanillaPanelArtwork.ReadOrders(orders,Visuals);
                    if (script is StorePC pc)
                    {
                        var computer = pc.gameObject; var letter = pc.letter; var dot = pc.dot;
                        Visuals.BindOrdersComputer = click => VanillaShopControl.Bind(computer,click);
                        Visuals.DrawOrderMail = (hasOrders,unread) =>
                        {
                            if (letter) letter.SetActive(hasOrders);
                            if (dot) dot.SetActive(unread);
                        };
                    }
                    if (script is StoreSoundPlayer storeSound && storeSound.gameOverAudioSource)
                        Visuals.EndingMusic = storeSound.gameOverAudioSource.clip;
                    if (script is StoreTablet tablet) Visuals.BindComputer = click => VanillaShopControl.Bind(tablet.gameObject, click);
                    // The authored text bindings own only their locale, font and string-table entry.
                    if (script is Outlinable || script.GetType().Assembly == typeof(EmporiumEntry).Assembly && script is not TMPLocalizer)
                        script.enabled = false;
                    if (script is StoreVendingMachine vending) BindFacility("vending_machine", vending.gameObject, vending.image);
                    if (script is StoreVendingFountain fountain) BindFacility("vending_fountain", fountain.gameObject, fountain.image);
                }
                if (root.GetComponent<EventSystem>() != null) root.SetActive(false);
                if (root.TryGetComponent<Camera>(out var camera) && camera.isActiveAndEnabled) hasCamera = true;
                if (root == Visuals.Canvas.gameObject || root == Visuals.OverlayCanvas?.gameObject)
                {
                    foreach (Transform child in root.transform) child.gameObject.SetActive(false);
                }
                else if (root.GetComponent<Canvas>() != null) root.SetActive(false);
            }
            if (storeLayout != null)
                Visuals.DrawPlumbing = unlocked =>
                {
                    if (storeLayout.wallRenderer) storeLayout.wallRenderer.sprite = unlocked ? storeLayout.wall1 : storeLayout.wall2;
                    if (storeLayout.wireRenderer) storeLayout.wireRenderer.sprite = unlocked ? storeLayout.wire1 : storeLayout.wire2;
                };
            if (storeLayout != null && storeLayout.darknessPanel != null && storeLayout.darknessPanel.TryGetComponent<Image>(out var shade))
            {
                Visuals.PowerShadeTint = shade.color;
                Visuals.PowerShadeArt = shade.sprite;
            }
            if (tabletLayout != null) Visuals.TradeTablet = VanillaTradeLayout.Read(tabletLayout.tabletPrefab);
            if (pauseLayout != null && storeLayout != null)
            {
                Visuals.Pause = VanillaPauseLayout.Read(pauseLayout, storeLayout);
                if (pauseLayout.audioSource != null) Visuals.Sounds[ShopWindows.PauseSound] = ReadCue(pauseLayout.audioSource);
            }
            if (entry?.storeInteractables != null)
            {
                foreach (var source in entry.storeInteractables.GetComponentsInChildren<TooltipContainer>(true))
                {
                    var prompt = source.GetComponent<TooltipInterface>() switch
                    {
                        StoreBell => FixturePrompt.Bell, StoreDismissButton => FixturePrompt.Dismiss,
                        StoreShutterButton => FixturePrompt.Shutter, StoreDoor => FixturePrompt.Door,
                        StoreBedroll => FixturePrompt.Bed, StoreCalendar => FixturePrompt.Calendar,
                        StoreTablet => FixturePrompt.Tablet, StoreTransferButton => FixturePrompt.Transfer,
                        StorePC => FixturePrompt.PC, StoreMagnifyingGlass => FixturePrompt.Magnifier,
                        Shotgun => FixturePrompt.Shotgun, StoreClientCounter => FixturePrompt.Waiting, _ => FixturePrompt.Caption
                    };
                    var hint = source.gameObject.AddComponent<ShopFixtureHint>();
                    hint.Prompt = prompt;
                    if (prompt == FixturePrompt.Caption)
                    {
                        foreach (var facility in Visuals.Facilities)
                            if (facility.Value.Target != null && (source.gameObject == facility.Value.Target || source.transform.IsChildOf(facility.Value.Target.transform)))
                            { hint.CustomControlId = facility.Key; break; }
                    }
                    hint.Caption = () => source.content;
                    Visuals.Hints.Add(hint);
                }
            }
            Visuals.ShopOnly = new[] { entry?.storeInteractables, entry?.storePhysical, wallDay?.gameObject, wallCash?.gameObject,
                storeLayout?.clientCounter, shutter?.blockerGameObject?.transform.parent?.gameObject };
            Visuals.DrawWall = (amount, date) =>
            {
                if (wallDay != null) { VanillaShopSurface.Reveal(wallDay.gameObject); wallDay.text = date; }
                if (wallCash != null) { VanillaShopSurface.Reveal(wallCash.gameObject); wallCash.text = amount + GeneralHelper.CreditIcon(); }
            };
            if (storeLayout && storeLayout.mainCamera && storeLayout.shootingCamera && storeLayout.arm && storeLayout.shootingUI)
            {
                var hand = storeLayout.arm.GetComponent<Arm>();
                var flash = storeLayout.arm.transform.Find("_MuzzleFlash");
                if (hand && flash && storeLayout.shootingWoundRenderer && storeLayout.shootingBodyRenderer && storeLayout.body)
                {
                    Visuals.ShotView = new CounterShotView(hand.transform,flash.gameObject,hand.TriggerMuzzleFlash,storeLayout.shootingUI,
                        storeLayout.shootingWoundRenderer,storeLayout.shootingWoundSprites,storeLayout.woundFrameDuration,
                        storeLayout.shootingBodyRenderer,storeLayout.shootingBodySprites,storeLayout.bodyFrameDuration,storeLayout.body,storeLayout.shotDarkenColor);
                    Visuals.ShotView.Reset();
                    Visuals.ShotView.ShowBody(false);
                }
                var closeup = new VanillaCounterView(storeLayout, Visuals, wallCash?.gameObject, wallDay?.gameObject);
                Visuals.CounterCamera = storeLayout.mainCamera.GetComponent<Camera>();
                Visuals.CloseupCamera = storeLayout.shootingCamera.GetComponent<Camera>();
                Visuals.ShowCounterView = closeup.Show;
                Visuals.UpdateViewportCamera = closeup.UpdateCamera;
                Visuals.ToggleViewportZoom = closeup.ToggleZoom;
                Visuals.ViewportBackKey = () => KeyBindHelper.Get("secondary_click");
            }
            if (actor != null) Visuals.Actor = CreateVisitor(actor, scene);
            if (storeLayout && storeLayout.secGameObject && storeLayout.secGameObject2)
            {
                var lead = CreateOfficer(storeLayout.secGameObject,scene);
                var partner = CreateOfficer(storeLayout.secGameObject2,scene);
                var glass = storeLayout.StoreGlass;
                if (lead && partner && glass && glass.gameObject)
                    Visuals.ArrestArtwork = (lead,partner,glass.gameObject.transform,
                        glass.endPosition != glass.startPosition ? glass.startPosition : glass.gameObject.transform.position);
            }
            if (findTrack == null && AudioManager.Exists && AudioManager.Instance.audioDirectory is { } sounds)
            {
                findTrack = id => sounds.HasAudioClip(id) ? sounds.GetAudioClip(id) : null;
            }
            Visuals.FindSound = id => id.Source == Resources.ResourceId.VanillaSource && id.Kind == "sound" &&
                findTrack?.Invoke(id.Id) is AudioClip clip ? new ProbablyOverhaul.Audio.AudioCue(clip) : null;
            if (phonePanel != null && phoneDialog != null)
            {
                Visuals.Phone = VanillaPhoneLayout.Read(phonePanel, phoneDialog);
                void Cue(string id, AudioSource source)
                {
                    if (source != null) Visuals.Sounds.Add(ShopPhoneWindow.Sound(id), ReadCue(source));
                }
                if (findTrack?.Invoke("effect_button3") is AudioClip keyTone)
                    Visuals.Sounds[ShopPhoneWindow.Sound("key")] = new ProbablyOverhaul.Audio.AudioCue(keyTone);
                Cue("pickup", phonePanel.phonePickup); Cue("drop", phonePanel.phoneDrop);
                Cue("ring", phonePanel.phoneCalling); Cue("no_answer", phonePanel.phoneNoNumber);
                Cue("answer", phonePanel.phoneClientPickup); Cue("hang_up", phonePanel.phoneClientDrop);
            }
            if (mapPanel?.transitPrefab != null) Visuals.Transit = VanillaTransitLayout.Read(mapPanel, storeLayout);
            if (paperTemplates && paperTemplates.secSlip && paperTemplates.secSlip.TryGetComponent<SecuritySlip>(out var receipt))
                Visuals.SecurityReceipt = VanillaPanelArtwork.ReadSheet((RectTransform)receipt.transform,null,("title",receipt.title),("body",receipt.body));
            Visuals.WantedBulletin = VanillaWantedArtwork.Read(paperTemplates?.wantedPanel);
            Visuals.Documents = VanillaDocumentLayout.Read(paperTemplates, handnotes, guides, waterStrip, checker);
            Visuals.PageHost = VanillaDocumentLayout.ReadPageHost(guides);
            void Sound(Resources.ResourceId id, AudioSource source)
            { if (source != null) Visuals.Sounds[id] = ReadCue(source); }
            Sound(ShopDocumentWindow.Pickup, paperTemplates?.audioSourcePickup);
            Sound(ShopDocumentWindow.Drop, paperTemplates?.audioSourceDrop);
            var voiceSource = Visuals.Dialogue?.clientBubble.Text.GetComponent<Febucci.UI.Examples.TAnimSoundWriter>()?.source;
            if (voiceSource != null)
                foreach (var clip in UnityEngine.Resources.FindObjectsOfTypeAll<AudioClip>())
                    for (int i = 0; i < 3; i++)
                        if (clip.name == "Typewriter sound " + (i + 1))
                            Visuals.CharacterCues[i] = new ProbablyOverhaul.Audio.AudioCue(clip, voiceSource.volume, voiceSource.pitch, false, voiceSource.outputAudioMixerGroup);
            Sound(CounterArrestView.Alarm, EmporiumAudioPlayer.Instance?.alarm2);
            Sound(CounterArrestView.GlassDoor, EmporiumAudioPlayer.Instance?.airlock_ext_open);
            Sound(ShopDocumentWindow.Flip, EmporiumAudioPlayer.Instance?.flip1);
            Sound(ProbablyOverhaul.Gameplay.GameAudio.Ratchet, EmporiumAudioPlayer.Instance?.ratchet);
            Sound(SupplyCrates.OpenSound, EmporiumAudioPlayer.Instance?.audioClickClick);
            Sound(SupplyCrates.WrongCardSound, EmporiumAudioPlayer.Instance?.audioNegativeTwoBeep);
            Sound(new ProbablyOverhaul.Resources.ResourceId("ps","sound","tools/aug_alert"), EmporiumAudioPlayer.Instance?.alarm2);
            Sound(WaterScannerWindow.PrintSound, EmporiumAudioPlayer.Instance?.audioLabeler);
            Sound(InspectionWindow.Exposed, EmporiumAudioPlayer.Instance?.audioBeatVictory);
            Sound(InspectionWindow.Rejected, EmporiumAudioPlayer.Instance?.audioFail);
            var effects = EmporiumAudioPlayer.Instance;
            Sound(ShopSounds.PanelButton, effects?.audioButton1);
            Sound(ShopWindows.CalendarOpen, effects?.audioButton1);
            Sound(ShopSounds.PanelBack, effects?.audioButton2);
            Sound(ShopSounds.PanelOpen, effects?.audioButton3);
            Sound(ShopSounds.PanelClose, effects?.audioButton4);
            Sound(ShopSounds.Bedroll, effects?.audioBedroll);
            Sound(ShopSounds.LampClick, effects?.audioLampClick);
            Sound(SecurityRecordWindow.ToggleSound, EmporiumAudioPlayer.Instance?.audioButton1);
            if (!hasCamera) throw new InvalidOperationException("The installed shop has no active camera.");

            if (Input == null || !Input.isActiveAndEnabled)
                throw new InvalidOperationException("The installed menu input was lost during the shop transition.");
            if (!SceneManager.SetActiveScene(scene))
                throw new InvalidOperationException("Unity could not activate the installed shop.");
            // Keep drawing the menu while the installed shop is loading.
            SuspendMenu();
            EventSystem.current = Input;
            ApplyDisplay(entry);
            LetterboxManager.LayoutChanged += UpdateScale;
            UpdateScale();
            if (shutter == null) throw new InvalidOperationException("The installed shop has no shutter button.");
            var glassRenderer = storeLayout?.StoreGlass?.gameObject?.GetComponentInChildren<SpriteRenderer>();
            var shutterFrame = glassRenderer?.transform?.parent?.Find("shutterFrame")
                ?? shutter.transform.parent?.Find("shutterFrame")
                ?? glassRenderer?.transform?.parent;
            Visuals.Shutter = new ShutterLayout { Control = shutter.gameObject, Blocker = shutter.blockerGameObject.transform,
                Mask = shutter.blockerMaskObject.rectTransform, Button = shutter.buttonRenderer, Normal = shutter.spriteNormal,
                Hover = shutter.spriteHover, Pressed = shutter.spriteClick, StoreGlass = glassRenderer, ShutterFrame = shutterFrame };
            if (glassRenderer != null)
            {
                var glassControl = storeLayout.StoreGlass;
                var glassRest = glassControl != null && glassControl.gameObject != null && glassControl.endPosition != glassControl.startPosition
                    ? glassRenderer.transform.position + (glassControl.startPosition - glassControl.gameObject.transform.position)
                    : glassRenderer.transform.position;
                Visuals.Anchors[Presentation.ShopAnchors.StoreGlass] = new Presentation.SceneAnchorEntry(Presentation.ShopAnchors.StoreGlass, glassRenderer.transform)
                    { SpriteRenderer = glassRenderer, Renderer = glassRenderer, Camera = Visuals.CounterCamera, RestPosition = glassRest };
            }
            if (shutterFrame != null)
                Visuals.Anchors[Presentation.ShopAnchors.ShutterFrame] = new Presentation.SceneAnchorEntry(Presentation.ShopAnchors.ShutterFrame, shutterFrame)
                    { SpriteRenderer = glassRenderer, Renderer = glassRenderer, Camera = Visuals.CounterCamera };
            if (shutter.blockerGameObject != null)
                Visuals.Anchors[Presentation.ShopAnchors.ShutterBlocker] = new Presentation.SceneAnchorEntry(Presentation.ShopAnchors.ShutterBlocker, shutter.blockerGameObject.transform);
            if (shutter.blockerMaskObject != null)
                Visuals.Anchors[Presentation.ShopAnchors.ShutterMask] = new Presentation.SceneAnchorEntry(Presentation.ShopAnchors.ShutterMask, shutter.blockerMaskObject.rectTransform);
            Visuals.Anchors[Presentation.ShopAnchors.ShutterButton] = new Presentation.SceneAnchorEntry(Presentation.ShopAnchors.ShutterButton, shutter.transform)
                { SpriteRenderer = shutter.buttonRenderer, Renderer = shutter.buttonRenderer, Camera = Visuals.CounterCamera };
            if (Visuals.Actor != null)
                Visuals.Anchors[Presentation.ShopAnchors.VisitorActor] = new Presentation.SceneAnchorEntry(Presentation.ShopAnchors.VisitorActor, Visuals.Actor.transform)
                    { SpriteRenderer = Visuals.Actor.FaceRenderer, Renderer = Visuals.Actor.FaceRenderer, Camera = Visuals.CounterCamera };
            Sound(ShopShutter.Click, shutter.audioSource); Sound(ShopShutter.Open, shutter.audioSourceShutterOpen);
            Sound(ShopShutter.Close, shutter.audioSourceShutterClose); Sound(ShopShutter.Finished, shutter.audioSourceShutterClosed);
            if (transfer != null)
            {
                Visuals.BindCounterTransfer = action => VanillaShopControl.Bind(transfer.gameObject, action);
                Sound(ShopSounds.Transfer, transfer.audioSource);
            }
            if (poster != null)
            {
                Visuals.BindPoster = action => VanillaShopControl.Bind(poster.gameObject, action);
                var rendererForPoster = poster.spriteRenderer;
                var raisedSprite = poster.pulled;
                var loweredSprite = poster.normaleNoShadow;
                Visuals.ShowPoster = (raised, animate) =>
                {
                    rendererForPoster.sprite = raised ? raisedSprite : loweredSprite;
                };
            }
            Visuals.TrashSprites = LoadFixtureSprites("Items/items_furniture", "trashcan0", "trashcan25", "trashcan50", "trashcan75", "trashcan100");
            Visuals.DossierSprites = LoadFixtureSprites("Items/dossier", "dossier_0", "dossier_1", "dossier_2", "dossier_3");
            Visuals.TrashLabel = LocHelper.GetLocalizedItem("item_trashcan_name");
            Visuals.DossierLabel = LocHelper.GetLocalizedItem("item_dossier_name");
            
            Visuals.DragOpacity = UISettings.current.dragOpacity;
            Visuals.BlockedCell = renderer.redSquare;
            Visuals.SelectionCell = renderer.blueSquare;
            Visuals.HoverCell = renderer.whiteSquare;
            Visuals.SingleClickChoice = () => EmporiumOption.SingleClickChoice;
            Visuals.FixtureCell = RenderHandler.TryLoadFromAtlas("Window/machinery", "cell");
            Visuals.InventoryWindowOffset = ItemMouseDoubleClickHandler.current.openWindowTranslation;
            Visuals.ControlSkin = new ProbablyOverhaul.Presentation.WindowControlSkin
            {
                Button = MachineryStyle.ButtonNormal, ButtonHover = MachineryStyle.ButtonHover, ButtonPressed = MachineryStyle.ButtonPressed,
                RadioOn = MachineryStyle.RadioOn, RadioOff = MachineryStyle.RadioOff, RadioPressed = MachineryStyle.RadioPressed,
                RadioOnHover = MachineryStyle.RadioOnHover, RadioOffHover = MachineryStyle.RadioOffHover,
                Track = MachineryStyle.PlateNotched, Thumb = MachineryStyle.SliderThumbNormal, ThumbHover = MachineryStyle.SliderThumbHover,
                ProgressFrame = MachineryStyle.ProgressFrame, Tab = MachineryStyle.TabPlate,
                IndicatorFrame = RenderHandler.LoadFromAtlas("Window/elements_inner", "indicator_frame"),
                IndicatorOn = RenderHandler.LoadFromAtlas("Window/elements_inner", "light_green"),
                IndicatorOff = RenderHandler.LoadFromAtlas("Window/elements_inner", "light_red")
            };
            Visuals.MachineSkin = new MachinePanelSkin
            {
                LabelPlate = MachineryStyle.PlateNotched, Vent = MachineryStyle.Vent, Flat = MachineryStyle.White,
                LabelTint = MachineryStyle.LABEL_PLATE, LabelText = MachineryStyle.LABEL_TEXT,
                DisabledTint = MachineryStyle.BUTTON_DISABLED_TINT, DisabledText = MachineryStyle.BUTTON_TEXT_DISABLED,
                SocketColor = MachineryStyle.CELL_COLOR, PanelPadding = MachineryStyle.PANEL_PAD,
                IntakePadding = MachineryStyle.INTAKE_PAD, ContentTop = MachineryStyle.CONTENT_Y,
                LabelHeight = MachineryStyle.LABEL_H, LabelSize = MachineryStyle.LABEL_TEXT_SIZE,
                LabelMinimumWidth = MachineryStyle.LABEL_MIN_W, IconMinimumWidth = MachineryStyle.LABEL_ICON_W,
                LabelPadding = MachineryStyle.LABEL_TEXT_PAD, ButtonHeight = MachineryStyle.BUTTON_H,
                ButtonSize = MachineryStyle.BUTTON_TEXT_SIZE, ButtonPadding = MachineryStyle.BUTTON_TEXT_PAD,
                StackGap = MachineryStyle.STACK_GAP
            };
            Visuals.WindowFrame = MachineryStyle.BevelFrame;
            Visuals.WindowIntake = MachineryStyle.Intake;
            Visuals.WindowClose = RenderHandler.TryLoadFromAtlas("Window/elements_outer", "border_top_button_x");
            Visuals.WindowCloseHover = RenderHandler.TryLoadFromAtlas("Window/elements_outer", "border_top_button_x_select");
            Visuals.WindowClosePressed = RenderHandler.TryLoadFromAtlas("Window/elements_outer", "border_top_button_x_inverted");
            Visuals.WindowPanelColor = MachineryStyle.PANEL;
            Visuals.WindowRuleColor = MachineryStyle.RULE;
            Visuals.WindowTitleColor = MachineryStyle.TITLE_TEXT;
            Color holdBackground = RenderHandler.GetColorFromPalette(RenderHandler.ColorPalette.Black);
            holdBackground.a = .55f;
            Visuals.HoldBackground = holdBackground;
            Visuals.InstantBell = () => EmporiumOption.Instance.instantCallNextCustomer;
            Visuals.InstantDismiss = () => EmporiumOption.Instance.instantDismissCustomer;
            Visuals.InstantReport = () => EmporiumOption.Instance.instantCallSecurity;
            Visuals.BellKey = () =>
            {
                if (KeyBindHelper.SuppressHotkeys || StoreUIManager.IsTextFieldFocused()) return default;
                var key = KeyBindHelper.Get("call_next_customer");
                return (key != KeyCode.None && UnityEngine.Input.GetKeyDown(key), key != KeyCode.None && UnityEngine.Input.GetKey(key), true);
            };
            if (bell != null)
            {
                Sound(ShopSounds.Bell, bell.audioSource);
                Visuals.BellControl = VanillaShopControl.Style(bell.gameObject, bell.buttonRenderer, bell.spriteNormal, bell.spriteHover, bell.spriteClick);
            }
            if (dismiss != null)
            {
                Sound(ShopSounds.Dismiss, dismiss.audioSource);
                Visuals.DismissControl = VanillaShopControl.Style(dismiss.gameObject);
            }
            if (phone != null) Visuals.BindPhone = action => VanillaShopControl.Bind(phone.gameObject, action);
            if (door != null) Visuals.BindDoor = action => VanillaShopControl.Bind(door.gameObject, action);

            var sound = StoreSoundPlayer.Instance;
            if (sound != null && sound.gameObject.scene == scene && sound.ambianceAudioSource != null)
            {
                var channel = sound.ambianceAudioSource;
                void BindAmbient(Resources.ResourceId id, AudioClip clip)
                {
                    if (clip != null) Visuals.Sounds[id] = new Audio.AudioCue(clip, channel.volume, channel.pitch, channel.loop, channel.outputAudioMixerGroup,
                        () => EmporiumOption.Instance.backgroundVolume);
                }
                BindAmbient(Gameplay.GameAudio.Shop, sound.storeAmbient);
                BindAmbient(new("ps", "sound", "shop/ambient/dumping_ground"), sound.dumpingGroundAmbient);
                BindAmbient(new("ps", "sound", "shop/ambient/commissary"), sound.commissaryAmbient);
                BindAmbient(new("ps", "sound", "shop/ambient/dr_jackson"), sound.inventorAmbient);
                channel.Stop();
            }
        }
        catch (Exception error) { loadError = error; }
    }

    private static Sprite[] LoadFixtureSprites(string atlas, params string[] names)
    {
        var frames = new Sprite[names.Length];
        for (int i = 0; i < names.Length; i++) frames[i] = RenderHandler.TryLoadFromAtlas(atlas, names[i]);
        return frames;
    }

    private static ProbablyOverhaul.Audio.AudioCue ReadCue(AudioSource source) =>
        new(source.clip, source.volume, source.pitch, source.loop, source.outputAudioMixerGroup);

        private void BindFacility(string name, GameObject target, SpriteRenderer renderer)
        {
            var id = new ProbablyOverhaul.Resources.ResourceId("ps","item",name);
            var anchorId = Presentation.ShopAnchors.Anchor(Resources.ResourceId.VanillaSource, name);
            Visuals.Anchors[anchorId] = new Presentation.SceneAnchorEntry(anchorId, target.transform)
            {
                SpriteRenderer = renderer
            };
            Visuals.Facilities.Add(id,(click => VanillaShopControl.Bind(target,click),sprite =>
            {
                target.SetActive(sprite != null);
                if (sprite) renderer.sprite=sprite;
            },target));
        }

    private void UpdateScale()
    {
        float scale = GetShopScale(LetterboxManager.GameAreaWidth, LetterboxManager.GameAreaHeight);
        Visuals.Canvas.scaleFactor = scale;
        if (windowScaler != null) windowScaler.scaleFactor = scale;
        if (Visuals.OverlayCanvas != null) Visuals.OverlayCanvas.scaleFactor = scale;
        if (overlayScaler != null) overlayScaler.scaleFactor = scale;
    }

    internal static float GetShopScale(int width, int height) => (width, height) switch
    {
        (960, 540) => 1f,
        (1280, 720) => 1.335f,
        (1366, 768) => 1.43f,
        (1600, 900) => 1.66667f,
        (1920, 1080) => 2f,
        (2560, 1440) => 2.67f,
        (3840, 2160) => 4f,
        _ => ScaleGameAreaHeight(height)
    };

    private static float ScaleGameAreaHeight(int height)
    {
        float scale = height / 540f;
        if (Mathf.Abs(scale - Mathf.Round(scale)) > .001f) scale *= 1.00125f;
        return Mathf.Max(1f, scale);
    }

    private static CounterVisitorActor CreateVisitor(StoreClientMono source, Scene scene) =>
        CreateActor(source,source.image,source.pathRight,source.shadowColor,source.solidPhaseFraction,source.fadeInCurve,scene);

    private static CounterVisitorActor CreateOfficer(GenericClientMono source,Scene scene) => !source ? null :
        CreateActor(source,source.image,null,source.shadowColor,source.solidPhaseFraction,source.fadeInCurve,scene);

    private static CounterVisitorActor CreateActor(MonoBehaviour source, SpriteRenderer original, DOTweenPath exit,
        Color shadow, float phase, AnimationCurve fade, Scene scene)
    {
        var walk = source.GetComponent<DOTweenPath>();
        if (!original || !walk || walk.wps.Count == 0) return null;
        var node = new GameObject("Counter actor");
        SceneManager.MoveGameObjectToScene(node,scene);
        node.transform.localScale = original.transform.lossyScale;
        node.transform.rotation = original.transform.rotation;
        node.layer = original.gameObject.layer;
        var face = node.AddComponent<SpriteRenderer>();
        face.sortingLayerID = original.sortingLayerID; face.sortingOrder = original.sortingOrder;
        face.sharedMaterial = original.sharedMaterial; face.maskInteraction = original.maskInteraction;
        face.flipX = original.flipX; face.flipY = original.flipY;
        var entrance = original.transform.position;
        Vector3 offset = entrance-source.transform.position;
        Vector3[] Points(DOTweenPath path) => path.wps.ConvertAll(point => point + offset).ToArray();
        var arrival = Points(walk);

        Func<Transform,Tween> Bind(DOTweenPath path, Vector3[] points)
        {
            var duration = path.duration; var type = path.pathType; var mode = path.pathMode;
            var resolution = path.pathResolution; var ease = path.easeType; var curve = path.easeCurve;
            return target =>
            {
                var movement = ShortcutExtensions.DOPath(target,points,duration,type,mode,resolution);
                return ease == Ease.INTERNAL_Custom ? movement.SetEase(curve) : movement.SetEase(ease);
            };
        }
        var enter = Bind(walk,arrival);
        var leave = exit && exit.wps.Count != 0 ? Bind(exit,Points(exit)) : null;
        var idle = source.GetComponent<IdleAnimator>();
        var view = node.AddComponent<CounterVisitorActor>();
        var axis = idle ? idle.axis.normalized : Vector3.up;
        if (source.transform.parent != null) axis = source.transform.parent.TransformVector(axis);
        view.Configure(face,entrance,(target,leaving) => leaving ? leave(target) : enter(target),axis,
            idle && IdleAnimator.GloballyEnabled ? idle.amplitude : 0,idle ? idle.frequency : 1,idle && idle.useUnscaledTime,
            shadow,phase,fade);
        view.ReverseNormalDeparture = leave == null;
        return view;
    }

    private static void ApplyDisplay(EmporiumEntry entry)
    {
        if (entry != null && entry.pixelPerfectCamera != null)
        {
            var camera = entry.pixelPerfectCamera;
            int width = camera.refResolutionX;
            int height = camera.refResolutionY;
            // Match the installed artwork's pixel grid at integral scales. Let the regular
            // camera fill the viewport at fractional scales, such as 2560x1440.
            camera.enabled = camera.enabled && width > 0 && height > 0 &&
                Screen.width % width == 0 && Screen.height % height == 0 && Screen.width / width == Screen.height / height;
            if (entry.outliner != null && entry.outliner.enabled)
            {
                entry.outliner.enabled = false;
                entry.outliner.enabled = true;
            }
        }
        LetterboxManager.Refresh();
    }

    internal void Attach(GameObject application)
    {
        if (loadError != null) throw new InvalidOperationException("Could not prepare the installed shop.", loadError);
        if (!shop.isLoaded) throw new InvalidOperationException("The installed shop scene did not load.");
        SceneManager.MoveGameObjectToScene(application, shop);
    }

    internal AsyncOperation Return(GameObject application)
    {
        if (ReferenceEquals(loading, this)) { abandoned = true; return null; }
        if (application.scene == shop) SceneManager.MoveGameObjectToScene(application, menu);
        return Release();
    }

    private AsyncOperation Release()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        LetterboxManager.LayoutChanged -= UpdateScale;
        windowScaler = overlayScaler = null;
        AsyncOperation unload = null;
        if (shop.isLoaded)
        {
            foreach (var root in shop.GetRootGameObjects())
                if (root.GetComponent<Camera>() != null) root.SetActive(false);
            if (menu.isLoaded) SceneManager.SetActiveScene(menu);
            unload = SceneManager.UnloadSceneAsync(shop);
        }
        foreach (var root in suspendedMenuRoots)
            if (root != null) root.SetActive(true);
        suspendedMenuRoots.Clear();
        shop = default;
        if (Visuals?.Silhouette != null) UnityEngine.Object.Destroy(Visuals.Silhouette);
        Visuals = null;
        return unload;
    }

    public void Dispose()
    {
        if (ReferenceEquals(loading, this)) { abandoned = true; return; }
        if (shop.isLoaded || suspendedMenuRoots.Count != 0) Release();
    }
}
