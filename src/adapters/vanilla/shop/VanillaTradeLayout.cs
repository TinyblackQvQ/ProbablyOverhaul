using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaTradeLayout
{
    internal static TradeTabletArtwork Read(GameObject prefab)
    {
        if (prefab == null || !prefab.TryGetComponent<NegotiationTabletFrame>(out var f)) return null;
        // These are references on the serialized asset. No prefab or component is mounted.
        if (!f.panel || !f.content || !f.art || !f.frame || !f.section || !f.sectionHeaderPlate || !f.sectionHeader ||
            !f.infoHost || !f.separatorTop || !f.arrowsWatermark || !f.body || !f.scroll || !f.scroll.viewport ||
            !f.scrollbar || !f.scrollHandle || !f.scrollHandle.transform.parent || !f.separatorBottom || !f.footer ||
            !f.buttonHost || !f.clientName || !f.clientSubtitle || !f.confirmRoot || !f.confirmText || !f.confirmButtonHost ||
            !f.closeButton || !f.closeButton.image || !f.resizeButton || !f.resizeButton.image || !f.bargainButton || !f.bargainButton.image)
            return MissingArtwork();
        var rows = f.content.GetComponent<VerticalLayoutGroup>();
        var fitter = f.content.GetComponent<ContentSizeFitter>();
        var body = f.body.GetComponent<Image>();
        var overlay = f.confirmRoot.GetComponent<Image>();
        var regular = f.fontNotoRegular;
        var heading = f.fontLubrifont;
        var screen = f.panel.Find("Screen")?.GetComponent<Image>();
        var track = f.scrollbar.transform.Find("Track")?.GetComponent<Image>();
        var confirmationFrame = f.confirmRoot.transform.Find("Frame")?.GetComponent<Image>();
        if (!screen || !track || !confirmationFrame || !rows || !fitter || !body || !overlay) return MissingArtwork();
        return new TradeTabletArtwork {
            Shell = new(f.art), Screen = new(screen), Frame = new(f.frame), Section = new(f.section),
            Header = new(f.sectionHeaderPlate), SectionTitle = Caption(f.sectionHeader), Info = new(f.infoHost),
            Top = new(f.separatorTop), Watermark = new(f.arrowsWatermark), List = new(body),
            Viewport = new(f.scroll.viewport), Rows = new(f.content), Scrollbar = new((RectTransform)f.scrollbar.transform),
            Track = new(track), SlidingArea = new((RectTransform)f.scrollHandle.transform.parent), Handle = new(f.scrollHandle),
            Bottom = new(f.separatorBottom), Footer = new(f.footer), Buttons = new(f.buttonHost),
            Name = Caption(f.clientName), Subtitle = Caption(f.clientSubtitle), Close = new(f.closeButton),
            Resize = new(f.resizeButton), Bargain = new(f.bargainButton),
            Confirmation = new(overlay), ConfirmationFrame = new(confirmationFrame),
            ConfirmText = Caption(f.confirmText), ConfirmButtons = new(f.confirmButtonHost),
            Left = rows.padding.left, Right = rows.padding.right, TopPadding = rows.padding.top, BottomPadding = rows.padding.bottom,
            Spacing = rows.spacing, RowAlignment = rows.childAlignment, ControlWidth = rows.childControlWidth,
            ControlHeight = rows.childControlHeight, ExpandWidth = rows.childForceExpandWidth, ExpandHeight = rows.childForceExpandHeight,
            RowHeightFit = fitter.verticalFit, RowWidthFit = fitter.horizontalFit, ScrollDirection = f.scrollbar.direction,
            ScrollTransition = f.scrollbar.transition, ScrollColors = f.scrollbar.colors, ScrollSprites = f.scrollbar.spriteState,
            Movement = f.scroll.movementType, Inertia = f.scroll.inertia, Deceleration = f.scroll.decelerationRate,
            ScrollSensitivity = f.scroll.scrollSensitivity, Outline = f.frame2, Dots = f.dottedLine, InfoIcon = f.infoCream, TagPlate = f.tagRounded,
            PrevArrow = f.prevNormal, PrevArrowHover = f.prevHover, NextArrow = f.nextNormal, NextArrowHover = f.nextHover,
            Regular = () => Font(FontLoader.FontRole.Noto_Sans, regular), Heading = () => Font(FontLoader.FontRole.Lubrifont, heading),
            Currency = GeneralHelper.CreditIcon(), Ink = TabletStyle.INK, Paper = TabletStyle.SCREEN, Hover = TabletStyle.INK_HOVER,
            Red = TabletStyle.RED, Green = TabletStyle.GREEN, Separator = TabletStyle.ROW_SEPARATOR
        };
    }

    internal static TradeTabletArtwork.Caption Caption(TMP_Text source)
    {
        var fallback = source.font;
        if (!source.TryGetComponent<TMPLocalizer>(out var localizer))
            return new TradeTabletArtwork.Caption(source, () => fallback);
        var role = localizer.fontRole;
        return new TradeTabletArtwork.Caption(source, () => Font(role, fallback));
    }

    private static TradeTabletArtwork MissingArtwork()
    {
        Debug.LogWarning("ProbablyOverhaul: the trade tablet asset is missing required artwork or layout references.");
        return null;
    }

    private static TMP_FontAsset Font(FontLoader.FontRole role, TMP_FontAsset fallback) =>
        FontLoader.Instance?.GetFontByRole(role, LocalizationSettings.SelectedLocale) ?? fallback;
}
