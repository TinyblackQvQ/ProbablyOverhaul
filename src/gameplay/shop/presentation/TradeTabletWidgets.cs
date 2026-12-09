using ProbablyOverhaul.Presentation;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class TradeTabletWidgets
{
    internal RectTransform Root, content, infoHost, footer, buttonHost, confirmButtonHost, body;
    internal Button closeButton, resizeButton, bargainButton;
    internal TMP_Text confirmText, clientName, clientSubtitle, sectionHeader;
    internal GameObject confirmRoot;
    internal Image separatorTop, arrowsWatermark;
    internal ScrollRect scroll;
    internal Sprite frame2, dottedLine, infoCream, tagPlate, prevNormal, prevHover, nextNormal, nextHover;
    internal TMP_FontAsset Regular, Heading;
    internal string Currency { get; set; }
    internal Color Ink, Paper, Hover, Red, Green, Separator;
    internal string Credits(long value) => value + Currency;
    private Button previousPage, nextPage;

    internal void BindStockPages(Action<int> turn)
    {
        clientSubtitle.alignment = TextAlignmentOptions.Center;
        clientSubtitle.raycastTarget = false;
        var subtitle = clientSubtitle.rectTransform;
        var name = clientName.rectTransform;
        var section = (RectTransform)sectionHeader.transform.parent;
        float nameBottom = name.anchoredPosition.y - name.pivot.y * name.rect.height;
        float sectionTop = section.anchoredPosition.y + (1 - section.pivot.y) * section.rect.height;
        subtitle.anchoredPosition = new Vector2(subtitle.anchoredPosition.x,
            (nameBottom + sectionTop) * .5f + (subtitle.pivot.y - .5f) * subtitle.rect.height);
        previousPage = Arrow(-1, "◀");
        nextPage = Arrow(1, "▶");
        Button Arrow(int delta, string glyph)
        {
            var root = Rect(clientSubtitle.rectTransform, "Stock " + glyph, 0, 0, 28, 26);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, .5f);
            var hit = WindowUI.Image(root, null, Color.clear);
            hit.raycastTarget = true;
            var face = ImageAt(root, "Paper", 3, 5, 22, 16, Paper);
            ImageAt(face.rectTransform, "Frame", 0, 0, 22, 16, Ink, frame2);
            Text(face.rectTransform, glyph, 0, 0, 22, 16, 11, Ink, TextAlignmentOptions.Center);
            var button = WindowUI.Button(root, face, () => turn(delta));
            var colors = button.colors;
            colors.highlightedColor = colors.pressedColor = Hover;
            colors.fadeDuration = 0;
            button.colors = colors;
            return button;
        }
    }

    internal void ShowStockPages(int page, int count, bool trading)
    {
        clientSubtitle.gameObject.SetActive(trading && count > 1);
        if (!trading || count <= 1) return;
        clientSubtitle.text = page + " / " + count;
        float x = clientSubtitle.preferredWidth / 2 + 16;
        ((RectTransform)previousPage.transform).anchoredPosition = new Vector2(-x, 0);
        ((RectTransform)nextPage.transform).anchoredPosition = new Vector2(x, 0);
        previousPage.interactable = page > 1;
        nextPage.interactable = page < count;
    }

    internal static void Place(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(w, h);
    }
    private static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        return WindowUI.Box(parent, name, x, y, w, h);
    }
    private static Image ImageAt(RectTransform parent, string name, float x, float y, float w, float h, Color color, Sprite sprite = null)
    {
        return WindowUI.Image(Rect(parent, name, x, y, w, h), sprite, color);
    }
    private TMP_Text Text(RectTransform parent, string value, float x, float y, float w, float h, float size, Color ink,
        TextAlignmentOptions align, bool heading = false)
    {
        var label = WindowUI.Label(Rect(parent, "Label", x, y, w, h), heading ? Heading : Regular, size, align);
        label.text = value; label.color = ink;
        label.fontSize = label.fontSizeMax = size; label.fontSizeMin = heading ? 12 : 10;
        label.enableAutoSizing = true; label.enableWordWrapping = false; label.raycastTarget = false;
        return label;
    }
    private RectTransform Row(string name, float h)
    {
        var row = Rect(content, name, 0, 0, 502, h);
        var layout = row.gameObject.AddComponent<LayoutElement>(); layout.preferredHeight = layout.minHeight = h; return row;
    }
    internal void Header(string caption)
    {
        var row = Row("Wholesale offer", 38);
        ImageAt(row, "Plate", 0, 0, 502, 38, Ink);
        var label = Text(row, caption, 0, 0, 502, 38, 16, Paper, TextAlignmentOptions.Center);
        if (infoCream != null)
        {
            label.rectTransform.anchoredPosition = new Vector2(-9, 0);
            ImageAt(row, "Info", (502 + label.preferredWidth) / 2 - 5, 12, 14, 14, Color.white, infoCream).type = Image.Type.Simple;
        }
    }
    internal TabletSelection AddRow(string name, string price, bool refused, Action click)
    {
        var row = Row("Item", 30);
        var hit = WindowUI.Image(row, null, Color.clear); hit.raycastTarget = true;
        var visual = Rect(row, "Visuals", 0, 0, 502, 30);
        if (refused) visual.gameObject.AddComponent<CanvasGroup>().alpha = .3f;
        Text(visual, name, 12, 0, 360, 28, 18, Ink, TextAlignmentOptions.MidlineLeft);
        Text(visual, price, 368, 0, 130, 28, refused ? 16 : 20, Ink, TextAlignmentOptions.MidlineRight);
        ImageAt(visual, "Rule", 0, 28, 502, 2, Separator);
        var outline = Rect(row, "Selection", 0, 0, 502, 28);
        ImageAt(outline, "Frame", 0, 0, 502, 28, Ink, frame2);
        ImageAt(outline, "Bar", 0, 0, 8, 28, Ink); outline.gameObject.SetActive(false);
        var select = row.gameObject.AddComponent<TabletSelection>();
        select.Frame = outline.gameObject; select.Click = click; return select;
    }
    internal void Detail(string name,string amount)
    {
        var row = Row("Price detail",22);
        Text(row,name,24,0,340,22,15,Ink,TextAlignmentOptions.MidlineLeft);
        Text(row,amount,364,0,128,22,15,Ink,TextAlignmentOptions.MidlineRight);
    }
    internal void TextRow(string text)
    {
        var row = Row("TextRow", 30);
        Text(row, text, 4, 0, 494, 28, 18, Ink, TextAlignmentOptions.MidlineLeft);
        ImageAt(row, "Rule", 0, 28, 502, 2, Separator);
    }
    internal float InfoLine(float top, string caption, string value)
    {
        infoHost.gameObject.SetActive(true);
        if (!string.IsNullOrEmpty(caption))
            Text(infoHost, caption, 24, top, 102, 23, 16, Ink, TextAlignmentOptions.MidlineLeft);
        float x = string.IsNullOrEmpty(caption) ? 24 : 138;
        Text(infoHost, value, x, top, 506 - x, 23, 18, Ink, TextAlignmentOptions.MidlineLeft);
        return 23;
    }
    internal void OfferSelector(string caption, Action previous, Action next)
    {
        var row = Rect(footer, "Selector", 12, 21, 506, 28);
        SelectorArrow(row, "Prev", 16, prevNormal, prevHover, "◀", previous);
        SelectorArrow(row, "Next", 462, nextNormal, nextHover, "▶", next);
        Text(row, caption, 44, 0, 418, 28, 18, Ink, TextAlignmentOptions.Center);
    }
    private void SelectorArrow(RectTransform parent, string name, float x, Sprite normal, Sprite hover, string glyph, Action onClick)
    {
        var root = Rect(parent, name, x, 0, 28, 28);
        if (normal != null)
        {
            var image = WindowUI.Image(root, normal, Color.white);
            image.raycastTarget = true;
            var button = WindowUI.Button(root, image, onClick);
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (hover != null)
            {
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState
                {
                    highlightedSprite = hover,
                    pressedSprite = hover,
                    selectedSprite = normal,
                    disabledSprite = normal
                };
            }
            return;
        }
        WindowUI.ReceivePointer(root);
        var face = ImageAt(root, "Paper", 3, 5, 22, 18, Paper);
        ImageAt(face.rectTransform, "Frame", 0, 0, 22, 18, Ink, frame2);
        Text(face.rectTransform, glyph, 0, 0, 22, 18, 12, Ink, TextAlignmentOptions.Center);
        var fallback = WindowUI.Button(root, face, onClick);
        fallback.navigation = new Navigation { mode = Navigation.Mode.None };
        var colors = fallback.colors;
        colors.highlightedColor = colors.pressedColor = Hover;
        colors.fadeDuration = 0;
        fallback.colors = colors;
    }
    internal void ServiceRow(string name, string price, bool selected, Action toggle)
    {
        var row = Row("Service", 30);
        var hit = WindowUI.Image(row, null, Color.clear);
        hit.raycastTarget = true;
        ImageAt(row, "Checkbox", 4, 4, 20, 20, Ink, frame2);
        if (selected) ImageAt(row, "Checked", 10, 10, 8, 8, Ink);
        Text(row, name, 32, 0, 335, 28, 18, Ink, TextAlignmentOptions.MidlineLeft);
        Text(row, price, 368, 0, 130, 28, 20, Ink, TextAlignmentOptions.MidlineRight);
        ImageAt(row, "Rule", 0, 28, 502, 2, Separator);
        if (toggle!=null) WindowUI.Button(row,hit,toggle);
    }
    internal void Footer(float y, string label, string value, Color? color = null)
    {
        var row = Rect(footer, "Total", 12, y, 506, 35);
        Text(row, label, 0, 0, 260, 33, 20, color ?? Ink, TextAlignmentOptions.MidlineLeft);
        Text(row, value, 206, 0, 300, 33, 24, color ?? Ink, TextAlignmentOptions.MidlineRight);
        ImageAt(row, "Dots", 2, 33, 502, 2, Ink, dottedLine).type = Image.Type.Tiled;
    }
    internal void ActionButton(RectTransform parent, float x, string label, Action action, bool enabled = true, float width = 256)
    {
        var row = Rect(parent, "Action", x, 0, width, 42);
        var background = WindowUI.Image(row, null, Ink); background.raycastTarget = true;
        ImageAt(row, "Outer", 0, 0, width, 42, Paper, frame2);
        ImageAt(row, "Inner", 4, 4, width - 8, 34, Paper, frame2);
        var face = ImageAt(row, "Face", 6, 6, width - 12, 30, Color.white);
        Text(row, label, 4, 4, width - 8, 34, 22, Paper, TextAlignmentOptions.Center, true);
        var button = WindowUI.Button(row,face,action);
        var colors = button.colors; colors.normalColor = colors.disabledColor = Ink;
        colors.highlightedColor = colors.pressedColor = Hover; colors.fadeDuration = 0; button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None }; button.interactable = enabled;
        row.gameObject.AddComponent<CanvasGroup>().alpha = enabled ? 1 : .3f;
    }
    internal float InfoRow(float top, string caption, System.Collections.Generic.IReadOnlyList<(string Text, Color Background, Color Ink)> tags)
    {
        infoHost.gameObject.SetActive(true);
        Text(infoHost, caption, 24, top, 102, 23, 16, Ink, TextAlignmentOptions.MidlineLeft);
        float x = 0, y = 0;
        foreach (var tag in tags)
        {
            var plate = ImageAt(infoHost, "Tag", 0, 0, 10, 23, tag.Background, tagPlate);
            var label = Text(plate.rectTransform, tag.Text, 4, 0, 360, 23, 16, tag.Ink, TextAlignmentOptions.MidlineLeft);
            label.enableAutoSizing = false;
            float width = Mathf.Min(368, Mathf.Ceil(label.GetPreferredValues(tag.Text, Mathf.Infinity, Mathf.Infinity).x) + 8);
            if (x > 0 && x + width > 368) { x = 0; y += 27; }
            Place(plate.rectTransform, 138+x, top+y, width, 23);
            Place(label.rectTransform, 4, 0, width-8, 23);
            x += width + 8;
        }
        return y + 23;
    }
    internal void Layout(bool separator, float infoHeight = 0)
    {
        float y = 54;
        infoHost.gameObject.SetActive(infoHeight > 0);
        if (infoHeight > 0) { Place(infoHost, 0, y, 530, infoHeight); y += infoHeight + 16; }
        separatorTop.gameObject.SetActive(separator);
        if (separator) { Place(separatorTop.rectTransform, 0, y, 530, 2); y += 18; }
        y = Mathf.Min(y, 432);
        Place(body, 0, y, 530, 432 - y);
        if (arrowsWatermark != null) Place(arrowsWatermark.rectTransform, 168, y + (432 - y - 259) / 2, 194, 259);
    }
    internal void BindDrag(Action focus)
    {
        Root.gameObject.AddComponent<ShopPaperDrag>().Focus = focus;
        // The viewport receives paper drags; its parent handles scroll-wheel input.
        var viewport = scroll.viewport;
        WindowUI.Image(viewport, null, Color.clear).raycastTarget = true;
        var drag = viewport.gameObject.AddComponent<ShopPaperDrag>();
        drag.Target = Root;
        drag.Focus = focus;
    }
    internal static void Clear(Transform area)
    { foreach (Transform child in area) { child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); } }
}

internal sealed class TabletSelection : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    internal GameObject Frame;
    internal Action Click;
    private bool selected, hovered;
    internal void Select(bool on) { selected = on; Frame.SetActive(selected || hovered); }
    public void OnPointerEnter(PointerEventData e) { hovered = true; Frame.SetActive(true); }
    public void OnPointerExit(PointerEventData e) { hovered = false; Frame.SetActive(selected); }
    public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Click(); }
}
