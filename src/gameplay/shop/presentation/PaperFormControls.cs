using System;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>The shop's paper window, layout and input controls. Obtain the active skin from UnityShopScene.PaperForm.</summary>
public sealed class PaperFormControls
{
    internal PaperFormControls() { }
    internal ShopPanelArtwork Frame, Label, Toggle, Scroll, Button, Input, Remove;
    internal Action<Selectable> StyleClose, StyleButton, StyleToggle, StyleBar, StyleInput, StyleRemove;
    internal Action<TMP_InputField> StyleEditor;
    internal ScrollRect.ScrollbarVisibility ScrollVisibility;
    internal Toggle.ToggleTransition ToggleTransition;
    internal float ScrollbarSpacing { get; set; }
    internal float Elasticity { get; set; }
    internal float PreferredButtonWidth { get; set; }
    internal Color Accepted, Rejected;

    /// <summary>Mount a draggable, dismissible paper surface for a window. Size is in the 1920-wide reference layout.</summary>
    public (RectTransform Surface, RectTransform Body, TMP_Text Title) Create(WindowHost host, IWindow window, Vector2 size)
    {
        var scene = (IUnityWindowScene)host.Scene;
        var parts = Frame.Build(scene.WindowRoot);
        var surface = parts[0];
        surface.sizeDelta = size;
        surface.anchoredPosition = Vector2.zero;
        surface.gameObject.AddComponent<PaperWindowLayout>().Bind(surface,scene.WindowRoot,1920);
        WindowInput.BindSurface(surface,window);
        var handle = Frame.Slot(parts,"drag");
        WindowUI.ReceivePointer(handle);
        var drag = handle.gameObject.AddComponent<ShopPaperDrag>();
        drag.Focus = () => host.Focus(window);
        drag.Target = surface;
        var close = WindowUI.Button(Frame.Slot(parts,"close").GetComponent<Image>(), () => host.Close(window));
        StyleClose(close);
        return (surface,Frame.Slot(parts,"content"),Frame.Slot(parts,"title").GetComponent<TMP_Text>());
    }

    public ScrollRect AddScroll(RectTransform parent, float height)
    {
        var parts = Scroll.Build(parent);
        var scroll = Scroll.BindScroll(parts, Scroll.Slot(parts,"content"));
        StyleBar(scroll.verticalScrollbar);
        scroll.elasticity = Elasticity;
        scroll.verticalScrollbarVisibility = ScrollVisibility;
        scroll.verticalScrollbarSpacing = ScrollbarSpacing;
        var size = Size(parts[0]);
        size.preferredHeight = height;
        size.flexibleWidth = 1;
        return scroll;
    }

    public TMP_Text AddLabel(RectTransform parent) => Label.Slot(Label.Build(parent),"text").GetComponent<TMP_Text>();

    internal static void RefreshFont(ShopPanelArtwork template,string slot,TMP_Text text) =>
        template.Layers[template.Slots[slot]].Caption.Value.RefreshFont(text);

    public Button AddButton(RectTransform parent,string text,Action click,out TMP_Text label)
    {
        var parts = Button.Build(parent);
        var button = WindowUI.Button(Button.Slot(parts,"button").GetComponent<Image>(),click);
        StyleButton(button);
        label = Button.Slot(parts,"text").GetComponent<TMP_Text>();
        label.text = text;
        return button;
    }

    public Button AddRemove(RectTransform parent, Action click)
    {
        var parts = Remove.Build(parent);
        var button = WindowUI.Button(Remove.Slot(parts,"face").GetComponent<Image>(), click);
        StyleRemove(button);
        return button;
    }

    public Toggle AddToggle(RectTransform parent,string caption,Action<bool> changed,out TMP_Text label)
    {
        var parts = Toggle.Build(parent);
        var toggle = parts[0].gameObject.AddComponent<Toggle>();
        WindowUI.ReceivePointer(parts[0]);
        toggle.targetGraphic = Toggle.Slot(parts,"face").GetComponent<Graphic>();
        toggle.graphic = Toggle.Slot(parts,"mark").GetComponent<Graphic>();
        toggle.toggleTransition = ToggleTransition;
        StyleToggle(toggle);
        label = Toggle.Slot(parts,"text").GetComponent<TMP_Text>();
        label.text = caption;
        if (changed != null) toggle.onValueChanged.AddListener(value => changed(value));
        return toggle;
    }

    /// <summary>Creates a text editor. Subscribe to the returned field's onEndEdit to commit an edited name.</summary>
    public TMP_InputField AddInput(RectTransform parent,string name,string placeholder)
    {
        var parts = Input.Build(parent);
        parts[0].gameObject.SetActive(false);
        var field = Input.Slot(parts,"field").gameObject.AddComponent<TMP_InputField>();
        field.textViewport = Input.Slot(parts,"viewport");
        field.textComponent = Input.Slot(parts,"text").GetComponent<TMP_Text>();
        field.placeholder = Input.Slot(parts,"placeholder").GetComponent<TMP_Text>();
        ((TMP_Text)field.placeholder).text = placeholder;
        field.targetGraphic = Input.Slot(parts,"face").GetComponent<Graphic>();
        field.targetGraphic.raycastTarget = true;
        StyleInput(field);
        StyleEditor(field);
        field.SetTextWithoutNotify(name);
        parts[0].gameObject.SetActive(true);
        return field;
    }

    public static RectTransform Row(RectTransform parent,string name,float spacing,TextAnchor align) =>
        Group<HorizontalLayoutGroup>(parent,name,spacing,align);

    public static RectTransform Group<T>(RectTransform parent,string name,float spacing,TextAnchor align)
        where T : HorizontalOrVerticalLayoutGroup
    {
        var rect = WindowUI.Box(parent,name,0,0,0,0);
        var group = rect.gameObject.AddComponent<T>();
        group.spacing = spacing;
        group.childAlignment = align;
        group.childControlWidth = group.childControlHeight = true;
        group.childForceExpandWidth = group.childForceExpandHeight = false;
        return rect;
    }

    internal static LayoutElement Size(RectTransform rect) =>
        rect.TryGetComponent<LayoutElement>(out var size) ? size : rect.gameObject.AddComponent<LayoutElement>();

    public static void Space(RectTransform parent) => Size(WindowUI.Box(parent,"Flexible space",0,0,0,0)).flexibleWidth=1;
}
