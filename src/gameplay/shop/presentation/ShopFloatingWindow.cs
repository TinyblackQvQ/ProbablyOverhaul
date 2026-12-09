using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>A scene-owned window using the installed machinery sprites and Unity input events.</summary>
public class ShopFloatingWindow : Scenes.IWindow, Scenes.IWindowFocus, Presentation.IPositionedWindow
{
    private const int Padding = 8;
    private const int HeaderHeight = 20;
    private readonly TMP_Text titleText;
    private readonly RectTransform contentBody;
    private readonly bool sectionRow;
    private bool sizeForTitle;
    private Scenes.WindowHost host;
    private readonly Action closeOwner;
    private bool hiding;
    public RectTransform Root { get; }
    public Action<Vector2> Moved;
    public RectTransform Surface => Root;
    public RectTransform ContentSurface { get; }

    public ShopFloatingWindow(RectTransform layer, RectTransform content, ShopViewResources resources, string title, Action close, bool panelRow = false, bool fixedWindow = false)
    {
        closeOwner = close;
        contentBody = content; sectionRow = panelRow;
        int padding = panelRow ? 0 : Padding;
        int width = Mathf.RoundToInt(content.sizeDelta.x) + 2 * padding;
        int height = Mathf.RoundToInt(content.sizeDelta.y) + HeaderHeight + 1 + 2 * padding;
        Root = new GameObject("Shop window", typeof(RectTransform)).GetComponent<RectTransform>();
        Root.SetParent(layer, false);
        Place(Root, 0, 0, width, height);

        var backing = Graphic("Content input surface", 0, 0, width, height, null, Color.clear);
        backing.raycastTarget = true;
        backing.canvasRenderer.cullTransparentMesh = false;
        ContentSurface = backing.rectTransform;
        ContentSurface.anchorMin = Vector2.zero;
        ContentSurface.anchorMax = Vector2.one;
        ContentSurface.offsetMin = Vector2.zero;
        ContentSurface.offsetMax = new Vector2(0, -HeaderHeight);
        var header = Graphic("Window header", 0, 0, width, HeaderHeight, resources.WindowFrame, Color.white, sliced: true);
        header.raycastTarget = true;
        if (!fixedWindow) header.gameObject.AddComponent<ShopWindowDrag>().Initialize(Root, (RectTransform)layer.parent, () => host?.Focus(this), position => Moved?.Invoke(position));
        Graphic("Window rule backing", 0, HeaderHeight, width, 1, null, resources.WindowPanelColor);
        Graphic("Window rule", 4, HeaderHeight, width - 8, 1, null, resources.WindowRuleColor);
        Graphic("Window backing", 0, HeaderHeight + 1, width, height - HeaderHeight - 1, null, resources.WindowPanelColor);
        if (!panelRow)
        {
            Graphic("Window frame", 0, HeaderHeight + 1, width, height - HeaderHeight - 1, resources.WindowFrame, Color.white, sliced: true);
            Graphic("Window intake", 4, HeaderHeight + 5, width - 8, height - HeaderHeight - 9, resources.WindowIntake, Color.white, sliced: true);
        }

        content.SetParent(Root, false);
        Place(content, padding, HeaderHeight + 1 + padding, width - 2 * padding, height - HeaderHeight - 1 - 2 * padding);

        var titleSlot = Presentation.WindowUI.Box(Root, "Window title", 0, 0, 0, 0);
        titleText = Presentation.WindowUI.Label(titleSlot, resources.Font, 10, TextAlignmentOptions.Center);
        titleText.fontStyle = FontStyles.UpperCase;
        titleText.color = resources.WindowTitleColor;
        titleText.verticalAlignment = VerticalAlignmentOptions.Middle;
        titleText.enableWordWrapping = false;
        titleText.overflowMode = TextOverflowModes.Ellipsis;
        titleText.raycastTarget = false;
        SetTitle(title);

        var closeImage = Graphic("Window close", width - 18, 2, 16, 16, resources.WindowClose, Color.white);
        closeImage.raycastTarget = true;
        closeImage.gameObject.SetActive(!fixedWindow);
        var closeButton = closeImage.gameObject.AddComponent<Button>();
        closeButton.targetGraphic = closeImage;
        closeButton.transition = Selectable.Transition.SpriteSwap;
        closeButton.spriteState = new SpriteState
        {
            highlightedSprite = resources.WindowCloseHover,
            selectedSprite = resources.WindowCloseHover,
            pressedSprite = resources.WindowClosePressed
        };
        if (close != null) closeButton.onClick.AddListener(() => close());
        closeButton.gameObject.AddComponent<MenuCancel>().Callback = () => { if (!Input.GetKeyDown(KeyCode.Escape)) host?.CloseTop(); };
        if (panelRow)
        {
            // The row grows when an output tray unlocks columns or a socket changes size.
            foreach (string part in new[] { "Window header", "Window rule backing", "Window rule" })
                SpanWidth((RectTransform)Root.Find(part), part == "Window rule" ? 4 : 0);
            closeImage.rectTransform.anchorMin = closeImage.rectTransform.anchorMax = Vector2.one;
            closeImage.rectTransform.anchoredPosition = new Vector2(-18,-2);
        }
        Root.gameObject.SetActive(false);
    }

    private RectTransform toolbar;
    internal RectTransform CreateToolbar()
    {
        if (toolbar!=null) return toolbar;
        toolbar=Presentation.WindowUI.Box(Root,"Inventory toolbar",2,1,0,HeaderHeight-2);
        return toolbar;
    }

    internal void FitToolbar()
    {
        if (toolbar == null) return;
        float width = 0;
        foreach (RectTransform control in toolbar)
        {
            control.anchoredPosition = new Vector2(width,-Mathf.Max(0,(toolbar.sizeDelta.y-control.sizeDelta.y)/2));
            width += control.sizeDelta.x;
        }
        toolbar.sizeDelta = new Vector2(width,toolbar.sizeDelta.y);
        if (sectionRow) FitPanelRow(contentBody.sizeDelta);
        else FitContent(contentBody,contentBody.sizeDelta,sizeForTitle);
    }

    private int HeaderMinimum => toolbar == null ? 0 : Mathf.CeilToInt(toolbar.sizeDelta.x +
        Mathf.Min(64,titleText.preferredWidth)) + 26;

    private static void SpanWidth(RectTransform rect, int inset)
    {
        rect.anchorMin = Vector2.up;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = new Vector2(-2 * inset,rect.sizeDelta.y);
        rect.anchoredPosition = new Vector2(inset,rect.anchoredPosition.y);
    }

    internal void FitPanelRow(Vector2 size)
    {
        int width = Mathf.Max(HeaderMinimum, Mathf.CeilToInt(size.x));
        int height = Mathf.CeilToInt(size.y) + HeaderHeight + 1;
        Root.sizeDelta = new Vector2(width, height);
        Place((RectTransform)Root.Find("Window backing"), 0, HeaderHeight + 1, width, height - HeaderHeight - 1);
        SetTitle(titleText.text);
    }

    internal void FitContent(RectTransform body, Vector2 size, bool fitTitle = true)
    {
        sizeForTitle = fitTitle;
        int width = Math.Max(HeaderMinimum,Mathf.CeilToInt(size.x) + Padding * 2);
        if (fitTitle) width = Math.Max(width, Mathf.CeilToInt(titleText.preferredWidth) + 26);
        int height = Mathf.CeilToInt(size.y) + HeaderHeight + 1 + Padding * 2;
        if (Root.sizeDelta == new Vector2(width, height) && body.sizeDelta == size) { SetTitle(titleText.text); return; }
        Root.sizeDelta = new Vector2(width, height);
        Place(body, (width - size.x) / 2, HeaderHeight + 1 + Padding, size.x, size.y);
        Place((RectTransform)Root.Find("Window header"), 0, 0, width, HeaderHeight);
        Place((RectTransform)Root.Find("Window rule backing"), 0, HeaderHeight, width, 1);
        Place((RectTransform)Root.Find("Window rule"), 4, HeaderHeight, width - 8, 1);
        Place((RectTransform)Root.Find("Window backing"), 0, HeaderHeight + 1, width, height - HeaderHeight - 1);
        if (!sectionRow)
        {
            Place((RectTransform)Root.Find("Window frame"), 0, HeaderHeight + 1, width, height - HeaderHeight - 1);
            Place((RectTransform)Root.Find("Window intake"), 4, HeaderHeight + 5, width - 8, height - HeaderHeight - 9);
        }
        Place((RectTransform)Root.Find("Window close"), width - 18, 2, 16, 16);
        SetTitle(titleText.text);
    }

    internal void SetTitle(string title)
    {
        titleText.text = title;
        int width = (int)Root.sizeDelta.x;
        int left = toolbar == null ? 4 : Mathf.CeilToInt(toolbar.sizeDelta.x) + 6;
        int centeredInset = Math.Max(20, left);
        bool fitsCentered = titleText.preferredWidth <= width - 2 * centeredInset;
        titleText.horizontalAlignment = fitsCentered ? HorizontalAlignmentOptions.Center : HorizontalAlignmentOptions.Left;
        int start = fitsCentered ? centeredInset : left;
        int end = fitsCentered ? centeredInset : 20;
        Place(titleText.rectTransform, start, 0, Math.Max(0, width - start - end), HeaderHeight);
    }

    public void Mount(Scenes.WindowHost owner)
    {
        host = owner;
        WindowInput.Bind(Root, this);
        Root.gameObject.SetActive(true);
        BringToFront();
    }
    public void BringToFront() { Root.parent.SetAsLastSibling(); Root.SetAsLastSibling(); }
    public void Unmount()
    {
        host = null;
        try { if (!hiding) closeOwner?.Invoke(); }
        finally { if (Root != null) Root.gameObject.SetActive(false); }
    }
    internal void Hide()
    {
        hiding = true;
        try { host?.Close(this); }
        finally { hiding = false; if (Root != null) Root.gameObject.SetActive(false); }
    }

    internal static Vector2 ClampPosition(Vector2 position, Vector2 size, Vector2 viewport, float margin = 0)
    {
        float maxX = Mathf.Max(margin, viewport.x - size.x - margin);
        float minY = Mathf.Min(-margin, size.y + margin - viewport.y);
        return new Vector2(Mathf.Clamp(position.x, margin, maxX), Mathf.Clamp(position.y, minY, -margin));
    }

    private Image Graphic(string name, int x, int y, int width, int height, Sprite sprite, Color color, bool sliced = false)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(Root, false);
        Place(image.rectTransform, x, y, width, height);
        image.sprite = sprite;
        image.color = color;
        image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        image.raycastTarget = false;
        return image;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }
}

internal sealed class ShopWindowDrag : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler
{
    private RectTransform window, viewport;
    private Vector2 offset;
    internal void Initialize(RectTransform window, RectTransform viewport, Action focus, Action<Vector2> moved)
    { this.window = window; this.viewport = viewport; this.focus = focus; this.moved = moved; }
    private Action focus;
    private Action<Vector2> moved;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) focus();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.pressPosition, eventData.pressEventCamera, out var position);
        offset = window.anchoredPosition - position;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.position, eventData.pressEventCamera, out var position))
        {
            window.anchoredPosition = ShopFloatingWindow.ClampPosition(position + offset, window.sizeDelta, viewport.rect.size);
            moved(window.anchoredPosition);
        }
    }
}
