using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>Move a group of UI elements with a scene point while preserving their screen-space scale and spacing.</summary>
public sealed class SceneUIAnchor
{
    private readonly RectTransform group, marker;
    private Vector2 home;
    private Vector3 world;

    public SceneUIAnchor(RectTransform group, RectTransform marker)
    {
        this.group = group;
        this.marker = marker;
    }

    /// <summary>Capture the marker through the outgoing camera on the supplied world plane.</summary>
    public void Capture(Camera sceneCamera, Camera canvasCamera, Plane plane)
    {
        home = group.anchoredPosition;
        var screen = RectTransformUtility.WorldToScreenPoint(canvasCamera, marker.position);
        var ray = sceneCamera.ScreenPointToRay(screen);
        if (!plane.Raycast(ray, out var distance))
            throw new System.ArgumentException("The UI anchor plane must intersect the viewing ray.", nameof(plane));
        world = ray.GetPoint(distance);
    }

    public void Project(Camera sceneCamera, Camera canvasCamera)
    {
        var parent = (RectTransform)group.parent;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, sceneCamera.WorldToScreenPoint(world), canvasCamera, out var target)) return;
        Vector2 delta = target - (Vector2)parent.InverseTransformPoint(marker.position);
        if (delta.sqrMagnitude > .000001f) group.anchoredPosition += delta;
    }

    public void Restore() => group.anchoredPosition = home;
}
