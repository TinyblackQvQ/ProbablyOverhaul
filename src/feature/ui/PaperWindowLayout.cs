using System;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>Fits an authored, center-anchored paper surface to a window layer with a different canvas scale.</summary>
internal sealed class PaperWindowLayout : MonoBehaviour
{
    private RectTransform surface, layer;
    private Vector2 lastViewport;
    private float referenceWidth, zoom = 1, baseScale;
    internal void Bind(RectTransform panel, RectTransform viewport, float reference)
    {
        surface = panel; layer = viewport; referenceWidth = reference;
        Reflow();
    }
    internal void SetZoom(float value) { zoom = value; Reflow(); }
    private void OnRectTransformDimensionsChange()
    {
        if (layer != null && layer.rect.size != lastViewport) Reflow();
    }
    private void Reflow()
    {
        var viewport = layer.rect.size;
        if (viewport.x <= 0 || viewport.y <= 0) return;
        lastViewport = viewport;
        var position = surface.anchoredPosition / (baseScale > 0 ? baseScale : 1);
        var layout = Fit(viewport,surface.rect.size,referenceWidth,position,zoom);
        baseScale = layout.Scale / zoom;
        surface.localScale = Vector3.one * layout.Scale;
        surface.anchoredPosition = layout.Position;
    }
    internal static (float Scale, Vector2 Position) Fit(Vector2 viewport, Vector2 size, float referenceWidth, Vector2 position, float zoom)
    {
        float fit = Math.Min(viewport.x/referenceWidth, Math.Min(viewport.x/Math.Max(1,size.x),viewport.y/Math.Max(1,size.y)));
        float scale = fit*zoom;
        var limit = Vector2.Max(Vector2.zero,(viewport-size*scale)/2);
        return (scale,Vector2.Min(limit,Vector2.Max(-limit,position*fit)));
    }
}
