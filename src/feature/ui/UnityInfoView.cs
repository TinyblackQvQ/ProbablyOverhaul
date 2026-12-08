using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

/// <summary>Retains uGUI controls for one mounted declaration. The caller owns the root and its lifetime.</summary>
public class UnityInfoView
{
    private readonly RectTransform root;
    private readonly TMP_FontAsset font;
    private readonly Color foreground;
    private readonly float defaultFontSize;
    private readonly UiTextAlignment defaultAlignment;
    private readonly AssetCatalog assets;
    private Node child;

    public UnityInfoView(RectTransform root, TMP_FontAsset font, Color foreground,
        float defaultFontSize = 16, UiTextAlignment defaultAlignment = UiTextAlignment.Center, AssetCatalog assets = null)
    {
        this.root = root;
        this.font = font;
        this.foreground = foreground;
        this.defaultFontSize = defaultFontSize > 0 ? defaultFontSize : 16;
        this.defaultAlignment = defaultAlignment;
        this.assets = assets;
        Configure(root.gameObject.AddComponent<VerticalLayoutGroup>(), expandWidth: true);
    }

    public void Show(ItemInfoEntry entry) => child = ShowNode(root, 0, child, entry, insideSplitRow: false);

    private TextAlignmentOptions ResolveAlignment(UiTextAlignment alignment) =>
        (alignment == UiTextAlignment.Inherit ? defaultAlignment : alignment) switch
        {
            UiTextAlignment.Left => TextAlignmentOptions.MidlineLeft,
            UiTextAlignment.Right => TextAlignmentOptions.MidlineRight,
            _ => TextAlignmentOptions.Center
        };

    private Node ShowNode(RectTransform parent, int index, Node node, ItemInfoEntry entry, bool insideSplitRow)
    {
        if (node != null && node.Entry.HasSameOutput(entry)) return node;
        var style = (UiStyle)entry.Presentation;
        if (node == null || node.Entry.Presentation != style)
        {
            node?.Remove();
            node = new Node(NewChild(parent, "Info control"));
            node.Root.SetSiblingIndex(index);
            bool split = style == UiStyle.SplitRow;
            if (style == UiStyle.Row || style == UiStyle.Column || split)
            {
                bool column = style == UiStyle.Column;
                HorizontalOrVerticalLayoutGroup layout = column ? node.Root.gameObject.AddComponent<VerticalLayoutGroup>()
                    : node.Root.gameObject.AddComponent<HorizontalLayoutGroup>();
                Configure(layout, expandWidth: column);
                layout.spacing = split ? 8 : 4;
                layout.childAlignment = column ? TextAnchor.UpperLeft : (split ? TextAnchor.MiddleLeft : TextAnchor.MiddleLeft);
                node.GroupLayout = layout;
                node.Children = new List<Node>();
            }
            else if (style == UiStyle.Box)
            {
                node.BoxBackground = node.Root.gameObject.AddComponent<Image>();
                node.BoxBackground.raycastTarget = false;
                node.BoxLayout = node.Root.gameObject.AddComponent<HorizontalLayoutGroup>();
                Configure(node.BoxLayout, expandWidth: false);
                node.BoxLayout.childAlignment = TextAnchor.MiddleLeft;
                node.BoxLayout.spacing = 0f;
                node.BoxSize = node.Root.gameObject.AddComponent<LayoutElement>();
                var accentRect = NewChild(node.Root, "Accent");
                accentRect.anchorMin = Vector2.zero;
                accentRect.anchorMax = new Vector2(0f, 1f);
                accentRect.pivot = new Vector2(0f, 0.5f);
                accentRect.offsetMin = Vector2.zero;
                accentRect.offsetMax = new Vector2(3f, 0f);
                var accentIgnore = accentRect.gameObject.AddComponent<LayoutElement>();
                accentIgnore.ignoreLayout = true;
                node.BoxAccentRect = accentRect;
                node.BoxAccent = accentRect.gameObject.AddComponent<Image>();
                node.BoxAccent.raycastTarget = false;
                node.Children = new List<Node>();
            }
            else if (style == UiStyle.Spacer)
            {
                node.SpacerSize = node.Root.gameObject.AddComponent<LayoutElement>();
                node.SpacerSize.flexibleWidth = 0f;
                node.SpacerSize.flexibleHeight = 0f;
            }
            else if (style == UiStyle.ProgressBar)
            {
                node.ProgressSize = node.Root.gameObject.AddComponent<LayoutElement>();
                node.ProgressSize.minWidth = 24;
                node.ProgressSize.preferredWidth = 72;
                node.ProgressSize.flexibleWidth = 1;
                node.ProgressSize.minHeight = node.ProgressSize.preferredHeight = 10;
                node.BorderImage = node.Root.gameObject.AddComponent<Image>();
                node.BorderImage.raycastTarget = false;
                node.BorderImage.color = Color.clear;
                node.TrackRect = NewChild(node.Root, "Track");
                node.TrackRect.anchorMin = new Vector2(0, .5f);
                node.TrackRect.anchorMax = new Vector2(1, .5f);
                node.TrackRect.sizeDelta = new Vector2(0, 6);
                node.TrackImage = AddImage(node.TrackRect, new Color(foreground.r, foreground.g, foreground.b, .2f));
                node.FillArea = NewChild(node.TrackRect, "FillArea");
                node.FillArea.anchorMin = Vector2.zero;
                node.FillArea.anchorMax = Vector2.one;
                node.FillArea.offsetMin = node.FillArea.offsetMax = Vector2.zero;
                node.Fill = NewChild(node.FillArea, "Fill");
                node.FillImage = AddImage(node.Fill, foreground);
            }
            else if (style == UiStyle.Icon)
            {
                node.IconSize = node.Root.gameObject.AddComponent<LayoutElement>();
                node.Icon = node.Root.gameObject.AddComponent<Image>();
                node.Icon.preserveAspect = true;
                node.Icon.raycastTarget = false;
            }
            else
            {
                node.Label = node.Root.gameObject.AddComponent<TextMeshProUGUI>();
                node.Label.font = font;
                node.Label.fontSize = defaultFontSize;
                node.Label.color = foreground;
                node.Label.alignment = ResolveAlignment(UiTextAlignment.Inherit);
                node.Label.richText = false;
                node.Label.raycastTarget = false;
                if (insideSplitRow)
                {
                    var flex = node.Root.gameObject.AddComponent<LayoutElement>();
                    flex.flexibleWidth = index == 0 ? 1 : 0;
                    node.TextSize = flex;
                }
            }
        }
        if (style == UiStyle.Box && entry.Content is UiBoxContent box)
        {
            node.BoxBackground.color = box.Style.Background;
            node.BoxLayout.padding = new RectOffset(box.Style.PadLeft, box.Style.PadRight, box.Style.PadTop, box.Style.PadBottom);
            node.BoxLayout.childForceExpandWidth = box.Style.ExpandWidth;
            node.BoxSize.minWidth = box.Style.MinWidth;
            node.BoxSize.minHeight = box.Style.MinHeight;
            node.BoxSize.flexibleWidth = box.Style.ExpandWidth ? 1f : 0f;
            if (box.Style.LeftAccent is { } accent)
            {
                node.BoxAccentRect.gameObject.SetActive(true);
                node.BoxAccentRect.offsetMax = new Vector2(box.Style.LeftAccentWidth, 0f);
                node.BoxAccent.color = accent;
            }
            else
            {
                node.BoxAccentRect.gameObject.SetActive(false);
            }
            if (node.Children.Count == 0) node.Children.Add(null);
            node.Children[0] = ShowNode(node.Root, 1, node.Children[0], box.Child.Entry, insideSplitRow: false);
        }
        else if (style == UiStyle.Spacer && entry.Content is UiSpacerSize size)
        {
            node.SpacerSize.minWidth = node.SpacerSize.preferredWidth = size.Width;
            node.SpacerSize.minHeight = node.SpacerSize.preferredHeight = size.Height;
        }
        else if (node.Children != null)
        {
            var values = entry.Content is UiGroupContent group
                ? group.Children
                : (IReadOnlyList<UiNode>)entry.Content;
            if (node.GroupLayout != null && entry.Content is UiGroupContent g)
            {
                node.GroupLayout.spacing = g.Spacing;
                if (style == UiStyle.Row)
                    node.GroupLayout.childAlignment = g.CenterVertically ? TextAnchor.MiddleLeft : TextAnchor.UpperLeft;
            }
            while (node.Children.Count > values.Count)
            {
                int last = node.Children.Count - 1;
                node.Children[last].Remove();
                node.Children.RemoveAt(last);
            }
            bool childSplit = style == UiStyle.SplitRow;
            for (int i = 0; i < values.Count; i++)
            {
                if (i == node.Children.Count) node.Children.Add(null);
                node.Children[i] = ShowNode(node.Root, i, node.Children[i], values[i].Entry, childSplit);
            }
        }
        else if (node.Fill != null)
        {
            var gauge = entry.Gauge.Value;
            if (entry.Content is UiProgressStyle barStyle)
            {
                node.ProgressSize.minWidth = node.ProgressSize.preferredWidth = barStyle.Width;
                node.ProgressSize.flexibleWidth = 0f;
                node.ProgressSize.minHeight = node.ProgressSize.preferredHeight = barStyle.Height;
                if (barStyle.BorderColor is { } border)
                {
                    node.BorderImage.color = border;
                    node.TrackRect.anchorMin = Vector2.zero;
                    node.TrackRect.anchorMax = Vector2.one;
                    node.TrackRect.offsetMin = new Vector2(2f, 2f);
                    node.TrackRect.offsetMax = new Vector2(-2f, -2f);
                    node.FillArea.offsetMin = new Vector2(2f, 2f);
                    node.FillArea.offsetMax = new Vector2(-2f, -2f);
                }
                else
                {
                    node.BorderImage.color = Color.clear;
                    node.TrackRect.anchorMin = new Vector2(0f, .5f);
                    node.TrackRect.anchorMax = new Vector2(1f, .5f);
                    node.TrackRect.sizeDelta = new Vector2(0f, barStyle.Height);
                    node.FillArea.offsetMin = node.FillArea.offsetMax = Vector2.zero;
                }
                node.TrackImage.color = barStyle.TrackColor;
                node.FillImage.color = barStyle.FillColor;
            }
            node.Fill.anchorMax = new Vector2(Mathf.Clamp01((float)(gauge.Value / gauge.Maximum)), 1);
        }
        else if (node.Icon != null)
        {
            var icon = entry.Content as UiIcon;
            Sprite sprite = icon?.Sprite ?? (icon?.SpriteId is { } id ? assets?.GetSprite(id) : null);
            node.Icon.sprite = sprite;
            node.Icon.color = icon != null ? (Color)icon.Tint : Color.white;
            node.Icon.enabled = sprite != null;
            float w = icon?.Width ?? 0f, h = icon?.Height ?? 0f;
            node.IconSize.minWidth = node.IconSize.preferredWidth = sprite != null ? w : 0f;
            node.IconSize.minHeight = node.IconSize.preferredHeight = sprite != null ? h : 0f;
            node.IconSize.flexibleWidth = node.IconSize.flexibleHeight = 0f;
        }
        else
        {
            var textStyle = entry.Content as UiTextStyle ?? (entry.Content as UiStyledText)?.Style;
            var effect = (entry.Content as UiStyledText)?.Effect ?? entry.Content as ITextEffect;
            node.Label.richText = textStyle?.RichText ?? false;
            node.Label.fontSize = textStyle is { FontSize: > 0 } ? textStyle.FontSize : defaultFontSize;
            node.Label.color = textStyle?.Color ?? foreground;
            node.Label.fontStyle = textStyle?.Bold == true ? FontStyles.Bold : FontStyles.Normal;
            node.Label.alignment = ResolveAlignment(textStyle?.Alignment ?? UiTextAlignment.Inherit);
            node.Label.enableWordWrapping = textStyle?.WordWrap ?? true;
            TextPlayback.Show(node.Label, entry.Text, effect);
            if (!insideSplitRow && textStyle != null &&
                (textStyle.MinWidth > 0f || textStyle.PreferredWidth >= 0f || textStyle.MaxWidth > 0f))
            {
                node.TextSize ??= node.Root.gameObject.AddComponent<LayoutElement>();
                node.TextSize.minWidth = textStyle.MinWidth > 0f ? textStyle.MinWidth : -1f;
                if (textStyle.PreferredWidth >= 0f)
                {
                    node.TextSize.preferredWidth = textStyle.PreferredWidth;
                }
                else if (textStyle.MaxWidth > 0f)
                {
                    float pref = node.Label.GetPreferredValues(node.Label.text).x;
                    node.TextSize.preferredWidth = Mathf.Min(pref, textStyle.MaxWidth);
                }
                else
                {
                    node.TextSize.preferredWidth = -1f;
                }
            }
            else if (!insideSplitRow && node.TextSize != null)
            {
                node.TextSize.minWidth = -1f;
                node.TextSize.preferredWidth = -1f;
            }
        }
        node.Entry = entry;
        return node;
    }

    private static RectTransform NewChild(RectTransform parent, string name)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        return rect;
    }

    private static Image AddImage(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Configure(HorizontalOrVerticalLayoutGroup layout, bool expandWidth)
    {
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = expandWidth;
        layout.childForceExpandHeight = false;
        layout.childAlignment = TextAnchor.MiddleCenter;
    }

    private sealed class Node
    {
        internal readonly RectTransform Root;
        internal ItemInfoEntry Entry;
        internal TMP_Text Label;
        internal LayoutElement TextSize;
        internal RectTransform TrackRect, FillArea, Fill, BoxAccentRect;
        internal Image BorderImage, TrackImage, FillImage, BoxBackground, BoxAccent;
        internal LayoutElement ProgressSize, BoxSize, SpacerSize;
        internal HorizontalOrVerticalLayoutGroup GroupLayout, BoxLayout;
        internal Image Icon;
        internal LayoutElement IconSize;
        internal List<Node> Children;
        internal Node(RectTransform root) { Root = root; }
        internal void Remove()
        {
            Root.gameObject.SetActive(false);
            Root.SetParent(null, false);
            Object.Destroy(Root.gameObject);
        }
    }
}
