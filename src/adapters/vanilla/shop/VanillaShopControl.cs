using System;
using EPOOutline;
using ProbablyOverhaul.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed class VanillaShopControl : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler
{
    private Outlinable outline;
    private SpriteRenderer face;
    private Sprite normal, hover, pressed;
    private bool inside;

    internal static void Bind(GameObject target, Action click)
    {
        Style(target);
        SceneControlInput.Bind(target, new SceneControl(click));
    }

    internal static GameObject Style(GameObject target, SpriteRenderer face = null,
        Sprite normal = null, Sprite hover = null, Sprite pressed = null)
    {
        var input = target.AddComponent<VanillaShopControl>();
        input.face = face;
        input.normal = normal;
        input.hover = hover;
        input.pressed = pressed;
        if (target.TryGetComponent<Interactable>(out var original) && !original.doNotOutline)
            input.outline = target.GetComponent<Outlinable>();
        return target;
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
    public void OnPointerDown(PointerEventData data) { if (data.button == PointerEventData.InputButton.Left) SetSprite(pressed); }
    public void OnPointerUp(PointerEventData data) => SetSprite(inside ? hover : normal);
    private void SetSprite(Sprite sprite) { if (face != null && sprite != null) face.sprite = sprite; }
    private void ClearOutline() { inside = false; SetSprite(normal); if (outline != null) outline.enabled = false; }
}
