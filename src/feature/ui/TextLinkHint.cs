using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyOverhaul.Presentation;

/// <summary>Bind hover text to links inside an existing TMP label. Each mounted hint belongs to its window.</summary>
public sealed class TextLinkHint : MonoBehaviour, IPointerMoveHandler, IPointerEnterHandler, IPointerExitHandler
{
    private TMP_Text source;
    private RectTransform window;
    private Func<string, string> resolve;
    private Func<string, RectTransform> build;
    private Func<Vector2, Vector2> positionForSize;
    private Canvas popupCanvas;
    private RectTransform popup;
    private int current = -1;

    public static void Bind(TMP_Text label, RectTransform window, Func<string, string> resolve)
        => Bind(label,window,resolve,null);

    public static void Bind(TMP_Text label, RectTransform viewport, Func<string,string> resolve, Func<string,RectTransform> build,
        Func<Vector2,Vector2> positionForSize = null)
    {
        var hint = label.GetComponent<TextLinkHint>() ?? label.gameObject.AddComponent<TextLinkHint>();
        hint.Hide();
        hint.source = label;
        hint.window = viewport;
        hint.build = build;
        hint.positionForSize = positionForSize;
        hint.resolve = resolve;
        label.raycastTarget = true;
    }
    public void OnPointerEnter(PointerEventData e) => OnPointerMove(e);
    public void OnPointerMove(PointerEventData e)
    {
        var canvas = source.canvas.rootCanvas;
        if (window == null) window = (RectTransform)canvas.transform;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        int index = TMP_TextUtilities.FindIntersectingLink(source, e.position, camera);
        if (index != current)
        {
            Hide();
            current = index;
            if (index < 0) return;
            string value = resolve(source.textInfo.linkInfo[index].GetLinkID());
            if (string.IsNullOrEmpty(value)) return;
            popup = build?.Invoke(value) ?? BuildDefault(value);
            popupCanvas = popup.GetComponentInParent<Canvas>().rootCanvas;
        }
        if (popup == null) return;
        if (positionForSize != null)
        {
            WindowPlacement.PlaceTooltip(popup, popupCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : popupCanvas.worldCamera, positionForSize);
            return;
        }
        RectTransformUtility.ScreenPointToLocalPointInRectangle(window, e.position, camera, out var p);
        Vector2 size = Vector2.Scale(popup.rect.size,popup.localScale);
        popup.anchoredPosition = new Vector2(Mathf.Clamp(p.x - window.rect.xMin + 12, 0, Mathf.Max(0,window.rect.width-size.x)),
            -Mathf.Clamp(window.rect.yMax-p.y + 12, 0, Mathf.Max(0,window.rect.height-size.y)));
    }
    private RectTransform BuildDefault(string value)
    {
        var rect = WindowUI.Box(window, "Link tooltip", 0, 0, 1, 1);
        WindowUI.Image(rect, null, new Color32(40,35,48,252)).raycastTarget = false;
        var label = WindowUI.Label(WindowUI.Stretch(rect, "Message"), source.font, source.fontSize, TextAlignmentOptions.TopLeft);
        label.raycastTarget = false;
        label.enableWordWrapping = true;
        label.margin = new Vector4(8,5,8,5);
        label.text = value;
        float maxWidth = Mathf.Max(1, Mathf.Min(window.rect.width - 16, 420));
        float width = Mathf.Min(maxWidth, Mathf.Ceil(label.GetPreferredValues(value).x) + 16);
        rect.sizeDelta = new Vector2(width, Mathf.Ceil(label.GetPreferredValues(value, Mathf.Max(1,width-16), Mathf.Infinity).y) + 10);
        return rect;
    }
    public void OnPointerExit(PointerEventData e) => Hide();
    private void OnDisable() => Hide();
    private void Hide()
    {
        current = -1;
        popupCanvas = null;
        if (popup != null) { popup.gameObject.SetActive(false); Destroy(popup.gameObject); popup = null; }
    }
}
