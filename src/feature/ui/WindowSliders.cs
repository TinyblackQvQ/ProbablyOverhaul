using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

/// <summary>One horizontal scale shared by pointer, keyboard and programmatic updates. Zero step is continuous.</summary>
public readonly struct WindowSliderScale
{
    public float Min { get; }
    public float Max { get; }
    public float Step { get; }
    public WindowSliderScale(float min, float max, float step = 0)
    {
        if (!float.IsFinite(min) || !float.IsFinite(max) || !(max > min) || !float.IsFinite(max - min) ||
            !float.IsFinite(step) || step < 0) throw new ArgumentOutOfRangeException(nameof(max));
        Min = min; Max = max; Step = step;
    }
    internal float Snap(float raw)
    {
        if (raw >= Max) return Max;
        if (raw <= Min) return Min;
        if (Step == 0) return raw;
        float regular = Math.Clamp((float)(Min + Math.Round(((double)raw - Min) / Step) * Step), Min, Max);
        return Max - raw < Math.Abs(raw - regular) ? Max : regular;
    }
    internal float Position(float value) => (value - Min) / (Max - Min);
    internal float Nudge(float value, int direction)
    {
        if (Step == 0) return Snap(value + direction * ((Max - Min) / 10f));
        // A partial final step still has a reachable neighbour on its left.
        double ticks = ((double)value - Min) / Step;
        return Snap((float)(Min + (direction < 0 ? Math.Ceiling(ticks - 1e-6) - 1 : Math.Floor(ticks + 1e-6) + 1) * Step));
    }
}

internal sealed class WindowSliderThumb : Selectable, ISubmitHandler
{
    internal Action<int> MoveThumb;
    internal WindowSliderThumb Partner;
    public void OnSubmit(BaseEventData data)
    {
        if (Partner != null && IsInteractable() && Partner.IsInteractable()) { Partner.Select(); data.Use(); }
    }
    public override void OnMove(AxisEventData data)
    {
        if (IsInteractable() && (data.moveDir == MoveDirection.Left || data.moveDir == MoveDirection.Right))
        {
            MoveThumb(data.moveDir == MoveDirection.Left ? -1 : 1);
            data.Use();
        }
        else base.OnMove(data);
    }
}

internal sealed class WindowSliderTrack : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler,
    IInitializePotentialDragHandler, IEndDragHandler
{
    internal WindowSliderScale Scale;
    internal WindowSliderThumb Low, High;
    internal Func<(float Low, float High)> Read;
    internal Action<bool, float> Write;
    private int? pointer;
    private bool upper, coincident;
    private float offset, start;
    public void OnInitializePotentialDrag(PointerEventData data) => data.useDragThreshold = false;
    private bool TryValue(PointerEventData data, out float raw)
    {
        var rect = (RectTransform)transform;
        raw = 0;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.position, data.pressEventCamera, out var pos)) return false;
        if (rect.rect.width <= 16) return false;
        float t = (pos.x - rect.rect.xMin - 8) / (rect.rect.width - 16);
        raw = Scale.Min + t * (Scale.Max - Scale.Min);
        return true;
    }
    public void OnPointerDown(PointerEventData data)
    {
        if (pointer.HasValue || data.button != PointerEventData.InputButton.Left || !Low.IsInteractable() || !TryValue(data, out start)) return;
        pointer = data.pointerId;
        var pair = Read();
        upper = High != null && (start > (pair.Low + (double)pair.High) / 2 || pair.Low == pair.High && pair.Low == Scale.Min);
        var value = upper ? pair.High : pair.Low;
        float span = ((RectTransform)transform).rect.width - 16;
        offset = Math.Abs(Scale.Position(start) - Scale.Position(value)) * span <= 8 ? value - start : 0;
        coincident = High != null && pair.Low == pair.High && offset != 0;
        if (High != null && pair.Low == pair.High && start == value) coincident = true;
        (upper ? High : Low).Select();
        Write(upper, start + offset);
    }
    public void OnDrag(PointerEventData data)
    {
        if (pointer != data.pointerId || !Low.IsInteractable() || !TryValue(data, out var raw)) return;
        if (coincident && raw != start)
        {
            upper = raw > start;
            (upper ? High : Low).Select();
            coincident = false;
        }
        Write(upper, raw + offset);
    }
    public void OnPointerUp(PointerEventData data) { if (pointer == data.pointerId) pointer = null; }
    public void OnEndDrag(PointerEventData data) => OnPointerUp(data);
    private void OnDisable() => pointer = null;
}

public static partial class WindowUI
{
    public static WindowElement Slider(WindowSliderScale scale, WindowValue<float> value, Action<float> change,
        int width = 96, WindowValue<bool> enabled = null) => Slider(new WindowValue<WindowSliderScale>(() => scale), value, change, width, enabled);

    public static WindowElement Slider(WindowValue<WindowSliderScale> scale, WindowValue<float> value, Action<float> change,
        int width = 96, WindowValue<bool> enabled = null, int hitHeight = 8)
    {
        if (scale == null || value == null || change == null) throw new ArgumentNullException();
        return MakeSlider(scale, new WindowValue<(float,float)>(() => (scale.Read().Min, value.Read()), value.Changes),
            (_, high) => change(high), false, width, enabled, hitHeight);
    }

    public static WindowElement RangeSlider(WindowSliderScale scale, WindowValue<(float Low, float High)> value,
        Action<float,float> change, int width = 96, WindowValue<bool> enabled = null) =>
        MakeSlider(scale, value, change, true, width, enabled, 8);

    internal static void CommitSlider(WindowMount mount, WindowSliderScale scale, WindowValue<(float Low, float High)> value,
        Action<float,float> change, bool range, bool upper, float raw, WindowValue<bool> enabled)
    {
        if (!mount.AcceptsInput || enabled?.Read() == false || !float.IsFinite(raw)) return;
        var pair = value.Read();
        float next = scale.Snap(raw);
        if (!range || upper)
        {
            next = Math.Max(pair.Low, next);
            if (next != pair.High) change(pair.Low, next);
        }
        else
        {
            next = Math.Min(pair.High, next);
            if (next != pair.Low) change(next, pair.High);
        }
    }

    private static WindowElement MakeSlider(WindowValue<WindowSliderScale> scale, WindowValue<(float Low, float High)> value,
        Action<float,float> change, bool range, int width, WindowValue<bool> enabled, int hitHeight)
    {
        if (width <= 16 || hitHeight < 8) throw new ArgumentOutOfRangeException();
        if (value == null || change == null) throw new ArgumentNullException();
        return mount =>
        {
            var skin = mount.Skin;
            var hit = Image(mount.Root, null, Color.clear);
            hit.raycastTarget = true;
            int top = (hitHeight - 8) / 2;
            Image(Box(mount.Root, "Track", 0, top + 2, width, 4), skin.Track, skin.TrackColor);
            var fill = Box(mount.Root, "Fill", 0, top + 3, 0, 2);
            Image(fill, null, skin.FillColor);
            var track = mount.Root.gameObject.AddComponent<WindowSliderTrack>();
            track.Read = range ? value.Read : () => { float n = value.Read().High; return (n, n); };
            void Write(bool upper, float raw) => CommitSlider(mount, track.Scale, value, change, range, upper, raw, enabled);
            track.Write = Write;
            WindowSliderThumb Thumb(bool upper)
            {
                var rect = Box(mount.Root, "Thumb", 0, top, 16, 8);
                var face = Image(rect, skin.Thumb, Color.white);
                var control = rect.gameObject.AddComponent<WindowSliderThumb>();
                control.targetGraphic = face;
                SpriteStates(control, skin.ThumbHover, skin.ThumbHover);
                control.MoveThumb = direction =>
                {
                    var pair = value.Read();
                    Write(upper, track.Scale.Nudge(upper || !range ? pair.High : pair.Low, direction));
                };
                enabled?.Watch(mount, active =>
                {
                    control.interactable = active;
                    face.color = active ? Color.white : Color.gray;
                });
                return control;
            }
            track.Low = Thumb(false);
            if (range)
            {
                track.High = Thumb(true);
                track.Low.Partner = track.High;
                track.High.Partner = track.Low;
            }
            void Draw((float Low, float High) pair)
            {
                int Pixel(float v) => (int)Math.Round((width - 16) * Math.Clamp(track.Scale.Position(v), 0, 1));
                int a = range ? Pixel(pair.Low) : 0, b = Pixel(pair.High);
                ((RectTransform)track.Low.transform).anchoredPosition = new Vector2(range ? a : b, -top);
                if (range) ((RectTransform)track.High.transform).anchoredPosition = new Vector2(b, -top);
                float left = range ? 8 + a : 2;
                fill.anchoredPosition = new Vector2(left, -top - 3);
                fill.sizeDelta = new Vector2(Math.Max(0, 8 + b - left), 2);
            }
            mount.SetSize(new Vector2(width, hitHeight));
            scale.Watch(mount, bounds =>
            {
                if (bounds.Max <= bounds.Min) throw new ArgumentException("A slider needs a nonempty scale.");
                track.Scale = bounds;
                Draw(value.Read());
            });
            value.Watch(mount, Draw);
        };
    }
}
