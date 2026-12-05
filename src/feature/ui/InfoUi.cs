using System;
using System.Text;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Presentation;

public enum TextEffects { None, Swing }

public enum UiTextAlignment { Inherit, Left, Center, Right }

/// <summary>Text rendering options for <see cref="UI"/> nodes. Reuse static presets or cached instances to preserve row identity.</summary>
public sealed class UiTextStyle
{
    public static UiTextStyle Default { get; } = new();
    public static UiTextStyle RichLeft { get; } = new(richText: true, alignment: UiTextAlignment.Left);
    public static UiTextStyle RichRight { get; } = new(richText: true, alignment: UiTextAlignment.Right, wordWrap: false);

    public bool RichText { get; }
    public float FontSize { get; }
    public UiTextAlignment Alignment { get; }
    public bool WordWrap { get; }

    public UiTextStyle(bool richText = false, float fontSize = 0, UiTextAlignment alignment = UiTextAlignment.Inherit, bool wordWrap = true)
    {
        RichText = richText;
        FontSize = fontSize;
        Alignment = alignment;
        WordWrap = wordWrap;
    }
}

internal sealed class UiStyledText
{
    internal readonly UiTextStyle Style;
    internal readonly ITextEffect Effect;
    internal UiStyledText(UiTextStyle style, ITextEffect effect) { Style = style; Effect = effect; }
}

/// <summary>An immutable UI declaration. A component may retain its result for subsequent display queries.</summary>
public readonly struct UiNode
{
    internal ItemInfoEntry Entry { get; }
    internal UiNode(ItemInfoEntry entry) { Entry = entry; }
    public static implicit operator ItemInfo(UiNode node) => new(node.Entry);
    public ItemInfo OnlyIn(ItemInfoView view) => new(Entry.OnlyIn(view));
}

internal sealed class UiStyle : IItemInfoPresentation
{
    internal static readonly UiStyle Text = new(), ProgressBar = new(), Row = new(), Column = new(), SplitRow = new();
}

/// <summary>Compose item information with uGUI-independent values. Text and gauge leaves are value types.</summary>
/// <remarks>Row and Column snapshot their children and build a plain-text alternative at construction.
/// Cache compound declarations in the component or its instance builder while their displayed inputs are unchanged.</remarks>
public static class UI
{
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

    public static UiNode Row(params UiNode[] children) => Group(UiStyle.Row, children);
    public static UiNode Column(params UiNode[] children) => Group(UiStyle.Column, children);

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

    private static UiNode Group(UiStyle style, UiNode[] children)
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
        return new UiNode(new ItemInfoEntry(text.ToString(), null, style).WithContent(Array.AsReadOnly(copy)));
    }
}
