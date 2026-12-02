using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyOverhaul.Presentation;

/// <summary>A scene target chooses its gesture when the press starts. The input host owns timing and cancellation.</summary>
public sealed class SceneControl
{
    private static readonly Func<bool> AlwaysHold = () => true;
    public Action OnConfirm { get; }
    public Func<bool> RequireHold { get; }
    public float HoldDuration { get; }

    public SceneControl(Action onConfirm, bool requireHold, float holdDuration = 1.25f)
        : this(onConfirm, requireHold ? AlwaysHold : null, holdDuration) { }

    public SceneControl(Action onConfirm, Func<bool> requireHold = null, float holdDuration = 1.25f)
    {
        OnConfirm = onConfirm ?? throw new ArgumentNullException(nameof(onConfirm));
        if (!(holdDuration > 0) || float.IsInfinity(holdDuration)) throw new ArgumentOutOfRangeException(nameof(holdDuration));
        RequireHold = requireHold;
        HoldDuration = holdDuration;
    }
}

public sealed class SceneControlInput : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    private SceneControl action;
    private Action<float?> showProgress;
    private float pressedAt;
    private int? pointer;
    private Coroutine animation;

    public static SceneControlInput Bind(GameObject target, SceneControl action, Action<float?> showProgress = null)
    {
        if (!target) throw new ArgumentNullException(nameof(target));
        if (action == null) throw new ArgumentNullException(nameof(action));
        if (!target.TryGetComponent<SceneControlInput>(out var input)) input = target.AddComponent<SceneControlInput>();
        input.Cancel();
        input.action = action;
        input.showProgress = showProgress;
        return input;
    }

    internal void Unbind(SceneControl owner)
    {
        if (action != owner) return;
        Cancel();
        action = null;
        showProgress = null;
    }

    public void OnPointerDown(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left) Begin(data.pointerId);
    }

    internal void Begin(int id)
    {
        if (pointer.HasValue || !isActiveAndEnabled || action == null) return;
        if (action.RequireHold?.Invoke() != true) { action.OnConfirm(); return; }
        pointer = id;
        pressedAt = Time.unscaledTime;
        if (showProgress != null) animation = StartCoroutine(Animate());
    }

    private IEnumerator Animate()
    {
        while (pointer.HasValue)
        {
            showProgress(Mathf.Clamp01((Time.unscaledTime - pressedAt) / action.HoldDuration));
            yield return null;
        }
    }

    public void OnPointerUp(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || pointer != data.pointerId) return;
        var hit = data.pointerCurrentRaycast.gameObject;
        if (hit && hit.transform.IsChildOf(transform)) End(data.pointerId);
        else Cancel();
    }

    internal void End(int id)
    {
        if (pointer != id) return;
        bool complete = Time.unscaledTime - pressedAt >= action.HoldDuration;
        Cancel();
        if (complete) action.OnConfirm();
    }

    public void OnPointerExit(PointerEventData data) { if (pointer == data.pointerId) Cancel(); }
    private void OnDisable() => Cancel();
    private void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
    internal void Cancel(int id) { if (pointer == id) Cancel(); }
    private void Cancel()
    {
        if (!pointer.HasValue) return;
        pointer = null;
        if (animation != null) StopCoroutine(animation);
        animation = null;
        showProgress?.Invoke(null);
    }
}
