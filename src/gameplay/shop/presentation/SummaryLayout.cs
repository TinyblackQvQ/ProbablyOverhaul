using System;
using System.Collections.Generic;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

// A layout cursor for one independently mounted report page.
internal sealed class SummaryLayout
{
    private readonly Stack<RectTransform> containers = new();
    internal RectTransform CurrentContainer => containers.Peek();
    internal ShopViewResources Skin { get; }
    internal SummaryLayout(ShopViewResources skin, RectTransform parent)
    {
        Skin = skin;
        containers.Push(parent);
    }
    internal Sprite Art(string name) => Skin.Assets?.GetSprite(new ResourceId("ps","sprite","summary/" + name));
    internal void BeginRow(float gap = 4, TextAnchor alignment = TextAnchor.UpperLeft) =>
        Group<HorizontalLayoutGroup>("row",gap,alignment);
    internal void BeginColumn(float gap = 4, TextAnchor alignment = TextAnchor.UpperLeft) =>
        Group<VerticalLayoutGroup>("column",gap,alignment);
    private void Group<T>(string name, float gap, TextAnchor alignment) where T : HorizontalOrVerticalLayoutGroup
    {
        var rect = RunSummaryWidgets.Rect(CurrentContainer,name);
        var group = rect.gameObject.AddComponent<T>();
        group.childAlignment = alignment;
        group.spacing = gap;
        group.childControlWidth = group.childControlHeight = true;
        group.childForceExpandWidth = group.childForceExpandHeight = false;
        containers.Push(rect);
    }
    internal void End() => containers.Pop();
    internal void BeginPanel(float width,float height,TextAnchor alignment,float padding = 8,float gap = 4)
    {
        Group<VerticalLayoutGroup>("panel",gap,alignment);
        Plate(CurrentContainer,Art("panel"));
        RunSummaryWidgets.Padding(CurrentContainer,(int)padding,(int)padding);
        var size = RunSummaryWidgets.Size(CurrentContainer);
        size.minWidth = size.preferredWidth = width;
        size.minHeight = size.preferredHeight = height;
    }
    internal static Image Plate(RectTransform rect,Sprite sprite)
    {
        var image = WindowUI.Image(rect,sprite,Color.white);
        image.type = sprite && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        image.raycastTarget = false;
        return image;
    }
    internal void AddFlexibleSpace()
    {
        var space = RunSummaryWidgets.Rect(CurrentContainer,"space");
        RunSummaryWidgets.Size(space).flexibleWidth = 1;
    }
    internal void AddSeparator()
    {
        var line = RunSummaryWidgets.Rect(CurrentContainer,"line");
        var sprite = Art("seperator");
        Plate(line,sprite);
        var size = RunSummaryWidgets.Size(line);
        size.minHeight = size.preferredHeight = 2;
        size.flexibleWidth = 1;
    }
    internal TextMeshProUGUI Text(RectTransform rect,string value,float size,Color color,bool heading=false)
    {
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = (heading ? Skin.TradeTablet?.Heading?.Invoke() : Skin.TradeTablet?.Regular?.Invoke()) ?? Skin.Font;
        label.text = value ?? "";
        label.fontSize = size;
        label.color = color;
        label.enableAutoSizing = false;
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.Left;
        return label;
    }
    internal Button AddButton(string value,Action action)
    {
        var rect = RunSummaryWidgets.Rect(CurrentContainer,"button");
        var normal = Art("gen_button_2x_n") ?? Skin.ButtonNormal;
        var fill = Plate(rect,normal);
        var size = RunSummaryWidgets.Size(rect);
        var face = RunSummaryWidgets.Rect(rect,"caption");
        face.anchorMin = face.anchorMax = face.pivot = new Vector2(.5f,.5f);
        var caption = Text(face,value,24,RunSummaryWidgets.Teal,true);
        caption.enableWordWrapping = false;
        caption.alignment = TextAlignmentOptions.Center;
        face.sizeDelta = new Vector2(caption.preferredWidth,caption.preferredHeight);
        size.minWidth = size.preferredWidth = Mathf.Max(120,Mathf.Ceil(caption.preferredWidth) + 24);
        size.minHeight = size.preferredHeight = 48;
        return Click(rect,fill,action,Art("gen_button_2x_h") ?? Skin.ButtonHover,Art("gen_button_2x_p") ?? Skin.ButtonPressed);
    }
    internal static Button Click(RectTransform rect,Image fill,Action action,Sprite hover,Sprite pressed)
    {
        var button = rect.gameObject.AddComponent<Button>();
        fill.raycastTarget = true;
        button.targetGraphic = fill;
        button.transition = Selectable.Transition.SpriteSwap;
        button.spriteState = new SpriteState { highlightedSprite=hover, selectedSprite=hover, pressedSprite=pressed };
        button.onClick.AddListener(() => action());
        return button;
    }
}
