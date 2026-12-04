using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopPaperDrag : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler
{
    internal RectTransform Target;
    private RectTransform Paper => Target != null ? Target : (RectTransform)transform;
    private RectTransform parent;
    private Canvas canvas;
    private Vector2 offset;
    private readonly Vector3[] corners = new Vector3[4];
    internal bool IgnoreClamp { get; set; }
    internal System.Action Focus;
    private void Awake()
    {
        canvas = GetComponentInParent<Canvas>(true);
    }
    public void OnPointerDown(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left) { if (Focus != null) Focus(); else Paper.SetAsLastSibling(); }
    }
    public void OnInitializePotentialDrag(PointerEventData data)
    {
        // When a child control owns the press, slight pointer movement must not turn its click into a paper drag.
        if (data.pointerPressRaycast.gameObject?.GetComponentInParent<Selectable>() is { } control &&
            control.transform.IsChildOf(transform)) data.pointerDrag = null;
    }
    public void OnBeginDrag(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left) return;
        var paper = Paper;
        parent = (RectTransform)paper.parent;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, data.pressPosition, data.pressEventCamera, out var start);
        offset = paper.anchoredPosition - start;
        data.eligibleForClick = false;
    }
    public void OnDrag(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, data.position, data.pressEventCamera, out var point)) return;
        var paper = Paper;
        paper.anchoredPosition = point + offset;
        if (!IgnoreClamp)
        {
            paper.GetWorldCorners(corners);
            Vector2 min = parent.InverseTransformPoint(corners[0]), max = parent.InverseTransformPoint(corners[2]);
            var margin = (max - min) * .75f;
            paper.anchoredPosition += Vector2.Max(Vector2.zero, parent.rect.min - margin - min)
                + Vector2.Min(Vector2.zero, parent.rect.max + margin - max);
        }
        float scale = canvas.scaleFactor;
        var pos = paper.anchoredPosition * scale;
        paper.anchoredPosition = new Vector2(Mathf.Round(pos.x), Mathf.Round(pos.y)) / scale;
    }
}
