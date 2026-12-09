using ProbablyOverhaul.Presentation;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ProbablyOverhaul.Unity;

public class MachinePanelSkin
{
    public Sprite LabelPlate, Vent, Flat;
    public Color LabelTint, LabelText, DisabledTint, DisabledText, SocketColor;
    public int PanelPadding { get; set; }
    public int IntakePadding { get; set; }
    public int ContentTop { get; set; }
    public int LabelHeight { get; set; }
    public int LabelSize { get; set; }
    public int LabelMinimumWidth { get; set; }
    public int IconMinimumWidth { get; set; }
    public int LabelPadding { get; set; }
    public int ButtonHeight { get; set; }
    public int ButtonSize { get; set; }
    public int ButtonPadding { get; set; }
    public int StackGap { get; set; }

    internal Vector2Int MeasureSection(int labelWidth, int contentTop, bool inset, int width, int height)
    {
        int border = inset ? 2 * IntakePadding : 0;
        return new Vector2Int(2 * PanelPadding + Math.Max(labelWidth, width + border), contentTop + height + PanelPadding + border);
    }
}

/// <summary>One row of machine panels, measured in canvas pixels. Each panel owns its child layout.</summary>
internal sealed class ShopMachinePanelRow
{
    private sealed class Part
    {
        internal RectTransform Backing, Frame, Label, Intake, Content, Separator, Rule;
        internal TMP_Text Title;
        internal int LabelWidth { get; set; }
        internal int Width { get; set; }
        internal int Height { get; set; }
        internal int FrameWidth { get; set; }
        internal int ContentTop { get; set; }
        internal bool FillHeight { get; set; }
        internal readonly List<Image> Vents = new();
    }

    private readonly RectTransform body;
    private readonly ShopViewResources art;
    private readonly MachinePanelSkin skin;
    private readonly List<Part> parts = new();
    private bool dirty;

    internal ShopMachinePanelRow(RectTransform body, ShopViewResources art)
    { this.body = body; this.art = art; skin = art.MachineSkin; }

    private static int Even(int value) => value + (value & 1);

    internal static void Place(RectTransform rect, int x, int y, int width, int height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static Image Graphic(Transform parent, string name, Sprite sprite, Color color, bool sliced = false)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.sprite = sprite;
        image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void StyleText(TMP_Text text, Color color, bool upper)
    {
        text.color = color;
        text.fontStyle = upper ? FontStyles.UpperCase : FontStyles.Normal;
        text.enableWordWrapping = false;
        text.enableAutoSizing = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.alignment = TextAlignmentOptions.Center;
    }

    internal RectTransform Add(string title, Sprite icon, bool intake, bool fillHeight = false)
    {
        var part = new Part { FillHeight = fillHeight };
        if (parts.Count != 0)
        {
            part.Separator = Graphic(body, "Separator", skin.Flat, art.WindowPanelColor).rectTransform;
            part.Rule = Graphic(part.Separator, "Rule", skin.Flat, art.WindowRuleColor).rectTransform;
        }
        part.Backing = Graphic(body, "Backing", skin.Flat, art.WindowPanelColor).rectTransform;
        part.Frame = Graphic(body, "Panel", art.WindowFrame, Color.white, true).rectTransform;
        if (title != null || icon != null)
        {
            part.Label = Graphic(part.Frame, "Nameplate", skin.LabelPlate, skin.LabelTint, true).rectTransform;
            if (icon != null)
            {
                int w = (int)icon.rect.width, h = (int)icon.rect.height;
                part.LabelWidth = Even(Math.Max(skin.IconMinimumWidth, w + 6));
                Place(Graphic(part.Label, "Symbol", icon, Color.white).rectTransform,
                    (part.LabelWidth - w) / 2, (skin.LabelHeight - h) / 2, w, h);
            }
            else
            {
                var text = part.Title = WindowUI.Text(part.Label, art.Font, title, skin.LabelSize, skin.LabelHeight);
                StyleText(text, skin.LabelText, true);
                part.LabelWidth = Even(Math.Max(skin.LabelMinimumWidth, Mathf.CeilToInt(text.preferredWidth) + 2 * skin.LabelPadding));
                Place(text.rectTransform, 0, 0, part.LabelWidth, skin.LabelHeight);
            }
        }
        if (intake) part.Intake = Graphic(part.Frame, "Intake", art.WindowIntake, Color.white, true).rectTransform;
        part.Content = new GameObject("Contents", typeof(RectTransform)).GetComponent<RectTransform>();
        part.Content.SetParent(intake ? part.Intake : part.Frame, false);
        parts.Add(part);
        dirty = true;
        return part.Content;
    }

    internal void SetTitle(int index, string title)
    {
        var part = parts[index];
        if (part.Title == null) return;
        part.Title.text = title;
        int width = Even(Math.Max(skin.LabelMinimumWidth, Mathf.CeilToInt(part.Title.preferredWidth) + 2 * skin.LabelPadding));
        if (width == part.LabelWidth) return;
        part.LabelWidth = width;
        Place(part.Title.rectTransform, 0, 0, width, skin.LabelHeight);
        dirty = true;
    }

    internal void Measure(int index, int width, int height)
    {
        var part = parts[index];
        if (part.Width == width && part.Height == height) return;
        part.Width = width;
        part.Height = height;
        dirty = true;
    }

    internal static Vector2 ArrangeCommands(ShopViewResources art, List<Button> buttons)
    {
        if (buttons == null || buttons.Count == 0) return Vector2.zero;
        var skin = art.MachineSkin;
        int width = skin.ButtonHeight;
        foreach (var button in buttons)
        {
            var text = button.GetComponentInChildren<TMP_Text>();
            text.font = art.Font;
            text.fontSize = skin.ButtonSize;
            StyleText(text, art.ButtonTextColor, false);
            width = Math.Max(width, Even(Mathf.CeilToInt(text.preferredWidth) + 2 * skin.ButtonPadding));
            button.image.sprite = art.ButtonNormal;
            button.image.type = Image.Type.Sliced;
            button.image.color = Color.white;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = art.ButtonHover, pressedSprite = art.ButtonPressed };
        }
        int height = 0;
        foreach (var button in buttons)
        {
            Place((RectTransform)button.transform, 0, height, width, skin.ButtonHeight);
            var text = button.GetComponentInChildren<TMP_Text>();
            int textWidth = Mathf.CeilToInt(text.preferredWidth);
            Place(text.rectTransform, (width - textWidth) / 2, 0, textWidth, skin.ButtonHeight);
            button.gameObject.AddComponent<MachineButtonPress>().Label = text.rectTransform;
            height += skin.ButtonHeight + skin.StackGap;
        }
        return new Vector2(width, Math.Max(0, height - skin.StackGap));
    }

    private void Vent(Part part, int index, int x, int y)
    {
        if (part.Vents.Count == index) part.Vents.Add(Graphic(part.Intake, "Vent", skin.Vent, Color.white));
        var vent = part.Vents[index];
        vent.enabled = true;
        Place(vent.rectTransform, x, y, part.Width, 3);
    }

    internal bool Arrange()
    {
        if (!dirty) return false;
        dirty = false;
        int height = 0, left = 0, pad = skin.PanelPadding;
        foreach (var part in parts)
        {
            part.ContentTop = part.Label == null ? pad : skin.ContentTop;
            var size = skin.MeasureSection(part.LabelWidth, part.ContentTop, part.Intake != null, part.Width, part.Height);
            part.FrameWidth = size.x;
            height = Math.Max(height, size.y);
        }
        foreach (var part in parts)
        {
            if (part.Separator != null)
            {
                Place(part.Separator, left++, 0, 1, height);
                Place(part.Rule, 0, 0, 1, height - pad);
            }
            int top = part.ContentTop, width = part.FrameWidth;
            Place(part.Backing, left, 0, width, height);
            Place(part.Frame, left, 0, width, height);
            if (part.Label != null) Place(part.Label, (width - part.LabelWidth) / 2, pad, part.LabelWidth, skin.LabelHeight);
            int innerHeight = height - top - pad;
            int inset = part.Intake == null ? 0 : skin.IntakePadding;
            int contentHeight = part.FillHeight ? innerHeight - 2 * inset : part.Height;
            int x = (width - 2 * pad - part.Width) / 2, y = (innerHeight - contentHeight) / 2;
            if (part.Intake == null) Place(part.Content, pad + x, top + y, part.Width, contentHeight);
            else
            {
                Place(part.Intake, pad, top, width - 2 * pad, innerHeight);
                Place(part.Content, x, y, part.Width, contentHeight);
                int count = 0;
                if (y >= 16)
                    for (int v = y - 8; v >= 7; v -= 4) Vent(part, count++, x, v);
                if (innerHeight - y - contentHeight >= 16)
                    for (int v = y + contentHeight + 5; v + 3 <= innerHeight - 7; v += 4) Vent(part, count++, x, v);
                for (int i = count; i < part.Vents.Count; i++) part.Vents[i].enabled = false;
            }
            left += width;
        }
        body.sizeDelta = new Vector2(left, height);
        return true;
    }
}

internal sealed class MachineButtonPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    internal RectTransform Label;
    private bool pressed;

    public void OnPointerDown(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || pressed || !GetComponent<Button>().IsInteractable()) return;
        pressed = true;
        Label.anchoredPosition += Vector2.down;
    }

    public void OnPointerUp(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left) ResetPosition();
    }
    private void OnDisable() => ResetPosition();
    private void ResetPosition()
    {
        if (!pressed) return;
        pressed = false;
        Label.anchoredPosition += Vector2.up;
    }
}
