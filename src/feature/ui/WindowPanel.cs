using UnityEngine;
using UnityEngine.UI;
using System;

namespace ProbablyOverhaul.Unity;

public interface IUnityWindowScene : Scenes.IWindowScene
{
    RectTransform WindowRoot { get; }
}

/// <summary>Mount an authored RectTransform into the active window layer, preserving its on-screen bounds.</summary>
public sealed class WindowPanel
{
    private readonly RectTransform panel;
    private Transform previous;
    private Vector2 anchorMin, anchorMax, size;
    private Vector3 position, scale;
    private Quaternion rotation;
    private int index;
    public WindowPanel(GameObject panel) => this.panel = (RectTransform)panel.transform;
    public void Mount(RectTransform layer, Scenes.IWindow window)
    {
        if (previous != null) return;
        if (window != null) WindowInput.Bind(panel, window);
        previous = panel.parent;
        index = panel.GetSiblingIndex(); anchorMin = panel.anchorMin; anchorMax = panel.anchorMax;
        size = panel.sizeDelta; position = panel.anchoredPosition3D; scale = panel.localScale; rotation = panel.localRotation;
        var pixels = panel.rect.size;
        var origin = panel.position;
        panel.SetParent(layer, true);
        panel.anchorMin = anchorMin; panel.anchorMax = anchorMax;
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, pixels.x);
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, pixels.y);
        panel.position = origin;
        panel.gameObject.SetActive(true);
    }
    public void Focus() => panel.SetAsLastSibling();
    public void Unmount()
    {
        if (panel.TryGetComponent<WindowHit>(out var marker)) marker.Window = null;
        panel.gameObject.SetActive(false);
        if (previous == null) return;
        panel.SetParent(previous, false); panel.SetSiblingIndex(index);
        panel.anchorMin = anchorMin; panel.anchorMax = anchorMax; panel.sizeDelta = size;
        panel.anchoredPosition3D = position; panel.localScale = scale; panel.localRotation = rotation;
        previous = null;
    }
}

public static class WindowControls
{
    public static void Bind(Button button, Action action)
    {
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => action());
    }
}
