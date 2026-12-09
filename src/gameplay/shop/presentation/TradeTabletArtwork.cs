using System;
using ProbablyOverhaul.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

// The registered window owns its controls. The skin contains only size, paint, font and layout data.
public class TradeTabletArtwork
{
    public readonly struct Bounds
    {
        public readonly Vector2 Min, Max, Pivot, Position, Size;
        public Bounds(float left, float top, float width, float height)
        {
            Min = Max = Pivot = new Vector2(0, 1);
            Position = new Vector2(left, -top); Size = new Vector2(width, height);
        }
        public Bounds(RectTransform source)
        {
            Min = source.anchorMin; Max = source.anchorMax; Pivot = source.pivot;
            Position = source.anchoredPosition; Size = source.sizeDelta;
        }
        public RectTransform Create(RectTransform parent, string name)
        {
            var rect = WindowUI.Box(parent, name, 0, 0, Size.x, Size.y);
            rect.anchorMin = Min; rect.anchorMax = Max; rect.pivot = Pivot;
            rect.sizeDelta = Size; rect.anchoredPosition = Position;
            return rect;
        }
    }
    public readonly struct Plate
    {
        public readonly Bounds Bounds;
        private readonly Color color;
        private readonly Sprite sprite;
        private readonly Image.Type mode;
        private readonly bool center, aspect, clockwise;
        private readonly Image.FillMethod fillMethod;
        private readonly int fillOrigin;
        private readonly float fillAmount;
        private readonly float pixelScale;
        public Plate(Image source)
        {
            Bounds = new Bounds(source.rectTransform); color = source.color; sprite = source.sprite;
            mode = source.type; center = source.fillCenter; aspect = source.preserveAspect;
            pixelScale = source.pixelsPerUnitMultiplier;
            fillMethod = source.fillMethod; fillOrigin = source.fillOrigin;
            clockwise = source.fillClockwise; fillAmount = source.fillAmount;
        }
        public Image Build(RectTransform parent, string name)
        {
            var image = WindowUI.Image(Bounds.Create(parent, name), sprite, color);
            image.type = mode; image.fillCenter = center; image.preserveAspect = aspect;
            image.pixelsPerUnitMultiplier = pixelScale;
            if (mode == Image.Type.Filled)
            {
                image.fillMethod = fillMethod; image.fillOrigin = fillOrigin;
                image.fillClockwise = clockwise; image.fillAmount = fillAmount;
            }
            return image;
        }
    }
    public readonly struct Caption
    {
        private readonly Bounds bounds;
        private readonly float size, min, max;
        private readonly bool autoSize, wrap;
        private readonly Color color;
        private readonly TextAlignmentOptions align;
        private readonly FontStyles style;
        private readonly Vector4 margin;
        private readonly Func<TMP_FontAsset> font;
        private readonly TMP_SpriteAsset sprites;
        private readonly TextOverflowModes overflow;
        private readonly bool richText;
        public Caption(TMP_Text source, Func<TMP_FontAsset> font)
        {
            this.font = font; sprites = source.spriteAsset; overflow = source.overflowMode; richText = source.richText;
            bounds = new Bounds(source.rectTransform); size = source.fontSize; min = source.fontSizeMin; max = source.fontSizeMax;
            autoSize = source.enableAutoSizing; wrap = source.enableWordWrapping; color = source.color;
            align = source.alignment; style = source.fontStyle; margin = source.margin;
        }
        public TMP_Text Build(RectTransform parent, string name)
        {
            var label = WindowUI.Label(bounds.Create(parent, name), font(), size, align);
            label.spriteAsset = sprites; label.overflowMode = overflow; label.richText = richText;
            label.color = color; label.fontStyle = style; label.margin = margin;
            label.enableAutoSizing = autoSize; label.fontSizeMin = min; label.fontSizeMax = max;
            label.enableWordWrapping = wrap;
            return label;
        }
        public void RefreshFont(TMP_Text label) => label.font = font();
    }
    public readonly struct Control
    {
        private readonly Plate face;
        private readonly ColorBlock colors;
        private readonly SpriteState states;
        private readonly Selectable.Transition transition;
        public Control(Button source)
        {
            face = new Plate(source.image); colors = source.colors; states = source.spriteState; transition = source.transition;
        }
        public Button Build(RectTransform parent, string name)
        {
            var image = face.Build(parent,name);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image; button.transition = transition; button.colors = colors; button.spriteState = states;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }
    }
    public Plate Shell, Screen, Frame, Header, Top, Bottom, Watermark, List, Track, Handle, Confirmation, ConfirmationFrame;
    public Bounds Section, Info, Footer, Buttons, Viewport, Rows, Scrollbar, SlidingArea, ConfirmButtons;
    public Caption Name, Subtitle, SectionTitle, ConfirmText;
    public Control Close, Resize, Bargain;
    public int Left { get; set; }
    public int Right { get; set; }
    public int TopPadding { get; set; }
    public int BottomPadding { get; set; }
    public float Spacing { get; set; }
    public float ScrollSensitivity { get; set; }
    public float Deceleration { get; set; }
    public bool Inertia { get; set; }
    public ContentSizeFitter.FitMode RowHeightFit, RowWidthFit;
    public UnityEngine.UI.Scrollbar.Direction ScrollDirection;
    public Selectable.Transition ScrollTransition;
    public ColorBlock ScrollColors;
    public SpriteState ScrollSprites;
    public ScrollRect.MovementType Movement;
    public TextAnchor RowAlignment;
    public bool ControlHeight { get; set; }
    public bool ControlWidth { get; set; }
    public bool ExpandHeight { get; set; }
    public bool ExpandWidth { get; set; }
    public Sprite Outline, Dots, InfoIcon, TagPlate, PrevArrow, PrevArrowHover, NextArrow, NextArrowHover;
    public Func<TMP_FontAsset> Regular, Heading;
    public Color Ink, Paper, Hover, Red, Green, Separator;
    public string Currency { get; set; }

    public TradeTabletWidgets Build(RectTransform parent)
    {
        var shell = Shell.Build(parent, "Trade tablet");
        shell.raycastTarget = true;
        var root = shell.rectTransform;
        try
        {
            var widgets = new TradeTabletWidgets {
                Root = root, frame2 = Outline, dottedLine = Dots, infoCream = InfoIcon, tagPlate = TagPlate,
                prevNormal = PrevArrow, prevHover = PrevArrowHover, nextNormal = NextArrow, nextHover = NextArrowHover,
                Currency = Currency,
                Regular = Regular(), Heading = Heading(), Ink = Ink, Paper = Paper, Hover = Hover, Red = Red, Green = Green, Separator = Separator
            };
            Screen.Build(root, "Screen");
            var section = Section.Create(root, "Section");
            Header.Build(section, "Header plate");
            widgets.sectionHeader = SectionTitle.Build(section, "Section title");
            widgets.infoHost = Info.Create(section, "Info");
            widgets.separatorTop = Top.Build(section, "Top rule");
            widgets.arrowsWatermark = Watermark.Build(section, "Watermark");
            BuildList(widgets, section);
            Bottom.Build(section, "Bottom rule");
            widgets.footer = Footer.Create(section, "Footer");
            Frame.Build(root, "Frame");
            widgets.buttonHost = Buttons.Create(root, "Actions");
            widgets.clientName = Name.Build(root, "Customer");
            widgets.clientSubtitle = Subtitle.Build(root, "Subtitle");
            widgets.resizeButton = Resize.Build(root, "Resize");
            widgets.bargainButton = Bargain.Build(root, "Bargain");
            widgets.closeButton = Close.Build(root, "Close");
            var overlay = Confirmation.Build(root, "Confirm");
            overlay.raycastTarget = true;
            ConfirmationFrame.Build(overlay.rectTransform, "Frame");
            widgets.confirmText = ConfirmText.Build(overlay.rectTransform, "Message");
            widgets.confirmButtonHost = ConfirmButtons.Create(overlay.rectTransform, "Confirm actions");
            widgets.confirmRoot = overlay.gameObject;
            widgets.confirmRoot.SetActive(false);
            return widgets;
        }
        catch { UnityEngine.Object.Destroy(root.gameObject); throw; }
    }

    private void BuildList(TradeTabletWidgets widgets, RectTransform section)
    {
        widgets.body = List.Build(section, "Trade list").rectTransform;
        var viewport = Viewport.Create(widgets.body,"Viewport");
        viewport.gameObject.AddComponent<RectMask2D>();
        var rows = widgets.content = Rows.Create(viewport, "Rows");
        var layout = rows.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(Left,Right,TopPadding,BottomPadding);
        layout.spacing = Spacing; layout.childAlignment = RowAlignment;
        layout.childControlHeight = ControlHeight; layout.childControlWidth = ControlWidth;
        layout.childForceExpandHeight = ExpandHeight; layout.childForceExpandWidth = ExpandWidth;
        var fitter = rows.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = RowHeightFit; fitter.horizontalFit = RowWidthFit;
        var bar = Scrollbar.Create(widgets.body, "Scrollbar").gameObject.AddComponent<Scrollbar>();
        Track.Build((RectTransform)bar.transform, "Track");
        var slider = SlidingArea.Create((RectTransform)bar.transform, "Sliding area");
        var thumb = Handle.Build(slider, "Handle");
        thumb.raycastTarget = true; bar.targetGraphic = thumb; bar.handleRect = thumb.rectTransform;
        bar.direction = ScrollDirection; bar.colors = ScrollColors; bar.transition = ScrollTransition; bar.spriteState = ScrollSprites;
        var scroll = widgets.scroll = widgets.body.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false; scroll.viewport = viewport; scroll.content = rows;
        scroll.verticalScrollbar = bar; scroll.scrollSensitivity = ScrollSensitivity;
        scroll.movementType = Movement; scroll.inertia = Inertia; scroll.decelerationRate = Deceleration;
    }
}
