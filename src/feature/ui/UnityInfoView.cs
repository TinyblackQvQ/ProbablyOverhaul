using System.Collections.Generic;
using ProbablyOverhaul.Items;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

/// <summary>Retains uGUI controls for one mounted declaration. The caller owns the root and its lifetime.</summary>
internal sealed class UnityInfoView
{
    private readonly RectTransform root;
    private readonly TMP_FontAsset font;
    private readonly Color foreground;
    private readonly float defaultFontSize;
    private readonly UiTextAlignment defaultAlignment;
    private Node child;

    internal UnityInfoView(RectTransform root, TMP_FontAsset font, Color foreground,
        float defaultFontSize = 16, UiTextAlignment defaultAlignment = UiTextAlignment.Center)
    {
        this.root = root;
        this.font = font;
        this.foreground = foreground;
        this.defaultFontSize = defaultFontSize > 0 ? defaultFontSize : 16;
        this.defaultAlignment = defaultAlignment;
        Configure(root.gameObject.AddComponent<VerticalLayoutGroup>(), expandWidth: true);
    }

    internal void Show(ItemInfoEntry entry) => child = ShowNode(root, 0, child, entry, insideSplitRow: false);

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
                if (split) layout.childAlignment = TextAnchor.MiddleLeft;
                node.Children = new List<Node>();
            }
            else if (style == UiStyle.ProgressBar)
            {
                var size = node.Root.gameObject.AddComponent<LayoutElement>();
                size.minWidth = 24;
                size.preferredWidth = 72;
                size.flexibleWidth = 1;
                size.minHeight = size.preferredHeight = 10;
                var track = NewChild(node.Root, "Track");
                track.anchorMin = new Vector2(0, .5f);
                track.anchorMax = new Vector2(1, .5f);
                track.sizeDelta = new Vector2(0, 6);
                AddImage(track, new Color(foreground.r, foreground.g, foreground.b, .2f));
                node.Fill = NewChild(track, "Fill");
                AddImage(node.Fill, foreground);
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
                }
            }
        }
        if (node.Children != null)
        {
            var values = (IReadOnlyList<UiNode>)entry.Content;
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
            node.Fill.anchorMax = new Vector2(Mathf.Clamp01((float)(gauge.Value / gauge.Maximum)), 1);
        }
        else
        {
            var textStyle = entry.Content as UiTextStyle ?? (entry.Content as UiStyledText)?.Style;
            var effect = (entry.Content as UiStyledText)?.Effect ?? entry.Content as ITextEffect;
            node.Label.richText = textStyle?.RichText ?? false;
            node.Label.fontSize = textStyle is { FontSize: > 0 } ? textStyle.FontSize : defaultFontSize;
            node.Label.alignment = ResolveAlignment(textStyle?.Alignment ?? UiTextAlignment.Inherit);
            node.Label.enableWordWrapping = textStyle?.WordWrap ?? true;
            TextPlayback.Show(node.Label, entry.Text, effect);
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

    private static void AddImage(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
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
        internal RectTransform Fill;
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
