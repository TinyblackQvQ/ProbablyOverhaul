using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

public static partial class WindowUI
{
    static readonly Color Backdrop = new Color(0.08f, 0.09f, 0.13f, 1);
    static readonly Color Control = new Color(0.18f, 0.23f, 0.30f, 1);
    public static GameObject Canvas(Transform parent, string name, bool useSceneBackdrop = false)
    {
        var root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(Image));
        root.transform.SetParent(parent, false);
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720);
        var backdrop = root.GetComponent<Image>();
        backdrop.color = useSceneBackdrop ? Color.clear : Backdrop;
        if (useSceneBackdrop) backdrop.canvasRenderer.cullTransparentMesh = false;
        return root;
    }
    public static RectTransform Stretch(Transform parent, string name)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero; return rect;
    }
    public static RectTransform Column(Transform parent, string name, float width, float height, bool centered = true)
    {
        var rect = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement)).GetComponent<RectTransform>();
        rect.SetParent(parent, false); rect.sizeDelta = new Vector2(width, height);
        if (centered) { rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f); rect.anchoredPosition = Vector2.zero; }
        var layout = rect.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 12; layout.childAlignment = TextAnchor.MiddleCenter; layout.childControlHeight = true;
        layout.childForceExpandHeight = false; layout.childControlWidth = true; layout.childForceExpandWidth = true;
        rect.GetComponent<LayoutElement>().preferredHeight = height;
        return rect;
    }
    public static GameObject Panel(Transform parent, string name)
    {
        var rect = Stretch(parent, name);
        rect.gameObject.AddComponent<Image>().color = Backdrop;
        return rect.gameObject;
    }
    public static TextMeshProUGUI Text(Transform parent, TMP_FontAsset font, string value, float size, float height)
    {
        var text = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false); text.font = font; text.text = value; text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center; text.raycastTarget = false;
        text.GetComponent<LayoutElement>().preferredHeight = height; return text;
    }
    public static void Image(Transform parent, Sprite sprite, float width, float height)
    {
        var image = new GameObject("Logo", typeof(RectTransform), typeof(Image), typeof(LayoutElement)).GetComponent<Image>();
        image.transform.SetParent(parent, false); image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;
        image.GetComponent<LayoutElement>().preferredHeight = height; image.GetComponent<LayoutElement>().preferredWidth = width;
    }
    public static Button Button(Transform parent, TMP_FontAsset font, string label, Action action)
    {
        var button = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement)).GetComponent<Button>();
        button.transform.SetParent(parent, false); button.GetComponent<Image>().color = Control;
        button.targetGraphic = button.GetComponent<Image>(); button.GetComponent<LayoutElement>().preferredHeight = 48;
        var text = Text(button.transform, font, label, 22, 48);
        var rect = (RectTransform)text.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        button.onClick.AddListener(() => action());
        return button;
    }
    public static Slider Slider(Transform parent, float value)
    {
        var slider = new GameObject("Volume", typeof(RectTransform), typeof(Image), typeof(Slider), typeof(LayoutElement)).GetComponent<Slider>();
        slider.transform.SetParent(parent, false); slider.GetComponent<Image>().color = Control;
        slider.GetComponent<LayoutElement>().preferredHeight = 38;
        var fill = Stretch(slider.transform, "Fill"); fill.gameObject.AddComponent<Image>().color = new Color(0.22f, 0.7f, 0.72f);
        slider.fillRect = fill; slider.targetGraphic = slider.GetComponent<Image>(); slider.value = value; return slider;
    }
    public static Toggle Toggle(Transform parent, TMP_FontAsset font, string label, bool value)
    {
        var toggle = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Toggle), typeof(LayoutElement)).GetComponent<Toggle>();
        toggle.transform.SetParent(parent, false); toggle.GetComponent<Image>().color = Control;
        toggle.GetComponent<LayoutElement>().preferredHeight = 48;
        var mark = Stretch(toggle.transform, "Mark"); mark.anchorMax = new Vector2(0.06f, 1);
        toggle.graphic = mark.gameObject.AddComponent<Image>(); toggle.graphic.color = new Color(0.22f, 0.7f, 0.72f);
        toggle.targetGraphic = toggle.GetComponent<Image>();
        var text = Text(toggle.transform, font, label, 20, 48);
        var rect = (RectTransform)text.transform; rect.anchorMin = new Vector2(0.08f, 0); rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        toggle.isOn = value; return toggle;
    }
}
