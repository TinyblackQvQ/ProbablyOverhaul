using System;
using System.Text;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>Immutable icon specification for declarative UI nodes, resolved by sprite reference or asset ID.</summary>
public class UiIcon
{
    public Sprite Sprite { get; }
    public ResourceId? SpriteId { get; }
    public float Width { get; }
    public float Height { get; }
    public Color32 Tint { get; }

    public UiIcon(Sprite sprite, float width = 16f, float height = 16f, Color32? tint = null)
    {
        if (!float.IsFinite(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (!float.IsFinite(height) || height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        Sprite = sprite ?? throw new ArgumentNullException(nameof(sprite));
        Width = width;
        Height = height;
        Tint = tint ?? new Color32(255, 255, 255, 255);
    }

    public UiIcon(ResourceId spriteId, float width = 16f, float height = 16f, Color32? tint = null)
    {
        if (spriteId.Kind != "sprite") throw new ArgumentException("Expected a sprite resource ID.", nameof(spriteId));
        if (!float.IsFinite(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (!float.IsFinite(height) || height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        SpriteId = spriteId;
        Width = width;
        Height = height;
        Tint = tint ?? new Color32(255, 255, 255, 255);
    }
}

public enum TextEffects { None, Swing }

public enum UiTextAlignment { Inherit, Left, Center, Right }

/// <summary>Text rendering options for <see cref="UI"/> nodes. Reuse static presets or cached instances to preserve row identity.</summary>
public class UiTextStyle
{
    public static UiTextStyle Default { get; } = new();
    public static UiTextStyle RichLeft { get; } = new(richText: true, alignment: UiTextAlignment.Left);
    public static UiTextStyle RichRight { get; } = new(richText: true, alignment: UiTextAlignment.Right, wordWrap: false);

    public bool RichText { get; }
    public float FontSize { get; }
    public UiTextAlignment Alignment { get; }
    public bool WordWrap { get; }
    public Color32? Color { get; }
    public bool Bold { get; }
    public float MinWidth { get; }
    public float PreferredWidth { get; }
    public float MaxWidth { get; }

    public UiTextStyle(bool richText = false, float fontSize = 0, UiTextAlignment alignment = UiTextAlignment.Inherit, bool wordWrap = true)
        : this(richText, fontSize, alignment, wordWrap, null, false, 0f, -1f, 0f) { }

    public UiTextStyle(bool richText, float fontSize, UiTextAlignment alignment, bool wordWrap,
        Color32? color, bool bold = false, float minWidth = 0f, float preferredWidth = -1f, float maxWidth = 0f)
    {
        RichText = richText;
        FontSize = fontSize;
        Alignment = alignment;
        WordWrap = wordWrap;
        Color = color;
        Bold = bold;
        MinWidth = minWidth;
        PreferredWidth = preferredWidth;
        MaxWidth = maxWidth;
    }
}

/// <summary>Visual styling for a <see cref="UI.ProgressBar"/> declaration.</summary>
public sealed class UiProgressStyle
{
    public Color32 FillColor { get; }
    public Color32 TrackColor { get; }
    public Color32? BorderColor { get; }
    public float Width { get; }
    public float Height { get; }

    public UiProgressStyle(Color32 fillColor, Color32 trackColor, Color32? borderColor = null, float width = 94f, float height = 14f)
    {
        if (!float.IsFinite(width) || width <= 0f) throw new ArgumentOutOfRangeException(nameof(width));
        if (!float.IsFinite(height) || height <= 0f) throw new ArgumentOutOfRangeException(nameof(height));
        FillColor = fillColor;
        TrackColor = trackColor;
        BorderColor = borderColor;
        Width = width;
        Height = height;
    }
}

/// <summary>Container box styling for <see cref="UI.Box"/> and <see cref="UI.Badge"/>.</summary>
public sealed class UiBoxStyle
{
    public Color32 Background { get; }
    public Color32? LeftAccent { get; }
    public float LeftAccentWidth { get; }
    public int PadLeft { get; }
    public int PadRight { get; }
    public int PadTop { get; }
    public int PadBottom { get; }
    public float MinWidth { get; }
    public float MinHeight { get; }
    public bool ExpandWidth { get; }

    public UiBoxStyle(Color32 background, Color32? leftAccent = null, float leftAccentWidth = 3f,
        int padLeft = 6, int padRight = 6, int padTop = 2, int padBottom = 2, float minWidth = 0f, float minHeight = 0f, bool expandWidth = false)
    {
        Background = background;
        LeftAccent = leftAccent;
        LeftAccentWidth = leftAccentWidth;
        PadLeft = padLeft;
        PadRight = padRight;
        PadTop = padTop;
        PadBottom = padBottom;
        MinWidth = minWidth;
        MinHeight = minHeight;
        ExpandWidth = expandWidth;
    }
}

internal sealed class UiBoxContent
{
    internal readonly UiBoxStyle Style;
    internal readonly UiNode Child;
    internal UiBoxContent(UiBoxStyle style, UiNode child) { Style = style; Child = child; }
}

internal sealed class UiGroupContent
{
    internal readonly float Spacing;
    internal readonly bool CenterVertically;
    internal readonly System.Collections.Generic.IReadOnlyList<UiNode> Children;
    internal UiGroupContent(float spacing, System.Collections.Generic.IReadOnlyList<UiNode> children, bool centerVertically = false)
    {
        Spacing = spacing;
        Children = children;
        CenterVertically = centerVertically;
    }
}

internal sealed class UiStyledText
{
    internal readonly UiTextStyle Style;
    internal readonly ITextEffect Effect;
    internal UiStyledText(UiTextStyle style, ITextEffect effect) { Style = style; Effect = effect; }
}

internal sealed class UiSpacerSize
{
    internal readonly float Width, Height;
    internal UiSpacerSize(float width, float height) { Width = width; Height = height; }
}

/// <summary>An immutable UI declaration. A component may retain its result for subsequent display queries.</summary>
public readonly struct UiNode
{
    public ItemInfoEntry Entry { get; }
    internal UiNode(ItemInfoEntry entry) { Entry = entry; }
    public static implicit operator ItemInfo(UiNode node) => new(node.Entry);
    public ItemInfo OnlyIn(ItemInfoView view) => new(Entry.OnlyIn(view));
}

internal sealed class UiStyle : IItemInfoPresentation
{
    internal static readonly UiStyle Text = new(), ProgressBar = new(), Icon = new(), Row = new(), Column = new(), SplitRow = new(), Box = new(), Spacer = new();
}

/// <summary>Compose item information with uGUI-independent values. Text and gauge leaves are value types.</summary>
/// <remarks>Row and Column snapshot their children and build a plain-text alternative at construction.
/// Cache compound declarations in the component or its instance builder while their displayed inputs are unchanged.</remarks>
public static class UI
{
    public static bool IsDeclaration(in ItemInfoEntry entry) => entry.Presentation is UiStyle;

    public static UiNode Wrap(in ItemInfoEntry entry) =>
        entry.Presentation is UiStyle
            ? new UiNode(entry)
            : throw new ArgumentException("Entry does not use UI declaration presentation.", nameof(entry));
    public static UiNode Text(string text, TextEffects effect = TextEffects.None)
    {
        return Text(text, effect switch {
            TextEffects.None => null,
            TextEffects.Swing => TextEffect.Swing,
            _ => throw new ArgumentOutOfRangeException(nameof(effect))
        });
    }

    public static UiNode Text(string text, ITextEffect effect) => new(new ItemInfoEntry(text, null, UiStyle.Text).WithContent(effect));

    public static UiNode Text(string text, UiTextStyle style, ITextEffect effect = null)
    {
        if (effect == null && (style == null || ReferenceEquals(style, UiTextStyle.Default)))
            return new UiNode(new ItemInfoEntry(text, null, UiStyle.Text));
        object content = effect == null ? style : new UiStyledText(style, effect);
        return new UiNode(new ItemInfoEntry(text, null, UiStyle.Text).WithContent(content));
    }

    public static UiNode ProgressBar(double value, double maximum) =>
        new(new ItemInfoEntry("", value, maximum, null, UiStyle.ProgressBar));

    public static UiNode ProgressBar(double value, double maximum, UiProgressStyle style) =>
        new(new ItemInfoEntry("", value, maximum, null, UiStyle.ProgressBar).WithContent(style ?? throw new ArgumentNullException(nameof(style))));

    public static UiNode Icon(Sprite sprite, float width = 16f, float height = 16f, Color32? tint = null, string fallbackText = "") =>
        new(new ItemInfoEntry(fallbackText ?? "", null, UiStyle.Icon).WithContent(new UiIcon(sprite, width, height, tint)));

    public static UiNode Icon(ResourceId spriteId, float width = 16f, float height = 16f, Color32? tint = null, string fallbackText = "") =>
        new(new ItemInfoEntry(fallbackText ?? "", null, UiStyle.Icon).WithContent(new UiIcon(spriteId, width, height, tint)));

    public static UiNode Box(UiNode child, UiBoxStyle style)
    {
        if (child.Entry.Presentation == null) throw new ArgumentException("Box child must be a UI declaration.", nameof(child));
        if (style == null) throw new ArgumentNullException(nameof(style));
        return new(new ItemInfoEntry(child.Entry.Text ?? "", null, UiStyle.Box).WithContent(new UiBoxContent(style, child)));
    }

    public static UiNode Badge(string text, Color32 background, Color32? leftAccent = null, UiTextStyle textStyle = null, float minWidth = 0f)
    {
        var style = textStyle ?? new UiTextStyle(richText: true, fontSize: 13f, alignment: UiTextAlignment.Left, wordWrap: false, color: new Color32(255, 255, 255, 255));
        int padLeft = leftAccent.HasValue ? 9 : 6;
        return Box(Text(text, style), new UiBoxStyle(background, leftAccent, 3f, padLeft, 6, 2, 2, minWidth, 20f));
    }

    public static UiNode Spacer(float width, float height = 0f) =>
        new(new ItemInfoEntry("", null, UiStyle.Spacer).WithContent(new UiSpacerSize(Mathf.Max(0f, width), Mathf.Max(0f, height))));

    /// <summary>Full-width horizontal separator rule using a styled Box container.</summary>
    public static UiNode Divider(Color32 color, float height = 1f) =>
        Box(Spacer(0f, height), new UiBoxStyle(color, null, 0f, 0, 0, 0, 0, 0f, height, expandWidth: true));

    public static UiNode Row(params UiNode[] children) => Group(UiStyle.Row, 4f, children);
    public static UiNode Row(float spacing, params UiNode[] children) => Group(UiStyle.Row, spacing, children);
    public static UiNode MiddleRow(float spacing, params UiNode[] children) => Group(UiStyle.Row, spacing, children, centerVertically: true);
    public static UiNode Column(params UiNode[] children) => Group(UiStyle.Column, 4f, children);
    public static UiNode Column(float spacing, params UiNode[] children) => Group(UiStyle.Column, spacing, children);

    /// <summary>Place a left-aligned element and a right-aligned element on the same horizontal row.</summary>
    public static UiNode SplitRow(UiNode left, UiNode right)
    {
        var leftEntry = left.Entry;
        var rightEntry = right.Entry;
        if (leftEntry.Presentation == null || rightEntry.Presentation == null)
            throw new ArgumentException("SplitRow children must be UI declarations.");
        string leftText = leftEntry.Gauge is { } lg ? $"{lg.Value}/{lg.Maximum}" : leftEntry.Text;
        string rightText = rightEntry.Gauge is { } rg ? $"{rg.Value}/{rg.Maximum}" : rightEntry.Text;
        string combined = string.IsNullOrEmpty(leftText) ? rightText :
            string.IsNullOrEmpty(rightText) ? leftText : leftText + "   " + rightText;
        return new UiNode(new ItemInfoEntry(combined, null, UiStyle.SplitRow).WithContent(Array.AsReadOnly(new[] { left, right })));
    }

    private static UiNode Group(UiStyle style, float spacing, UiNode[] children, bool centerVertically = false)
    {
        if (children == null) throw new ArgumentNullException(nameof(children));
        var copy = (UiNode[])children.Clone();
        var text = new StringBuilder();
        foreach (var child in copy)
        {
            var entry = child.Entry;
            if (entry.Presentation == null) throw new ArgumentException("A layout child must be a UI declaration.", nameof(children));
            if (text.Length != 0) text.Append(style == UiStyle.Row ? " " : "\n");
            if (entry.Gauge is { } gauge) text.Append(gauge.Value).Append('/').Append(gauge.Maximum);
            else text.Append(entry.Text);
        }
        return new UiNode(new ItemInfoEntry(text.ToString(), null, style).WithContent(new UiGroupContent(spacing, Array.AsReadOnly(copy), centerVertically)));
    }
}
