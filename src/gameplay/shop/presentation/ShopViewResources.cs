using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

/// <summary>References borrowed from the running game's shop presentation.</summary>
internal sealed class ShopViewResources
{
    private readonly Dictionary<ShopSpriteReference, Sprite> itemSprites = new();
    internal Resources.AssetCatalog Assets { get; set; }
    internal Func<string, string, string> Translate { get; set; }
    internal readonly Dictionary<Resources.ResourceId,(Action<Action> Bind,Action<Sprite> Draw,GameObject Target)> Facilities = new();
    internal Action<bool> DrawPlumbing;
    internal ShopPanelArtwork ScratchArtwork;
    internal Texture2D[] ScratchSymbols;
    internal Material ScratchFoil;
    internal CounterVisitorActor Actor;
    internal (CounterVisitorActor Lead, CounterVisitorActor Partner, Transform Glass, Vector3 Closed) ArrestArtwork;
    internal CounterArrestView Arrest;
    internal CounterDialogueLayout Dialogue;
    internal Material Silhouette { get; set; }
    internal Sprite SpeechSkin, PlayerSpeechSkin, ReplySkin, NameSkin;
    internal Color SpeechText, PlayerSpeechText, ReplyText, NameText;
    internal Func<string, string> UiText;
    internal string Ui(string key) => UiText?.Invoke(key) ?? key;
    internal Action<long, string> DrawWall;
    internal CalendarLayout Calendar;
    internal Color? PowerShadeTint;
    internal Sprite PowerShadeArt;
    internal Func<ShopQuickMove?> QuickMove;
    internal Func<bool> ReadTypewriter;
    internal bool Typewriter => ReadTypewriter?.Invoke() ?? true;
    internal Presentation.ITextEffect RevealText = Presentation.TextEffect.Typewriter;
    internal Action<Action> BindBed, BindCalendar, BindCredits, BindReputation, BindComputer, BindOrdersComputer;
    internal Action<bool,bool> DrawOrderMail;
    internal Func<float> GetMusicVolume, GetEffectsVolume;
    internal Action<float> SetMusicVolume;
    internal ShopPanelArtwork Bargaining, Recorder, Clientele, OrderSheet, OrderCard;
    internal Action<UnityEngine.UI.GridLayoutGroup> ApplyOrderGrid;
    internal TradeTabletArtwork.Caption RecorderLine;
    internal TradeTabletArtwork.Plate RecorderSeparator;
    internal float RecorderRowSpacing { get; set; }
    internal RectOffset RecorderPadding;
    internal Action<Action> BindRecorder, BindClientele;
    internal TradeTabletArtwork TradeTablet;
    internal PauseLayout Pause;
    internal Func<string> UnownedHint, PinnedHint;
    internal Func<long,long,string> EstimatedValue;
    internal Func<long,string> BoughtAt;
    internal Func<string> OpenItemHint;
    internal IReadOnlyList<Presentation.TooltipBlockDefinition> TooltipBlocks;
    internal ReputationLayout Reputation;
    internal PhoneLayout Phone;
    internal NetworkArtwork Network;
    internal PaperFormControls PaperForm;
    internal Func<Resources.ResourceId, Audio.AudioCue> FindSound;
    internal readonly Audio.AudioCue[] CharacterCues = new Audio.AudioCue[3];
    internal readonly Dictionary<Resources.ResourceId, Audio.AudioCue> Sounds = new();
    internal readonly List<ShopFixtureHint> Hints = new();
    internal TransitLayout Transit;
    internal GameObject[] ShopOnly = Array.Empty<GameObject>();
    internal WantedBulletinSkin WantedBulletin;
    internal InspectionArtwork Inspection;
    internal ShopPanelArtwork PlantAnalyser, WaterScanner, ChemicalScanner, LabelPrinter, LabelRow, NamePrinter;
    internal int NameLength { get; set; }
    internal ShopPanelArtwork NewspaperSheet, SecurityReceipt;
    internal ShopPanelArtwork SecurityRecord, ExchangeDirective;
    internal Action<Transform> ArrangeLabelRows, ArrangeLabelControls;
    internal GameObject AlarmControl, SidearmControl, BellControl, DismissControl;
    internal Func<bool> InstantReport, InstantBell, InstantDismiss;
    internal Func<(bool pressed, bool held, bool allowed)> BellKey;
    internal Color HoldBackground;
    internal Action<bool> ShowSidearm;
    internal Action<CounterViewMode> ShowCounterView;
    internal Camera CounterCamera, CloseupCamera;
    internal GameObject CustomerViewportControl;
    internal Action ToggleViewportZoom, UpdateViewportCamera;
    internal Func<KeyCode> ViewportBackKey;
    internal CounterShotView ShotView;
    internal Dictionary<Resources.ResourceId, DocumentLayout> Documents;
    internal Sprite SpriteFor(IGameItem item)
    {
        ShopSpriteReference art;
        if (item.TryGet<IItemSpriteVariant>(out var variant)) art = variant.Art;
        else if (!item.TryGet<ShopSpriteReference>(out art)) return UnknownItem;
        return Art(art) ?? UnknownItem;
    }

    internal Sprite Art(ShopSpriteReference art)
    {
        if (art == null || Assets == null) return null;
        if (!itemSprites.TryGetValue(art, out var sprite))
        {
            sprite = Assets.GetSprite(art.Id);
            itemSprites.Add(art, sprite);
        }
        return sprite;
    }

    internal readonly Canvas Canvas;
    internal Canvas OverlayCanvas { get; set; }
    internal int CellSize { get; }
    internal readonly Sprite Grid, Highlight, Fill, Border, Inside, UnknownItem;
    internal readonly Sprite ButtonNormal, ButtonHover, ButtonPressed;
    private readonly Func<TMP_FontAsset> currentFont;
    internal TMP_FontAsset Font => currentFont();
    internal readonly Color TextColor, ButtonTextColor;
    internal ShutterLayout Shutter;
    internal ConfirmationLayout ConfirmShutter;
    internal Action<int?> ShowWaiting;
    internal Func<int, string> WaitingHint;
    internal Action<string, bool> DrawNotification;
    internal Func<float> NotificationDuration;
    internal Action<Action> BindCounterTransfer { get; set; }
    internal Action<Action> BindPoster { get; set; }
    internal Action<bool, bool> ShowPoster { get; set; }
    internal Sprite[] TrashSprites { get; set; }
    internal Sprite[] DossierSprites { get; set; }
    internal string TrashLabel { get; set; }
    internal string DossierLabel { get; set; }
    internal Func<(bool CW, bool CCW, bool Flip, bool Reset)> ReadDragKeys;
    internal Func<bool> SecondaryPressed;
    internal float DragSnapSpeed { get; set; } = float.PositiveInfinity;
    internal float DragOpacity { get; set; } = .7f;
    internal Sprite BlockedCell;
    internal Color CellInk = Color.white, TooltipInk = Color.white;
    internal ShopPanelArtwork LinkTooltip, ConfirmationPanel;
    internal TradeTabletArtwork.Plate? ConfirmationShade;
    internal RectOffset LinkTooltipPadding;
    internal Sprite TooltipFill;
    internal Vector2 ItemTooltipOffset, DragTooltipOffset;
    internal Func<Vector2, Vector2> ControlTooltipPosition;
    internal float TooltipFontSize { get; set; } = 12;
    internal Func<int> CharacterWidth;
    internal Sprite HoverCell;
    internal Func<bool> SingleClickChoice;
    internal Sprite SelectionCell { get; set; }
    internal Sprite FixtureCell { get; set; }
    internal Vector2 InventoryWindowOffset;
    internal Presentation.WindowControlSkin ControlSkin { get; set; }
    internal MachinePanelSkin MachineSkin { get; set; }
    internal Sprite WindowFrame { get; set; }
    internal Sprite WindowIntake { get; set; }
    internal Sprite WindowClose { get; set; }
    internal Sprite WindowCloseHover { get; set; }
    internal Sprite WindowClosePressed { get; set; }
    internal Color WindowPanelColor { get; set; }
    internal Color WindowRuleColor { get; set; }
    internal Color WindowTitleColor { get; set; }
    internal Action<Action> BindPhone { get; set; }
    internal Action<Action> BindDoor { get; set; }

    internal ShopViewResources(Canvas canvas, int cellSize, Sprite grid, Sprite highlight, Sprite fill,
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
