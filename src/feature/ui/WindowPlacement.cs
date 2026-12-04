using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>Optional opening position. Screen coordinates are pixels, measured from the lower left.</summary>
public readonly struct WindowPlacement
{
    private readonly Vector2? point;
    private readonly Vector2 offset;
    private readonly RectTransform beside;
    private WindowPlacement(Vector2? point, Vector2 offset, RectTransform beside) { this.point = point; this.offset = offset; this.beside = beside; }
    public static WindowPlacement AtScreenPoint(Vector2 point) => AtScreenPoint(point, default);
    public static WindowPlacement AtScreenPoint(Vector2 point, Vector2 offset) => new(point, offset, null);
    public static WindowPlacement Beside(RectTransform anchor) => new(null, default, anchor);
    /// <summary>Place a tooltip by its visible top-left corner. The placement rule receives its size in screen pixels.</summary>
    public static void PlaceTooltip(RectTransform panel, Camera canvasCamera, System.Func<Vector2, Vector2> topLeftForSize)
    {
        var bounds = panel.rect;
        var corner = panel.TransformPoint(new Vector2(bounds.xMin, bounds.yMax));
        var topLeft = RectTransformUtility.WorldToScreenPoint(canvasCamera, corner);
        var opposite = RectTransformUtility.WorldToScreenPoint(canvasCamera, panel.TransformPoint(new Vector2(bounds.xMax, bounds.yMin)));
        var target = topLeftForSize(new Vector2(opposite.x - topLeft.x, topLeft.y - opposite.y));
        if (target != topLeft && RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)panel.parent, target, canvasCamera, out var world))
            panel.position += world - corner;
    }
    public void Apply(RectTransform panel) => Apply(panel, null);

    public void Apply(RectTransform panel, Scenes.WindowHost windows)
    {
        if (panel == null || panel.parent is not RectTransform parent || !point.HasValue && beside == null) return;
        static Camera CameraFor(RectTransform r)
        {
            var canvas = r.GetComponentInParent<Canvas>()?.rootCanvas;
            return canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }
        var camera = CameraFor(parent);
        var corners = new Vector3[4];
        Rect Bounds(RectTransform r)
        {
            r.GetWorldCorners(corners);
            var sourceCamera = CameraFor(r);
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = -min;
            foreach (var corner in corners)
            {
                var screen = RectTransformUtility.WorldToScreenPoint(sourceCamera, corner);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, camera, out var local);
                min = Vector2.Min(min,local); max = Vector2.Max(max,local);
            }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        var current = Bounds(panel);
        var area = parent.rect;
        var size = current.size;
        Vector2 Clamp(Vector2 p) => new(
            Mathf.Clamp(p.x,area.xMin,Mathf.Max(area.xMin,area.xMax-size.x)),
            Mathf.Clamp(p.y,area.yMin,Mathf.Max(area.yMin,area.yMax-size.y)));
        Vector2 position;
        if (point.HasValue)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,point.Value,camera,out var p)) return;
            position = Clamp(p + offset - new Vector2(0,size.y));
        }
        else
        {
            var anchor = Bounds(beside);
            var occupied = new System.Collections.Generic.List<Rect> { anchor };
            for (int i = 0; i < (windows?.Count ?? 0); i++)
                if (windows[i] is IPositionedWindow w && w.Surface != null && w.Surface != panel && w.Surface.gameObject.activeInHierarchy)
                    occupied.Add(Bounds(w.Surface));
            float bestArea = float.PositiveInfinity, bestDistance = float.PositiveInfinity;
            position = current.min;
            void Try(Vector2 candidate)
            {
                var r = new Rect(Clamp(candidate),size);
                float overlap = 0;
                foreach (var o in occupied)
                    overlap += Mathf.Max(0, Mathf.Min(o.xMax,r.xMax)-Mathf.Max(o.xMin,r.xMin)) *
                        Mathf.Max(0, Mathf.Min(o.yMax,r.yMax)-Mathf.Max(o.yMin,r.yMin));
                float distance = (r.center-anchor.center).sqrMagnitude;
                if (overlap < bestArea || overlap == bestArea && distance < bestDistance)
                { bestArea = overlap; bestDistance = distance; position = r.min; }
            }
            foreach (var o in occupied)
            {
                Try(new Vector2(o.xMax+3,anchor.yMax-size.y));
                Try(new Vector2(o.xMin-size.x-3,anchor.yMax-size.y));
                Try(new Vector2(anchor.xMin,o.yMin-size.y-3));
                Try(new Vector2(anchor.xMin,o.yMax+3));
            }
        }
        panel.anchoredPosition += position - current.min;
    }
}

/// <summary>The visible, movable part of a hosted window.</summary>
public interface IPositionedWindow
{
    RectTransform Surface { get; }
}
