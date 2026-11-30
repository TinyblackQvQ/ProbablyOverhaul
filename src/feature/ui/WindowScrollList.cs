using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

internal sealed class WindowScrollSurface : ScrollRect
{
    private readonly Vector3[] corners = new Vector3[4];

    internal void Reveal(RectTransform target)
    {
        if (target == null || content == null || viewport == null) return;
        target.GetWorldCorners(corners);
        float top = viewport.InverseTransformPoint(corners[1]).y;
        float bottom = viewport.InverseTransformPoint(corners[0]).y;
        Rect visible = viewport.rect;
        float delta = top > visible.yMax || top - bottom > visible.height ? visible.yMax - top :
            bottom < visible.yMin ? visible.yMin - bottom : 0;
        if (delta != 0) SetOffset(content.anchoredPosition.y + delta);
    }

    internal void SetOffset(float offset)
    {
        StopMovement();
        float limit = Mathf.Max(0, content.rect.height - viewport.rect.height);
        content.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, limit));
    }
}

internal sealed class WindowScrollFocus : MonoBehaviour, ISelectHandler
{
    internal RectTransform Row;
    public void OnSelect(BaseEventData data)
    {
        // Keep the hit target under a pressed mouse. Keyboard navigation can focus a masked row.
        if (data is PointerEventData) return;
        GetComponentInParent<WindowScrollSurface>()?.Reveal(Row != null ? Row : (RectTransform)transform);
    }
}

internal sealed class WindowListKeyboard : Selectable
{
    internal WindowScrollSurface Surface;

    public override void OnMove(AxisEventData data)
    {
        float step = data.moveDir == MoveDirection.Up ? -Surface.scrollSensitivity :
            data.moveDir == MoveDirection.Down ? Surface.scrollSensitivity : 0;
        if (step != 0)
        {
            float old = Surface.content.anchoredPosition.y;
            Surface.SetOffset(old + step);
            if (!Mathf.Approximately(old, Surface.content.anchoredPosition.y)) { data.Use(); return; }
        }
        base.OnMove(data);
    }
}

public static partial class WindowUI
{
    /// <summary>A fixed-size, clipped viewport. Only the supplied, unique rows occupy content space.
    /// Invalidate on membership or ordering changes. Rows retain their subscriptions and controls across reorders.
    /// A reveal request moves just far enough to show the requested row if it belongs to the current view.</summary>
    public static WindowElement ScrollList<T>(Func<IReadOnlyList<T>> rows, WindowChanges changed, Func<T, WindowElement> drawRow,
        int width, int maxHeight, int gap = 2, WindowValue<T> reveal = null, bool showScrollbar = false)
    {
        if (rows == null) throw new ArgumentNullException(nameof(rows));
        if (drawRow == null) throw new ArgumentNullException(nameof(drawRow));
        if (width <= (showScrollbar ? 8 : 0) || maxHeight <= 0 || gap < 0) throw new ArgumentOutOfRangeException();
        return mount =>
        {
            mount.SetSize(new Vector2(width, maxHeight));
            var scroll = MountScrollSurface(mount.Root, mount.Skin, showScrollbar, out var bar);
            var keyboard = mount.Root.gameObject.AddComponent<WindowListKeyboard>();
            keyboard.transition = Selectable.Transition.None;
            keyboard.Surface = scroll;
            var list = new WindowListRows<T>(mount, scroll, bar, rows, drawRow, gap);
            mount.OnClose(list.Close);
            changed?.Invoke(mount, list.Refresh);
            list.Refresh();
            if (reveal != null)
            {
                void Reveal() => list.Reveal(reveal.Read());
                reveal.Changes?.Invoke(mount, Reveal);
                Reveal();
            }
        };
    }

    // A transparent hit surface receives wheel and drag input even in the unused portion of a short list.
    internal static WindowScrollSurface MountScrollSurface(RectTransform root, WindowControlSkin skin, bool withBar, out Scrollbar bar)
    {
        if (!root.TryGetComponent<Image>(out _)) Image(root, null, Color.clear).raycastTarget = true;
        var view = Stretch(root, "Viewport");
        view.gameObject.AddComponent<RectMask2D>();
        var body = Box(view, "Rows", 0, 0, 0, 0);
        body.anchorMax = Vector2.one;
        var scroll = root.gameObject.AddComponent<WindowScrollSurface>();
        scroll.viewport = view;
        scroll.content = body;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = false;
        scroll.scrollSensitivity = 16;
        bar = null;
        if (!withBar) return scroll;
        var rail = Stretch(root, "Scrollbar");
        rail.anchorMin = Vector2.right;
        rail.offsetMin = new Vector2(-6, 0);
        rail.offsetMax = Vector2.zero;
        var track = Image(rail, skin.Track, skin.Track == null ? skin.TrackColor : Color.white);
        track.raycastTarget = true;
        var thumb = Stretch(rail, "Thumb");
        var thumbFace = Image(thumb, skin.Thumb, skin.Thumb == null ? skin.FillColor : Color.white);
        thumbFace.raycastTarget = true;
        bar = rail.gameObject.AddComponent<Scrollbar>();
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.handleRect = thumb;
        bar.targetGraphic = thumbFace;
        SpriteStates(bar, skin.ThumbHover, skin.ThumbHover);
        scroll.verticalScrollbar = bar;
        return scroll;
    }

    internal static void ShowScrollBar(WindowScrollSurface scroll, Scrollbar bar, bool show)
    {
        if (bar == null) return;
        bar.gameObject.SetActive(show);
        scroll.viewport.offsetMax = new Vector2(show ? -8 : 0, 0);
    }
}

internal sealed class WindowListRows<T>
{
    private sealed class Row
    {
        internal readonly WindowLifetime Lifetime;
        internal readonly WindowMount Mount;
        internal bool Visible;
        internal Row(WindowMount parent, RectTransform content, Action<Vector2> resize)
        {
            Lifetime = new WindowLifetime(parent.Skin, () => parent.AcceptsInput, parent.Lifetime.Translate, parent.Lifetime.LanguageChanged);
            Mount = new UnityWindowMount(content, "Row", parent.Font, Lifetime, resize);
        }
        internal void Close()
        {
            try { Lifetime.Dispose(); }
            finally
            {
                Mount.Root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(Mount.Root.gameObject);
            }
        }
    }

    private readonly WindowMount parent;
    private readonly WindowScrollSurface scroll;
    private readonly Scrollbar bar;
    private readonly Func<IReadOnlyList<T>> read;
    private readonly Func<T, WindowElement> draw;
    private readonly int gap;
    private readonly Dictionary<T, Row> mounted = new();
    private readonly List<Row> ordered = new();
    private readonly List<T> removed = new();
    private bool updating;

    internal WindowListRows(WindowMount parent, WindowScrollSurface scroll, Scrollbar bar, Func<IReadOnlyList<T>> read,
        Func<T, WindowElement> draw, int gap)
    {
        this.parent = parent; this.scroll = scroll; this.bar = bar; this.read = read; this.draw = draw; this.gap = gap;
    }

    internal void Refresh()
    {
        var keys = read() ?? throw new InvalidOperationException("A scroll list must supply its visible rows.");
        updating = true;
        try
        {
            foreach (var row in ordered) row.Visible = false;
            ordered.Clear();
            for (int i = 0; i < keys.Count; i++)
            {
                var key = keys[i];
                if (!mounted.TryGetValue(key, out var row))
                {
                    row = new Row(parent, scroll.content, _ => Arrange());
                    try
                    {
                        var element = draw(key) ?? throw new InvalidOperationException("A scroll list row needs content.");
                        element(row.Mount);
                        foreach (var control in row.Mount.Root.GetComponentsInChildren<Selectable>(true))
                            if (control.GetComponentInParent<WindowScrollSurface>(true) == scroll)
                                control.gameObject.AddComponent<WindowScrollFocus>().Row = row.Mount.Root;
                    }
                    catch { row.Close(); throw; }
                    mounted.Add(key, row);
                }
                if (row.Visible) throw new ArgumentException("A scroll list cannot display the same row twice.");
                row.Visible = true;
                ordered.Add(row);
            }
            foreach (var pair in mounted)
                if (!pair.Value.Visible) removed.Add(pair.Key);
            foreach (var key in removed)
            {
                var row = mounted[key];
                mounted.Remove(key);
                row.Close();
            }
            removed.Clear();
        }
        finally { updating = false; }
        Arrange();
    }

    private void Arrange()
    {
        if (updating) return;
        float height = 0;
        foreach (var row in ordered)
        {
            if (row.Mount.Size.y <= 0) continue;
            if (height > 0) height += gap;
            row.Mount.Place(0, height);
            height += row.Mount.Size.y;
        }
        scroll.content.sizeDelta = new Vector2(0, height);
        WindowUI.ShowScrollBar(scroll, bar, height > parent.Size.y);
        scroll.SetOffset(scroll.content.anchoredPosition.y);
    }

    internal void Reveal(T key)
    {
        if (key is not null && mounted.TryGetValue(key, out var row)) scroll.Reveal(row.Mount.Root);
    }

    internal void Close()
    {
        List<Exception> errors = null;
        foreach (var row in mounted.Values)
        {
            try { row.Close(); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        mounted.Clear();
        ordered.Clear();
        if (errors != null) throw new AggregateException(errors);
    }
}
