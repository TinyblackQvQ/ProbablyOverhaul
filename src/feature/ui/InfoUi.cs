using System;
using System.Text;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Presentation;

public enum TextEffects { None, Swing }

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
    internal static readonly UiStyle Text = new(), ProgressBar = new(), Row = new(), Column = new();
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

    public static UiNode ProgressBar(double value, double maximum) =>
        new(new ItemInfoEntry("", value, maximum, null, UiStyle.ProgressBar));

    public static UiNode Row(params UiNode[] children) => Group(UiStyle.Row, children);
    public static UiNode Column(params UiNode[] children) => Group(UiStyle.Column, children);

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
