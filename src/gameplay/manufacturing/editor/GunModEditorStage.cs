using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using GunModPlacement = ProbablyOverhaul.Manufacturing.GunModPlacement;

namespace ProbablyOverhaul.Manufacturing.Editor;

/// <summary>Interactive UGUI canvas displaying the gun pinned at (0, 0) with zoomed pixel grid, layered overlays, pan/zoom, and drag editing.</summary>
public class GunModEditorStage : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IScrollHandler, IPointerEnterHandler, IPointerExitHandler
{
    private enum DragKind { None, Pan, Sprite, Cells, CellBlock }

    public static int CellPixels { get; } = 16;
    public static int MinZoom { get; } = 1;
    public static int MaxZoom { get; } = 12;
    public static int GridMargin { get; } = 4;

    private static readonly Color BackgroundColor = new(0.09f, 0.10f, 0.13f, 1f);
    private static readonly Color CellGunColor = new(1f, 1f, 1f, 0.09f);
    private static readonly Color CellOtherColor = new(0.45f, 0.65f, 1f, 0.20f);
    private static readonly Color CellSelectedColor = new(0.50f, 0.90f, 0.45f, 0.32f);
    private static readonly Color CellEmptyColor = new(1f, 1f, 1f, 0.035f);
    private static readonly Color DimmedColor = new(1f, 1f, 1f, 0.70f);
    private static readonly Color OutlineColor = new(1f, 0.85f, 0.30f, 0.95f);

    private readonly List<Rect> hitRects = new();
    private readonly List<string> hitIds = new();
    private readonly List<RectTransform> selectedVisualRects = new();
    private readonly HashSet<Vector2Int> selectedCells = new();
    private readonly HashSet<Vector2Int> occupiedCells = new();
    private RectTransform area;
    private RectTransform content;
    private string renderedSelectedModId;
    private DragKind drag;
    private Vector2 panLast;
    private Vector2 dragStart;
    private Vector2Int dragReported;
    private Vector2Int blockAnchor;
    private RectInt blockReported;
    private Rect contentBounds = new(0f, -32f, 64f, 32f);
    private bool fitPending;

    public int Zoom { get; private set; } = 4;
    public Vector2 Pan
    {
        get => content != null ? content.anchoredPosition : Vector2.zero;
        set { if (content != null) content.anchoredPosition = value; }
    }
    public bool IsHovered { get; private set; }
    public bool FootprintMode { get; set; }
    public bool ShowOutline { get; set; } = true;
    public event Action<string> PickMod;
    public event Action<Vector2Int> MoveSprite;
    public event Action<Vector2Int> MoveCells;
    public event Action<RectInt> SetCells;
    public event Action DragEnded;

    public static GunModEditorStage Create(RectTransform parent, float height)
    {
        var root = new GameObject("GunModEditorStage", typeof(RectTransform));
        var rt = root.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        var layout = root.AddComponent<LayoutElement>();
        layout.preferredHeight = height;
        layout.minHeight = 160f;
        layout.flexibleHeight = 1f;
        layout.flexibleWidth = 1f;
        var bg = root.AddComponent<Image>();
        bg.color = BackgroundColor;
        root.AddComponent<RectMask2D>();
        var stage = root.AddComponent<GunModEditorStage>();
        stage.area = rt;
        var contentGo = new GameObject("Content", typeof(RectTransform));
        var crt = contentGo.GetComponent<RectTransform>();
        crt.SetParent(rt, false);
        crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
        crt.pivot = new Vector2(0f, 1f);
        crt.sizeDelta = Vector2.zero;
        stage.content = crt;
        stage.ApplyZoom(4);
        return stage;
    }

    public void SetZoom(int nextZoom)
    {
        fitPending = false;
        ApplyZoom(nextZoom);
    }

    public void FitNextFrame() => fitPending = true;

    /// <summary>Shifts the currently selected overlay sprite and outline edges in O(1) without rebuilding stage objects.</summary>
    public void NudgeSelectedVisuals(Vector2Int delta)
    {
        if (delta == Vector2Int.zero) return;
        var shift = new Vector2(delta.x, delta.y);
        for (int i = 0; i < selectedVisualRects.Count; i++)
        {
            var rt = selectedVisualRects[i];
            if (rt != null) rt.anchoredPosition += shift;
        }
        if (string.IsNullOrEmpty(renderedSelectedModId)) return;
        for (int i = 0; i < hitIds.Count; i++)
        {
            if (string.Equals(hitIds[i], renderedSelectedModId, StringComparison.Ordinal))
            {
                var r = hitRects[i];
                r.position += shift;
                hitRects[i] = r;
            }
        }
    }

    public void Clear()
    {
        hitRects.Clear();
        hitIds.Clear();
        selectedVisualRects.Clear();
        selectedCells.Clear();
        occupiedCells.Clear();
        renderedSelectedModId = null;
        if (content == null) return;
        for (int i = content.childCount - 1; i >= 0; i--)
            Destroy(content.GetChild(i).gameObject);
    }

    public void Render(Sprite gunSprite, ShapeGrid bodyShape, IReadOnlyList<GunModStageCell> cells,
        IReadOnlyList<GunModStageOverlay> overlays, string selectedModId)
    {
        Clear();
        if (content == null || bodyShape == null) return;
        renderedSelectedModId = selectedModId;

        int minCx = -GridMargin, minCy = -GridMargin;
        int maxCx = bodyShape.Width + GridMargin - 1;
        int maxCy = bodyShape.Height + GridMargin - 1;
        if (cells != null)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                if (c.X < minCx) minCx = c.X;
                if (c.Y < minCy) minCy = c.Y;
                if (c.X > maxCx) maxCx = c.X;
                if (c.Y > maxCy) maxCy = c.Y;
                var coord = new Vector2Int(c.X, c.Y);
                occupiedCells.Add(coord);
                if (c.Kind == 2) selectedCells.Add(coord);
            }
        }
        if (FootprintMode)
        {
            for (int cy = minCy; cy <= maxCy; cy++)
                for (int cx = minCx; cx <= maxCx; cx++)
                    if (!occupiedCells.Contains(new Vector2Int(cx, cy)))
                        AddCellQuad(cx, cy, CellEmptyColor, 0.5f);
        }
        if (cells != null)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                Color color = c.Kind == 2 ? CellSelectedColor : c.Kind == 1 ? CellOtherColor : CellGunColor;
                AddCellQuad(c.X, c.Y, color, 0.5f);
            }
        }

        var ordered = new List<(GunModStageOverlay Item, int Seq)>();
        if (overlays != null)
            for (int i = 0; i < overlays.Count; i++)
                ordered.Add((overlays[i], i));
        ordered.Sort(static (a, b) =>
        {
            int byLayer = a.Item.Layer.CompareTo(b.Item.Layer);
            return byLayer != 0 ? byLayer : a.Seq.CompareTo(b.Seq);
        });

        float bMinX = 0f, bMaxX = bodyShape.Width * CellPixels;
        float bMinY = -bodyShape.Height * CellPixels, bMaxY = 0f;
        bool drewGun = false;
        for (int i = 0; i < ordered.Count; i++)
        {
            if (!drewGun && ordered[i].Item.Layer >= 0)
            {
                if (gunSprite != null)
                {
                    AddSpriteVisual(gunSprite, Vector2.zero, 0, false, Color.white, false, false, out var gr);
                    ExpandBounds(ref bMinX, ref bMaxX, ref bMinY, ref bMaxY, gr);
                }
                drewGun = true;
            }
            var ov = ordered[i].Item;
            if (ov.Sprite == null) continue;
            bool selected = string.Equals(ov.ModId, selectedModId, StringComparison.Ordinal);
            Color tint = string.IsNullOrEmpty(selectedModId) || selected ? Color.white : DimmedColor;
            AddSpriteVisual(ov.Sprite, ov.Position, ov.Orientation, ov.Flip, tint, selected && ShowOutline, selected, out var rect);
            ExpandBounds(ref bMinX, ref bMaxX, ref bMinY, ref bMaxY, rect);
            if (!string.IsNullOrEmpty(ov.ModId))
            {
                hitRects.Add(rect);
                hitIds.Add(ov.ModId);
            }
        }
        if (!drewGun && gunSprite != null)
        {
            AddSpriteVisual(gunSprite, Vector2.zero, 0, false, Color.white, false, false, out var gr);
            ExpandBounds(ref bMinX, ref bMaxX, ref bMinY, ref bMaxY, gr);
        }
        contentBounds = Rect.MinMaxRect(bMinX, bMinY, bMaxX, bMaxY);
    }

    private void LateUpdate()
    {
        if (!fitPending || area == null || content == null) return;
        var view = area.rect.size;
        if (view.x <= 8f || view.y <= 8f || contentBounds.width <= 0f || contentBounds.height <= 0f) return;
        fitPending = false;
        float zx = (view.x - 24f) / contentBounds.width;
        float zy = (view.y - 24f) / contentBounds.height;
        ApplyZoom(Mathf.FloorToInt(Mathf.Min(zx, zy)));
        Pan = -contentBounds.center * Zoom;
    }

    public void OnPointerEnter(PointerEventData eventData) => IsHovered = true;
    public void OnPointerExit(PointerEventData eventData) => IsHovered = false;

    public void OnScroll(PointerEventData eventData)
    {
        int delta = eventData.scrollDelta.y > 0f ? 1 : eventData.scrollDelta.y < 0f ? -1 : 0;
        if (delta == 0) return;
        int prev = Zoom;
        int next = Mathf.Clamp(prev + delta, MinZoom, MaxZoom);
        if (next == prev) return;
        Vector2 pan = Pan;
        SetZoom(next);
        Pan = pan * ((float)next / prev);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        drag = DragKind.None;
        if (eventData.button != PointerEventData.InputButton.Left)
        {
            BeginPan(eventData);
            return;
        }
        if (!ContentPoint(eventData, out var pt)) return;
        dragStart = pt;
        dragReported = Vector2Int.zero;
        if (FootprintMode)
        {
            if (string.IsNullOrEmpty(renderedSelectedModId))
            {
                BeginPan(eventData);
                return;
            }
            var cell = CellAt(pt);
            if (selectedCells.Contains(cell))
            {
                drag = DragKind.Cells;
            }
            else
            {
                drag = DragKind.CellBlock;
                blockAnchor = cell;
                blockReported = new RectInt(cell.x, cell.y, 1, 1);
                SetCells?.Invoke(blockReported);
            }
            return;
        }
        for (int i = hitRects.Count - 1; i >= 0; i--)
        {
            if (!hitRects[i].Contains(pt)) continue;
            if (string.Equals(hitIds[i], renderedSelectedModId, StringComparison.Ordinal))
                drag = DragKind.Sprite;
            else
                PickMod?.Invoke(hitIds[i]);
            return;
        }
        BeginPan(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (content == null) return;
        if (drag == DragKind.Pan)
        {
            if (AreaPoint(eventData, out var ap))
            {
                content.anchoredPosition += ap - panLast;
                panLast = ap;
            }
            return;
        }
        if (drag == DragKind.None || !ContentPoint(eventData, out var pt)) return;
        if (drag == DragKind.CellBlock)
        {
            var cell = CellAt(pt);
            var rect = new RectInt(Mathf.Min(blockAnchor.x, cell.x), Mathf.Min(blockAnchor.y, cell.y),
                Mathf.Abs(cell.x - blockAnchor.x) + 1, Mathf.Abs(cell.y - blockAnchor.y) + 1);
            if (!rect.Equals(blockReported))
            {
                blockReported = rect;
                SetCells?.Invoke(rect);
            }
            return;
        }
        Vector2 delta = pt - dragStart;
        if (drag == DragKind.Sprite)
        {
            var snapped = new Vector2Int(Mathf.RoundToInt(delta.x), Mathf.RoundToInt(delta.y));
            var step = snapped - dragReported;
            if (step != Vector2Int.zero) { dragReported = snapped; MoveSprite?.Invoke(step); }
        }
        else if (drag == DragKind.Cells)
        {
            var snapped = new Vector2Int(Mathf.RoundToInt(delta.x / CellPixels), Mathf.RoundToInt(-delta.y / CellPixels));
            var step = snapped - dragReported;
            if (step != Vector2Int.zero) { dragReported = snapped; MoveCells?.Invoke(step); }
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        bool edited = drag is DragKind.Sprite or DragKind.Cells or DragKind.CellBlock;
        drag = DragKind.None;
        if (edited) DragEnded?.Invoke();
    }

    private void ApplyZoom(int nextZoom)
    {
        Zoom = Mathf.Clamp(nextZoom, MinZoom, MaxZoom);
        if (content != null) content.localScale = new Vector3(Zoom, Zoom, 1f);
    }

    private void BeginPan(PointerEventData eventData)
    {
        if (AreaPoint(eventData, out panLast))
            drag = DragKind.Pan;
    }

    private void AddCellQuad(int cx, int cy, Color color, float inset)
    {
        var go = new GameObject("Cell", typeof(RectTransform), typeof(Image));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(content, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(cx * CellPixels + inset, -cy * CellPixels - inset);
        rt.sizeDelta = new Vector2(CellPixels - inset * 2f, CellPixels - inset * 2f);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private void AddSpriteVisual(Sprite sprite, Vector2 position, int orientation, bool flip, Color tint,
        bool outline, bool trackSelected, out Rect visualRect)
    {
        float w = sprite.rect.width;
        float h = sprite.rect.height;
        int rot = GunModPlacement.NormalizeOrientation(orientation);
        float dw = (rot & 1) == 1 ? h : w;
        float dh = (rot & 1) == 1 ? w : h;
        visualRect = new Rect(position.x, position.y - dh, dw, dh);
        var go = new GameObject("Sprite", typeof(RectTransform), typeof(Image));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(content, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = GunModPlacement.ComputePivot(rot, flip);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = position;
        rt.localScale = new Vector3(flip ? -1f : 1f, 1f, 1f);
        rt.localRotation = Quaternion.Euler(0f, 0f, 90f * rot);
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = tint;
        img.raycastTarget = false;
        if (trackSelected) selectedVisualRects.Add(rt);
        if (outline) DrawOutline(visualRect, 0.5f, trackSelected);
    }

    private void DrawOutline(Rect rect, float thickness, bool trackSelected)
    {
        Edge(rect.xMin, rect.yMax, rect.width, thickness);
        Edge(rect.xMin, rect.yMin + thickness, rect.width, thickness);
        Edge(rect.xMin, rect.yMax, thickness, rect.height);
        Edge(rect.xMax - thickness, rect.yMax, thickness, rect.height);

        void Edge(float x, float yTop, float w, float h)
        {
            var go = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(content, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, yTop);
            rt.sizeDelta = new Vector2(Mathf.Max(0.1f, w), Mathf.Max(0.1f, h));
            var img = go.GetComponent<Image>();
            img.color = OutlineColor;
            img.raycastTarget = false;
            if (trackSelected) selectedVisualRects.Add(rt);
        }
    }

    private bool AreaPoint(PointerEventData ev, out Vector2 point)
    {
        point = Vector2.zero;
        return area != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(area, ev.position, ev.pressEventCamera, out point);
    }

    private bool ContentPoint(PointerEventData ev, out Vector2 point)
    {
        point = Vector2.zero;
        return content != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(content, ev.position, ev.pressEventCamera, out point);
    }

    private static Vector2Int CellAt(Vector2 pt) =>
        new(Mathf.FloorToInt(pt.x / CellPixels), Mathf.FloorToInt(-pt.y / CellPixels));

    private static void ExpandBounds(ref float minX, ref float maxX, ref float minY, ref float maxY, Rect r)
    {
        if (r.xMin < minX) minX = r.xMin;
        if (r.xMax > maxX) maxX = r.xMax;
        if (r.yMin < minY) minY = r.yMin;
        if (r.yMax > maxY) maxY = r.yMax;
    }
}
