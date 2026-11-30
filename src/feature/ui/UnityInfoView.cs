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
    private Node child;

    internal UnityInfoView(RectTransform root, TMP_FontAsset font, Color foreground)
    {
        this.root = root;
        this.font = font;
        this.foreground = foreground;
        Configure(root.gameObject.AddComponent<VerticalLayoutGroup>(), expandWidth: true);
    }

    internal void Show(ItemInfoEntry entry) => child = ShowNode(root, 0, child, entry);

    private Node ShowNode(RectTransform parent, int index, Node node, ItemInfoEntry entry)
    {
        if (node != null && node.Entry.HasSameOutput(entry)) return node;
        var style = (UiStyle)entry.Presentation;
        if (node == null || node.Entry.Presentation != style)
        {
            node?.Remove();
            node = new Node(NewChild(parent, "Info control"));
            node.Root.SetSiblingIndex(index);
            if (style == UiStyle.Row || style == UiStyle.Column)
            {
                bool column = style == UiStyle.Column;
                HorizontalOrVerticalLayoutGroup layout = column ? node.Root.gameObject.AddComponent<VerticalLayoutGroup>()
                    : node.Root.gameObject.AddComponent<HorizontalLayoutGroup>();
                Configure(layout, expandWidth: column);
                layout.spacing = 4;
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
                node.Label.fontSize = 16;
                node.Label.color = foreground;
                node.Label.alignment = TextAlignmentOptions.Center;
                node.Label.richText = false;
                node.Label.raycastTarget = false;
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
            for (int i = 0; i < values.Count; i++)
            {
                if (i == node.Children.Count) node.Children.Add(null);
                node.Children[i] = ShowNode(node.Root, i, node.Children[i], values[i].Entry);
            }
        }
        else if (node.Fill != null)
        {
            var gauge = entry.Gauge.Value;
            node.Fill.anchorMax = new Vector2(Mathf.Clamp01((float)(gauge.Value / gauge.Maximum)), 1);
        }
        else TextPlayback.Show(node.Label, entry.Text, entry.Content as ITextEffect);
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
