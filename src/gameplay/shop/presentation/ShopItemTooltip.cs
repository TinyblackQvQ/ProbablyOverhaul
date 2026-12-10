using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Items;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class ShopItemTooltip
{
    private readonly ShopItemInfoRows rows = new();
    private readonly ShopItemInfoControls controls = new();
    private readonly RectTransform layer, panel, body;
    private readonly TextMeshProUGUI label;
    private readonly System.Collections.Generic.List<TextMeshProUGUI> columns = new();
    private int visibleColumns = 1, pages = 1, firstPage = 1;
    private Vector2 lastViewport;
    private bool invalidate = true;
    private readonly Image plate, border;
    private readonly ShopViewResources visuals;
    private readonly Canvas canvas;
    public float? MaxWidthOverride { get; set; }
    public float? FontSizeOverride { get; set; }
    public float? ScaleOverride { get; set; }
    public RectTransform Layer => layer;
    public RectTransform Panel => panel;
    public RectTransform Body => body;
    public TextMeshProUGUI Label => label;
    public Canvas Canvas => canvas;
    public ShopItemInfoRows Rows => rows;
    public ShopItemInfoControls Controls => controls;
    public ShopViewResources Visuals => visuals;
    public event System.Action Hidden;

    private readonly ItemPossession viewer;
    private readonly Shop.ShopSession shop;
    internal ShopItemTooltip(RectTransform layer, ShopViewResources visuals, ItemPossession viewer, Shop.ShopSession shop = null)
    {
        this.viewer = viewer;
        this.shop = shop;
        this.layer = layer;
        this.visuals = visuals;
        canvas = visuals.OverlayCanvas ?? visuals.Canvas;
        panel = WindowUI.Stretch(layer, "Hovered item information");
        panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f);
        panel.pivot = new Vector2(0, 1);
        plate = panel.gameObject.AddComponent<Image>();
        plate.sprite = visuals.TooltipFill ?? visuals.Fill;
        plate.type = Image.Type.Sliced;
        plate.color = Color.white;
        border = WindowUI.Stretch(panel, "Tooltip pixel border").gameObject.AddComponent<Image>();
        border.sprite = visuals.Inside;
        border.type = Image.Type.Sliced;
        border.fillCenter = false;
        border.raycastTarget = false;
        plate.raycastTarget = false;
        panel.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
        body = WindowUI.Stretch(panel, "Tooltip contents");
        body.offsetMin = new Vector2(8, 8);
        body.offsetMax = new Vector2(-8, -8);
        label = WindowUI.Label(body, visuals.Font, visuals.TooltipFontSize, TextAlignmentOptions.TopLeft);
        label.color = visuals.TooltipInk;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.raycastTarget = false;
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Page;
        panel.gameObject.SetActive(false);
    }

    public void Show(IGameItem item, ItemInfoView view, Vector2 point, bool unpaid = false, ItemInfo extra = default, int extraVersion = 0, float scrollDelta = 0f) =>
        ShowCore(item, view, point, visuals.ItemTooltipOffset, unpaid, extra, extraVersion, false, scrollDelta);

    public void ShowInfo(ItemInfo info, Vector2 point, Vector2 offset, int extraVersion = 0, float scrollDelta = 0f)
    {
        if (info.IsEmpty) { Hide(); return; }
        ShowCore(null, ItemInfoView.Details, point, offset, unpaid: false, info, extraVersion, false, scrollDelta);
    }

    public void ShowControlInfo(ItemInfo info, string plainHint, int extraVersion = 0, float scrollDelta = 0f)
    {
        if (info.IsEmpty) { Hide(); return; }
        if (plainHint != null) { ShowControlHint(plainHint); return; }
        ShowCore(null, ItemInfoView.Details, Vector2.zero, Vector2.zero, unpaid: false, info, extraVersion, placeControl: true, scrollDelta);
    }

    internal void Render(ShopTooltipRequest request)
    {
        if (request.Item == null && request.PlainHint != null && !request.FollowPointer)
        {
            ShowControlHint(request.PlainHint);
            return;
        }
        var info = request.Item == null && request.PlainHint != null
            ? new ItemInfo(new ItemInfoEntry(request.PlainHint)) : request.Extra;
        if (request.Item == null && info.IsEmpty) { Hide(); return; }
        ShowCore(request.Item, request.View, request.ScreenPoint, request.PointerOffset, request.Unpaid,
            info, request.ExtraVersion, !request.FollowPointer, request.ScrollDelta);
    }

    public float CurrentMaxWidth => Mathf.Max(8, MaxWidth(layer.rect) - 16);
    public float MeasureTextWidth(string text) => label.GetPreferredValues(text).x;

    internal static ItemInfoModifiers ReadModifiers(bool dragging)
    {
        var modifiers = dragging ? ItemInfoModifiers.Dragging : ItemInfoModifiers.None;
        if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) modifiers |= ItemInfoModifiers.Expand;
        if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) modifiers |= ItemInfoModifiers.Control;
        if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) modifiers |= ItemInfoModifiers.Alt;
        return modifiers;
    }

    private void ShowCore(IGameItem item, ItemInfoView view, Vector2 point, Vector2 offset, bool unpaid, ItemInfo extra, int extraVersion, bool placeControl = false, float scrollDelta = 0f)
    {
        var bounds = layer.rect;
        if (fixtureText != null) { fixtureText = null; invalidate = true; }
        float targetFontSize = FontSizeOverride ?? visuals.TooltipFontSize;
        if (!Mathf.Approximately(label.fontSize, targetFontSize)) { label.fontSize = targetFontSize; invalidate = true; }
        float targetScale = ScaleOverride ?? 1f;
        if (!Mathf.Approximately(panel.localScale.x, targetScale)) panel.localScale = Vector3.one * targetScale;
        float maxWidth = MaxWidth(bounds);
        bool rebind = invalidate || !ReferenceEquals(item, rows.SelectedItem) || view != rows.View || lastViewport != bounds.size;
        if (rows.Read(item, view, rebind, includeItemText: item != null, visuals: visuals, unpaid: unpaid,
            unscaledTime: Time.unscaledTime, viewer: viewer, extra: extra, extraVersion: extraVersion,
            shop: shop, maxWidth: Mathf.Max(8, maxWidth - 16), measureWidth: MeasureTextWidth,
            modifiers: ReadModifiers(item == null && !extra.IsEmpty), scrollDelta: scrollDelta))
        {
            panel.gameObject.SetActive(true);
            ResetColumns();
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, maxWidth);
            bool rich = controls.Apply(rows, label, rebind, visuals);
            float height;
            if (rich)
            {
                float preferredWidth = controls.MeasurePreferredWidth();
                if (preferredWidth > 0)
                    panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Clamp(preferredWidth + 16, 24, maxWidth));
                label.text = "";
                LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
                height = controls.MeasureHeight();
            }
            else
            {
                label.text = rows.FormatText();
                if (rebind) firstPage = 1;
                float width = Mathf.Clamp(label.GetPreferredValues(label.text).x + 16, 24, maxWidth);
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                height = label.GetPreferredValues(label.text, width - 16, Mathf.Infinity).y;
            }
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Clamp(height + 16, 26, bounds.height - 8));
            if (!rich)
            {
                float columnWidth = panel.sizeDelta.x;
                label.ForceMeshUpdate();
                pages = Mathf.Max(1, label.textInfo.pageCount);
                visibleColumns = Mathf.Clamp(Mathf.FloorToInt((bounds.width - 8) / columnWidth), 1, pages);
                if (visibleColumns > 1)
                {
                    panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, columnWidth * visibleColumns);
                    for (int i = 0; i < visibleColumns; i++)
                    {
                        TextMeshProUGUI column;
                        if (i == 0) column = label;
                        else
                        {
                            if (columns.Count < i)
                            {
                                var rect = WindowUI.Stretch(panel, "Tooltip column");
                                columns.Add(WindowUI.Label(rect, label.font, label.fontSize, label.alignment));
                            }
                            column = columns[i-1]; column.gameObject.SetActive(true);
                            column.font = label.font; column.fontSize = label.fontSize; column.color = label.color;
                            column.alignment = label.alignment; column.raycastTarget = false;
                            column.enableWordWrapping = true; column.overflowMode = TextOverflowModes.Page;
                            column.text = label.text;
                        }
                        var rectTransform = column.rectTransform;
                        rectTransform.anchorMin = Vector2.zero; rectTransform.anchorMax = Vector2.up;
                        rectTransform.offsetMin = new Vector2(i * columnWidth + 8, 8);
                        rectTransform.offsetMax = new Vector2((i+1) * columnWidth - 8,-8);
                    }
                }
                SetPage(firstPage);
            }
            lastViewport = bounds.size;
            invalidate = false;
        }
        if (placeControl)
            WindowPlacement.PlaceTooltip(panel, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, visuals.ControlTooltipPosition);
        else
            Position(point, bounds, offset);
    }

    // Measure in this canvas and font. Screen-pixel settings grow twice when the canvas itself is scaled.
    private float MaxWidth(Rect bounds) => MaxWidthOverride is { } forced && forced > 24f
        ? Mathf.Min(forced, bounds.width - 8f)
        : Mathf.Max(24, Mathf.Min(16 + 40 * label.GetPreferredValues("0").x, bounds.width * .5f));

    private string fixtureText;
    public void ShowHint(string text, Vector2 point, Vector2 offset)
    {
        LayoutHint(text, layer.rect);
        Position(point, layer.rect, offset);
    }

    public void ShowControlHint(string text)
    {
        LayoutHint(text, layer.rect);
        WindowPlacement.PlaceTooltip(panel, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
            visuals.ControlTooltipPosition);
    }

    public void LayoutHint(string text, Rect bounds)
    {
        if (invalidate || fixtureText != text || lastViewport != bounds.size)
        {
            rows.Read(null, rows.View);
            controls.Clear();
            ResetColumns();
            label.pageToDisplay = 1;
            label.text = fixtureText = text;
            var width = Mathf.Clamp(label.GetPreferredValues(text).x + 16, 24, MaxWidth(bounds));
            panel.sizeDelta = new Vector2(width, Mathf.Min(bounds.height, label.GetPreferredValues(text, width - 16, Mathf.Infinity).y + 16));
            panel.gameObject.SetActive(true);
            lastViewport = bounds.size;
            invalidate = false;
        }
    }

    public void Position(Vector2 point, Rect bounds, Vector2 offset)
    {
        var scale = panel.localScale;
        var size = new Vector2(panel.sizeDelta.x * Mathf.Abs(scale.x), panel.sizeDelta.y * Mathf.Abs(scale.y));
        var position = point + offset;
        if (position.x + size.x > bounds.xMax) position.x = point.x - offset.x - size.x;
        if (position.y - size.y < bounds.yMin) position.y += size.y + 2 * offset.y;
        position.x = Mathf.Clamp(position.x, bounds.xMin, bounds.xMax - size.x);
        position.y = Mathf.Clamp(position.y, bounds.yMin + size.y, bounds.yMax);
        if (panel.anchoredPosition != position) panel.anchoredPosition = position;
    }

    public void Scroll(float delta)
    {
        if (delta == 0 || !panel.gameObject.activeSelf) return;
        if (controls.Visible) controls.Scroll(delta);
        else SetPage(firstPage + (delta > 0 ? -visibleColumns : visibleColumns));
    }

    private void SetPage(int value)
    {
        firstPage = Mathf.Clamp(value, 1, Mathf.Max(1,pages-visibleColumns+1));
        label.pageToDisplay = firstPage;
        for (int i = 1; i < visibleColumns; i++) columns[i-1].pageToDisplay = firstPage+i;
    }

    private void ResetColumns()
    {
        for (int i = 1; i < visibleColumns; i++) columns[i-1].gameObject.SetActive(false);
        visibleColumns = pages = 1;
        var rect = label.rectTransform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(8,8); rect.offsetMax = new Vector2(-8,-8);
    }

    internal void Invalidate(TMP_FontAsset font) { label.font = font; rows.InvalidateLanguage(); invalidate = true; }

    public void Hide()
    {
        if (!panel.gameObject.activeSelf) return;
        panel.gameObject.SetActive(false);
        rows.Read(null, rows.View);
        controls.Clear();
        label.text = "";
        invalidate = true;
        Hidden?.Invoke();
    }
}
