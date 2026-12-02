using System;
using System.Collections.Generic;
using ProbablyOverhaul.Scenes;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyOverhaul.Unity;

/// <summary>A framework-owned Unity window, with a fresh content root for each opening.</summary>
public abstract class UnityWindow : IWindow, IWindowFocus
{
    public RectTransform Root { get; private set; }
    protected WindowHost Host { get; private set; }
    public void Mount(WindowHost host)
    {
        if (host.Scene is not IUnityWindowScene scene) throw new InvalidOperationException("This window requires a Unity window root.");
        Host = host;
        Root = new GameObject(GetType().Name, typeof(RectTransform)).GetComponent<RectTransform>();
        Root.SetParent(scene.WindowRoot, false);
        Root.anchorMin = Vector2.zero; Root.anchorMax = Vector2.one; Root.offsetMin = Root.offsetMax = Vector2.zero;
        WindowInput.Bind(Root, this);
        Build(Root);
    }
    protected abstract void Build(RectTransform root);
    protected virtual void OnClose() { }
    public void BringToFront() => Root.SetAsLastSibling();
    public void Unmount()
    {
        try { if (Root != null) OnClose(); }
        finally
        {
            if (Root != null) { Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(Root.gameObject); }
            Root = null; Host = null;
        }
    }
}

internal sealed class WindowHit : MonoBehaviour { internal IWindow Window; }

internal sealed class WindowInput
{
    private readonly List<RaycastResult> hits = new();
    private PointerEventData pointer;
    private EventSystem events;
    internal static void Bind(RectTransform root, IWindow window)
    {
        var marker = root.GetComponent<WindowHit>() ?? root.gameObject.AddComponent<WindowHit>();
        marker.Window = window;
    }
    internal static void BindSurface(RectTransform surface, IWindow window)
    {
        Bind(surface, window);
        Presentation.WindowUI.ReceivePointer(surface);
    }

    internal void Update(WindowHost host)
    {
        if (host.Count < 2 || !Input.GetMouseButtonDown(0) || EventSystem.current == null) return;
        if (events != EventSystem.current)
        { events = EventSystem.current; pointer = new PointerEventData(events); }
        pointer.Reset(); pointer.position = Input.mousePosition;
        events.RaycastAll(pointer, hits);
        if (hits.Count != 0 && hits[0].gameObject.GetComponentInParent<WindowHit>()?.Window is { } window) host.Focus(window);
        hits.Clear();
    }
}
