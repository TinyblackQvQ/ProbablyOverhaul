using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

public static partial class WindowUI
{
    /// <summary>A fixed rectangle measured from its parent's upper left, in canvas units.</summary>
    public static RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
    {
        var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent,false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x,-y); rect.sizeDelta = new Vector2(width,height);
        return rect;
    }
    public static Image Image(RectTransform parent, string name, Sprite sprite = null)
    {
        var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent,false);
        return Image(rect,sprite,Color.white);
    }
    public static Image Image(RectTransform slot, Sprite sprite, Color color)
    {
        var image = slot.gameObject.AddComponent<Image>();
        image.color = color;
        image.sprite = sprite;
        image.type = sprite != null && sprite.border != Vector4.zero ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
        image.raycastTarget = false;
        return image;
    }
    // A bounded panel or viewport receives pointer input across its full rectangle, including unpainted areas.
    public static void ReceivePointer(RectTransform surface)
    {
        if (!surface.TryGetComponent<Graphic>(out var face)) face = Image(surface, null, Color.clear);
        face.raycastTarget = true;
        face.canvasRenderer.cullTransparentMesh = false;
    }

    public static Button Button(Image face, Action onClick)
    {
        face.raycastTarget = true;
        return Button(face.rectTransform,face,onClick);
    }
    public static Button Button(RectTransform target, Image face, Action onClick)
    {
        if (face != null && face.color.a <= 0f) face.canvasRenderer.cullTransparentMesh = false;
        var control = target.GetComponent<Button>() ?? target.gameObject.AddComponent<Button>();
        control.targetGraphic = face;
        ProbablyOverhaul.Unity.WindowControls.Bind(control, onClick);
        return control;
    }
    public static TMP_FontAsset DefaultFont { get; internal set; }

    /// <summary>Return the preferred font, or the active scene's localized font, or TMP's fallback font.</summary>
    public static TMP_FontAsset ResolveFont(TMP_FontAsset preferred = null) =>
        preferred != null ? preferred : DefaultFont != null ? DefaultFont : TMP_Settings.defaultFontAsset;

    /// <summary>Attach the framework's text control to a sized slot in a template or a custom element.</summary>
    public static TextMeshProUGUI Label(RectTransform slot, TMP_FontAsset font, float size, TextAlignmentOptions alignment)
    {
        var text = slot.gameObject.AddComponent<TextMeshProUGUI>();
        var resolved = ResolveFont(font);
        if (resolved != null) text.font = resolved;
        text.fontSize = size; text.alignment = alignment; text.raycastTarget = false;
        return text;
    }
}
