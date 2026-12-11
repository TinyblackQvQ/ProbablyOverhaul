using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

/// <summary>References borrowed from the running game's shop presentation.</summary>
public class ShopViewResources
{
    private readonly Dictionary<ShopSpriteReference, Sprite> itemSprites = new();
    public Resources.AssetCatalog Assets { get; set; }
    public Func<string, string, string> Translate { get; set; }
    public AudioClip EndingMusic { get; set; }
    public readonly Dictionary<Resources.ResourceId,(Action<Action> Bind,Action<Sprite> Draw,GameObject Target)> Facilities = new();
    public readonly Dictionary<Resources.ResourceId, Presentation.SceneAnchorEntry> Anchors = new();
    public IReadOnlyList<Presentation.TooltipPresenterDefinition> TooltipPresenters;
    public Action<bool> DrawPlumbing;
    public ShopPanelArtwork ScratchArtwork;
    public Texture2D[] ScratchSymbols;
    public Material ScratchFoil;
    public CounterVisitorActor Actor;
    public (CounterVisitorActor Lead, CounterVisitorActor Partner, Transform Glass, Vector3 Closed) ArrestArtwork;
    public CounterArrestView Arrest;
    public CounterDialogueLayout Dialogue;
    public Material Silhouette { get; set; }
    public Sprite SpeechSkin, PlayerSpeechSkin, ReplySkin, NameSkin;
    public Color SpeechText, PlayerSpeechText, ReplyText, NameText;
    public Func<string, string> UiText;
    public string Ui(string key) => UiText?.Invoke(key) ?? key;
    public Action<long, string> DrawWall;
    public CalendarLayout Calendar;
    public Color? PowerShadeTint;
    public Sprite PowerShadeArt;
    public Func<ShopQuickMove?> QuickMove;
    public Func<bool> ReadTypewriter;
    public bool Typewriter => ReadTypewriter?.Invoke() ?? true;
    public Presentation.ITextEffect RevealText = Presentation.TextEffect.Typewriter;
    public Action<Action> BindBed, BindCalendar, BindCredits, BindReputation, BindComputer, BindOrdersComputer;
    public Action<bool,bool> DrawOrderMail;
    public Func<float> GetMusicVolume, GetEffectsVolume;
    public Action<float> SetMusicVolume;
    public ShopPanelArtwork Bargaining, Recorder, Clientele, OrderSheet, OrderCard;
    public Action<UnityEngine.UI.GridLayoutGroup> ApplyOrderGrid;
    public TradeTabletArtwork.Caption RecorderLine;
    public TradeTabletArtwork.Plate RecorderSeparator;
    public float RecorderRowSpacing { get; set; }
    public RectOffset RecorderPadding;
    public Action<Action> BindRecorder, BindClientele;
    public TradeTabletArtwork TradeTablet;
    public PauseLayout Pause;
    public Func<string> UnownedHint, PinnedHint;
    public Func<long,long,string> EstimatedValue;
    public Func<long,string> BoughtAt;
    public Func<string> OpenItemHint;
    public IReadOnlyList<Presentation.TooltipBlockDefinition> TooltipBlocks;
    public IReadOnlyList<Presentation.CustomerTooltipBlockDefinition> CustomerTooltipBlocks;
    public IReadOnlyList<Presentation.ControlTooltipBlockDefinition> ControlTooltipBlocks;
    public ReputationLayout Reputation;
    public PhoneLayout Phone;
    public NetworkArtwork Network;
    public PaperFormControls PaperForm;
    public Func<Resources.ResourceId, Audio.AudioCue> FindSound;
    public readonly Audio.AudioCue[] CharacterCues = new Audio.AudioCue[3];
    public readonly Dictionary<Resources.ResourceId, Audio.AudioCue> Sounds = new();
    public readonly List<ShopFixtureHint> Hints = new();
    public TransitLayout Transit;
    public GameObject[] ShopOnly = Array.Empty<GameObject>();
    public WantedBulletinSkin WantedBulletin;
    public InspectionArtwork Inspection;
    public ShopPanelArtwork PlantAnalyser, WaterScanner, ChemicalScanner, LabelPrinter, LabelRow, NamePrinter;
    public int NameLength { get; set; }
    public ShopPanelArtwork NewspaperSheet, SecurityReceipt;
    public ShopPanelArtwork SecurityRecord, ExchangeDirective;
    public Action<Transform> ArrangeLabelRows, ArrangeLabelControls;
    public GameObject AlarmControl, SidearmControl, BellControl, DismissControl;
    public Func<bool> InstantReport, InstantBell, InstantDismiss;
    public Func<(bool pressed, bool held, bool allowed)> BellKey;
    public Color HoldBackground;
    public Action<bool> ShowSidearm;
    public Action<CounterViewMode> ShowCounterView;
    public Camera CounterCamera, CloseupCamera;
    public GameObject CustomerViewportControl;
    public Action ToggleViewportZoom, UpdateViewportCamera;
    public Func<KeyCode> ViewportBackKey;
    public CounterShotView ShotView;
    public Dictionary<Resources.ResourceId, DocumentLayout> Documents;
    public ShopPanelArtwork PageHost;
    public Sprite SpriteFor(IGameItem item)
    {
        ShopSpriteReference art;
        if (item.TryGet<IItemSpriteVariant>(out var variant)) art = variant.Art;
        else if (!item.TryGet<ShopSpriteReference>(out art)) return UnknownItem;
        return Art(art) ?? UnknownItem;
    }

    public Sprite Art(ShopSpriteReference art)
    {
        if (art == null || Assets == null) return null;
        if (!itemSprites.TryGetValue(art, out var sprite))
        {
            sprite = Assets.GetSprite(art.Id);
            itemSprites.Add(art, sprite);
        }
        return sprite;
    }

    public Unity.Visuals.RenderLayerContent SpriteContent(IGameItem item)
    {
        if (item == null) return default;
        if (Assets != null)
        {
            ShopSpriteReference art;
            if (item.TryGet<IItemSpriteVariant>(out var variant)) art = variant.Art;
            else if (!item.TryGet<ShopSpriteReference>(out art)) art = null;
            if (art != null) return ((Unity.Visuals.ISpriteLayerSource)Assets).GetLayer(art.Id);
        }
        var sprite = SpriteFor(item);
        if (sprite == null || sprite.texture == null) return default;
        var pixels = sprite.textureRect;
        var offset = sprite.textureRectOffset;
        var size = sprite.rect.size;
        var texture = sprite.texture;
        var uv = new Rect(pixels.x / texture.width, pixels.y / texture.height, pixels.width / texture.width, pixels.height / texture.height);
        var bounds = new Rect(offset.x / size.x, offset.y / size.y, pixels.width / size.x, pixels.height / size.y);
        return new Unity.Visuals.RenderLayerContent(texture, bounds, uv: uv);
    }

    public readonly Canvas Canvas;
    public Canvas OverlayCanvas { get; set; }
    public int CellSize { get; }
    public readonly Sprite Grid, Highlight, Fill, Border, Inside, UnknownItem;
    public readonly Sprite ButtonNormal, ButtonHover, ButtonPressed;
    private readonly Func<TMP_FontAsset> currentFont;
    public TMP_FontAsset Font => currentFont();
    public readonly Color TextColor, ButtonTextColor;
    public ShutterLayout Shutter;
    public ConfirmationLayout ConfirmShutter;
    public Action<int?> ShowWaiting;
    public Func<int, string> WaitingHint;
    public Action<string, bool> DrawNotification;
    public Func<float> NotificationDuration;
    public Action<Action> BindCounterTransfer { get; set; }
    public Action<Action> BindPoster { get; set; }
    public Action<bool, bool> ShowPoster { get; set; }
    public Sprite[] TrashSprites { get; set; }
    public Sprite[] DossierSprites { get; set; }
    public string TrashLabel { get; set; }
    public string DossierLabel { get; set; }
    public Func<(bool CW, bool CCW, bool Flip, bool Reset)> ReadDragKeys;
    public Func<int> ReadGroupScrollDelta { get; set; }
    public Func<bool> SuppressHotkeys { get; set; }
    public Func<bool> DeveloperToolsEnabled { get; set; }
    public Func<bool> ProductionStore { get; set; }
    public Func<bool> SecondaryPressed;
    public float DragSnapSpeed { get; set; } = float.PositiveInfinity;
    public float DragOpacity { get; set; } = .7f;
    public Sprite BlockedCell;
    public Color CellInk = Color.white, TooltipInk = Color.white;
    public ShopPanelArtwork LinkTooltip, ConfirmationPanel;
    public TradeTabletArtwork.Plate? ConfirmationShade;
    public RectOffset LinkTooltipPadding;
    public Sprite TooltipFill;
    public Vector2 ItemTooltipOffset, DragTooltipOffset;
    public Func<Vector2, Vector2> ControlTooltipPosition;
    public float TooltipFontSize { get; set; } = 12;
    public Func<int> CharacterWidth;
    public Sprite HoverCell;
    public Func<bool> SingleClickChoice;
    public Sprite SelectionCell { get; set; }
    public Sprite FixtureCell { get; set; }
    public Vector2 InventoryWindowOffset;
    public Presentation.WindowControlSkin ControlSkin { get; set; }
    public MachinePanelSkin MachineSkin { get; set; }
    public Sprite WindowFrame { get; set; }
    public Sprite WindowIntake { get; set; }
    public Sprite WindowClose { get; set; }
    public Sprite WindowCloseHover { get; set; }
    public Sprite WindowClosePressed { get; set; }
    public Color WindowPanelColor { get; set; }
    public Color WindowRuleColor { get; set; }
    public Color WindowTitleColor { get; set; }
    public Action<Action> BindPhone { get; set; }
    public Action<Action> BindDoor { get; set; }

    public ShopViewResources(Canvas canvas, int cellSize, Sprite grid, Sprite highlight, Sprite fill,
        Sprite border, Sprite inside, Sprite unknownItem, Func<TMP_FontAsset> currentFont, Color textColor,
        Sprite buttonNormal, Sprite buttonHover, Sprite buttonPressed, Color buttonTextColor)
    {
        Canvas = canvas;
        CellSize = cellSize;
        Grid = grid;
        Highlight = highlight;
        Fill = fill;
        Border = border;
        Inside = inside;
        UnknownItem = unknownItem;
        this.currentFont = currentFont;
        TextColor = textColor;
        ButtonNormal = buttonNormal;
        ButtonHover = buttonHover;
        ButtonPressed = buttonPressed;
        ButtonTextColor = buttonTextColor;
    }
}
