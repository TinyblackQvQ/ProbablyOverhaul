using System;
using EPOOutline;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed class VanillaShopControl : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler
{
    private Action click;
    private Outlinable outline;
    private SpriteRenderer face;
    private Sprite normal, hover, pressed;
    private bool inside;
    private Func<bool> hold;
    private float pressedAt;

    internal static void Bind(GameObject target, Action click, SpriteRenderer face = null,
        Sprite normal = null, Sprite hover = null, Sprite pressed = null, Func<bool> hold = null)
    {
        var input = target.AddComponent<VanillaShopControl>();
        input.click = click;
        input.hold = hold;
        input.face = face;
        input.normal = normal;
        input.hover = hover;
        input.pressed = pressed;
        if (target.TryGetComponent<Interactable>(out var original) && !original.doNotOutline)
            input.outline = target.GetComponent<Outlinable>();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && (hold?.Invoke() != true || Time.unscaledTime - pressedAt >= .4f)) click?.Invoke();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        inside = true;
        SetSprite(hover);
        if (outline == null) return;
        outline.OutlineParameters.Color = new Color32(225, 209, 156, 255);
        outline.OutlineParameters.DilateShift = 1f;
        outline.OutlineParameters.BlurShift = 0f;
        outline.enabled = true;
    }

    public void OnPointerExit(PointerEventData eventData) => ClearOutline();
    private void OnDisable() => ClearOutline();
    public void OnPointerDown(PointerEventData data) { if (data.button == PointerEventData.InputButton.Left) { pressedAt = Time.unscaledTime; SetSprite(pressed); } }
    public void OnPointerUp(PointerEventData data) => SetSprite(inside ? hover : normal);
    private void SetSprite(Sprite sprite) { if (face != null && sprite != null) face.sprite = sprite; }
    private void ClearOutline() { inside = false; SetSprite(normal); if (outline != null) outline.enabled = false; }
}
