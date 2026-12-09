using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>Build once on the Unity thread. Each mount has its own rect, size and lifetime.</summary>
public delegate void WindowElement(WindowMount mount);

public readonly struct WindowStyle
{
    public int Padding { get; }
    public int MinWidth { get; }
    public int MinHeight { get; }
    public WindowStyle(int padding = 0, int minWidth = 0, int minHeight = 0)
    {
        if (padding < 0 || minWidth < 0 || minHeight < 0) throw new ArgumentOutOfRangeException();
        Padding = padding; MinWidth = minWidth; MinHeight = minHeight;
    }
}

public abstract class WindowMount
{
    internal WindowLifetime Lifetime { get; }
    private readonly Action<Vector2> resized;
    internal WindowMount(WindowLifetime lifetime, Action<Vector2> resized)
    { Lifetime = lifetime; this.resized = resized; }

    public abstract RectTransform Root { get; }
    public abstract TMP_FontAsset Font { get; }
    public WindowControlSkin Skin => Lifetime.Skin;
    public string Translate(string table, string key) => Lifetime.Translate?.Invoke(table, key) ?? key;
    /// <summary>Recheck before committing an action from a custom control.</summary>
    public bool AcceptsInput => Lifetime.AcceptsInput;
    public Vector2 Size { get; private set; }
    public abstract WindowMount Child(string name, Action<Vector2> sizeChanged = null);
    public abstract void Place(float x, float y);
    internal abstract void ApplySize(Vector2 size);
    internal abstract Vector2 DrawText(string value, float size, Color? color);

    public void SetSize(Vector2 size)
    {
        if (size.x < 0 || size.y < 0 || !float.IsFinite(size.x) || !float.IsFinite(size.y))
            throw new ArgumentOutOfRangeException(nameof(size));
        if (size.Equals(Size)) return;
        Size = size;
        ApplySize(size);
        resized?.Invoke(size);
    }

    /// <summary>Release external subscriptions or resources when this opening closes.</summary>
    public void OnClose(Action release) => Lifetime.Add(release);

    /// <summary>Wrap a UI refresh callback so bursts emitted during fixed simulation ticks run once per frame while open.</summary>
    public Action Coalesce(Action refresh) => Lifetime.Coalesce(refresh);

    /// <summary>Closes the host window containing this mount, if supported.</summary>
    public void Close() => Lifetime.CloseWindow?.Invoke();
}

internal sealed class UnityWindowMount : WindowMount
{
    private readonly bool fillHeight;
    public override RectTransform Root { get; }
    public override TMP_FontAsset Font { get; }

    internal UnityWindowMount(RectTransform parent, string name, TMP_FontAsset font, WindowLifetime lifetime, Action<Vector2> resized, bool fillHeight = false)
        : base(lifetime, resized)
    {
        Root = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        Root.SetParent(parent, false);
        Root.anchorMin = Root.anchorMax = Root.pivot = Vector2.up;
        this.fillHeight = fillHeight;
        if (fillHeight) Root.anchorMin = Vector2.zero;
        Root.anchoredPosition = Root.sizeDelta = Vector2.zero;
        Font = font;
    }

    public override WindowMount Child(string name, Action<Vector2> sizeChanged = null) =>
        new UnityWindowMount(Root, name, Font, Lifetime, sizeChanged);
    public override void Place(float x, float y) => Root.anchoredPosition = new Vector2(x, -y);
    internal override void ApplySize(Vector2 size) => Root.sizeDelta = fillHeight ? new Vector2(size.x, 0) : size;
    private TMP_Text measuredText;
    internal override Vector2 DrawText(string value, float size, Color? color)
    {
        var label = measuredText ??= WindowUI.Label(Root, Font, size, TextAlignmentOptions.TopLeft);
        label.text = value;
        label.fontSize = size;
        if (color.HasValue) label.color = color.Value;
        label.enableWordWrapping = false;
        label.raycastTarget = false;
        var bounds = label.GetPreferredValues(value);
        return new Vector2(Mathf.Ceil(bounds.x), Mathf.Ceil(bounds.y));
    }
}

internal sealed class WindowLifetime : IDisposable
{
    internal WindowControlSkin Skin { get; }
    internal readonly Func<string, string, string> Translate;
    internal readonly WindowChanges LanguageChanged;
    internal readonly Func<Action, Action> Coalescer;
    internal Action CloseWindow;
    private readonly Func<bool> canInteract;
    internal bool AcceptsInput => !closed && (canInteract?.Invoke() ?? true);
    internal Action Coalesce(Action refresh)
    {
        if (refresh == null) throw new ArgumentNullException(nameof(refresh));
        if (Coalescer == null) return refresh;
        return Coalescer(() => { if (!closed) refresh(); });
    }
    internal bool TryClick(WindowValue<bool> enabled)
    {
        if (!AcceptsInput || enabled?.Read() == false) return false;
        Skin.ClickSound?.Invoke();
        return true;
    }
    internal WindowLifetime(WindowControlSkin skin = null, Func<bool> canInteract = null,
        Func<string, string, string> translate = null, WindowChanges languageChanged = null,
        Func<Action, Action> coalescer = null)
    {
        Skin = skin ?? new WindowControlSkin();
        this.canInteract = canInteract;
        Translate = translate;
        LanguageChanged = languageChanged;
        Coalescer = coalescer;
    }
    private List<Action> cleanup;
    private bool closed;
    internal void Add(Action release)
    {
        if (release == null) throw new ArgumentNullException(nameof(release));
        if (closed) throw new ObjectDisposedException(nameof(WindowLifetime));
        (cleanup ??= new()).Add(release);
    }
    public void Dispose()
    {
        if (closed) return;
        closed = true;
        if (cleanup == null) return;
        List<Exception> errors = null;
        for (int i = cleanup.Count - 1; i >= 0; --i)
            try { cleanup[i](); } catch (Exception ex) { (errors ??= new()).Add(ex); }
        cleanup.Clear();
        if (errors != null) throw new AggregateException(errors);
    }
}

public static partial class WindowUI
{
    public static WindowElement Text(string value, float size = 12, Color? color = null) =>
        mount => mount.SetSize(mount.DrawText(value, size, color));

    public static WindowElement Text(string value, ITextEffect effect, float size = 12, Color? color = null) => mount =>
    {
        mount.SetSize(mount.DrawText(value, size, color));
        var playback = TextPlayback.Show(mount.Root.GetComponent<TMP_Text>(), value, effect);
        if (playback != null) mount.OnClose(playback.Release);
    };

    /// <summary>Bind an authored text slot using the same playback as a generated Text element.</summary>
    public static TextPlayback Text(TMP_Text slot, string value, ITextEffect effect = null) => TextPlayback.Show(slot,value,effect);

    /// <summary>Explicit escape hatch for custom Unity drawing with the window's sizing and cleanup lifecycle.</summary>
    public static WindowElement Custom(Action<WindowMount> draw) =>
        draw == null ? throw new ArgumentNullException(nameof(draw)) : mount => draw(mount);

    public static WindowElement Row(params WindowElement[] children) => Flow(false, 0, children);
    public static WindowElement Column(params WindowElement[] children) => Flow(true, 0, children);
    public static WindowElement Row(int gap, params WindowElement[] children) => Flow(false, gap, children);
    public static WindowElement Column(int gap, params WindowElement[] children) => Flow(true, gap, children);

    private static WindowElement Flow(bool vertical, int gap, WindowElement[] children)
    {
        if (gap < 0) throw new ArgumentOutOfRangeException(nameof(gap));
        if (children == null) throw new ArgumentNullException(nameof(children));
        var elements = (WindowElement[])children.Clone();
        if (Array.IndexOf(elements, null) >= 0) throw new ArgumentException("Empty window element.", nameof(children));
        return mount =>
        {
            var parts = new WindowMount[elements.Length];
            bool ready = false;
            void Arrange(Vector2 _)
            {
                if (!ready) return;
                float offset = 0, cross = 0;
                foreach (var part in parts)
                {
                    if (part.Size.Equals(Vector2.zero)) continue;
                    part.Place(vertical ? 0 : offset, vertical ? offset : 0);
                    offset += (vertical ? part.Size.y : part.Size.x) + gap;
                    cross = Math.Max(cross, vertical ? part.Size.x : part.Size.y);
                }
                if (offset > 0) offset -= gap;
                mount.SetSize(vertical ? new Vector2(cross, offset) : new Vector2(offset, cross));
            }
            for (int i = 0; i < elements.Length; i++)
            {
                parts[i] = mount.Child("Element", Arrange);
                elements[i](parts[i]);
            }
            ready = true;
            Arrange(default);
        };
    }

    public static WindowElement WithStyle(this WindowElement element, WindowStyle style)
    {
        if (element == null) throw new ArgumentNullException(nameof(element));
        return mount =>
        {
            void Measure(Vector2 size) => mount.SetSize(new Vector2(
                Math.Max(style.MinWidth, size.x + 2f * style.Padding),
                Math.Max(style.MinHeight, size.y + 2f * style.Padding)));
            var inner = mount.Child("Styled content", Measure);
            inner.Place(style.Padding, style.Padding);
            element(inner);
            Measure(inner.Size);
        };
    }
}
