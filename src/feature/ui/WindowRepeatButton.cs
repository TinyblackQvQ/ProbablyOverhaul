using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

public static partial class WindowUI
{
    /// <summary>Apply one step on press, then repeat while the same pointer remains on the button.</summary>
    public static WindowElement RepeatButton(WindowCaption caption, Action step, WindowValue<bool> enabled,
        int width, int height, float fontSize = 7, float delay = .4f, float interval = .11f)
    {
        if (caption == null || step == null) throw new ArgumentNullException();
        if (width <= 0 || height <= 0 || !(delay > 0) || !(interval > 0) ||
            !float.IsFinite(delay) || !float.IsFinite(interval)) throw new ArgumentOutOfRangeException();
        return mount =>
        {
            var face = Image(mount.Root, mount.Skin.Button, Color.white);
            var button = mount.Root.gameObject.AddComponent<WindowRepeatInput>();
            BindInput(mount, face, step, enabled);
            button.CanRepeat = () => mount.AcceptsInput && (enabled?.Read() ?? true);
            button.Step = step;
            button.Delay = delay;
            button.Interval = interval;
            SpriteStates(button, mount.Skin.ButtonHover, mount.Skin.ButtonPressed);
            var label = ControlLabel(mount, mount.Root, fontSize, mount.Skin.ButtonText, TextAlignmentOptions.Center);
            caption.Watch(mount, text => label.text = text);
            enabled?.Watch(mount, active => label.alpha = active ? 1f : .45f);
            mount.SetSize(new Vector2(width, height));
        };
    }
}

internal sealed class WindowRepeatInput : Button
{
    internal Func<bool> CanRepeat { get; set; }
    internal Action Step { get; set; }
    internal float Delay { get; set; }
    internal float Interval { get; set; }
    private int? pointer;
    private Coroutine repeating;

    public override void OnPointerDown(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || pointer.HasValue || !IsInteractable() || !CanRepeat()) return;
        base.OnPointerDown(data);
        pointer = data.pointerId;
        onClick.Invoke();
        if (pointer.HasValue && isActiveAndEnabled && CanRepeat()) repeating = StartCoroutine(Repeat());
    }

    private IEnumerator Repeat()
    {
        float next = Time.unscaledTime + Delay;
        while (pointer.HasValue && IsInteractable() && CanRepeat())
        {
            if (Time.unscaledTime >= next)
            {
                Step();
                next = Time.unscaledTime + Interval;
            }
            yield return null;
        }
        repeating = null;
    }

    // Button.OnSubmit still handles keyboard activation. The pointer already stepped on press.
    public override void OnPointerClick(PointerEventData data) { }
    public override void OnPointerUp(PointerEventData data)
    {
        base.OnPointerUp(data);
        if (data.button == PointerEventData.InputButton.Left && pointer == data.pointerId) Cancel();
    }
    public override void OnPointerExit(PointerEventData data)
    {
        base.OnPointerExit(data);
        if (pointer == data.pointerId) Cancel();
    }
    protected override void OnDisable() { Cancel(); base.OnDisable(); }
    private void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
    private void Cancel()
    {
        pointer = null;
        if (repeating != null) StopCoroutine(repeating);
        repeating = null;
    }
}
