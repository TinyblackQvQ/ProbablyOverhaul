using ProbablyOverhaul.Presentation;
using System;
using ProbablyOverhaul.Items;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Context for one mounted row. The shop owns Root and destroys its children on removal.</summary>
public readonly struct ItemInfoRowContext
{
    public RectTransform Root { get; }
    public TMP_FontAsset Font { get; }
    public Color TextColor { get; }
    public IGameItem Item { get; }
    public ItemInfoView View { get; }
    internal ShopViewResources Visuals { get; }
    internal ItemInfoRowContext(RectTransform root, TMP_FontAsset font, Color color, IGameItem item, ItemInfoView view, ShopViewResources visuals = null)
    { Root = root; Font = font; TextColor = color; Item = item; View = view; Visuals = visuals; }
}

public sealed class ItemInfoRowBinding
{
    public Action<ItemInfoEntry> Update { get; }
    public Action Release { get; }
    public ItemInfoRowBinding(Action<ItemInfoEntry> update, Action release = null)
    { Update = update ?? throw new ArgumentNullException(nameof(update)); Release = release; }
}

public delegate ItemInfoRowBinding ItemInfoRowRenderer(ItemInfoRowContext context);

/// <summary>A component's builder can attach this declaration to any emitted entry.</summary>
public sealed class UnityItemInfoRow : IItemInfoPresentation
{
    public ItemInfoRowRenderer Mount { get; }
    public UnityItemInfoRow(ItemInfoRowRenderer mount) => Mount = mount ?? throw new ArgumentNullException(nameof(mount));
}

/// <summary>Reusable declarations for the shop's Unity renderer.</summary>
public static class ItemInfoRowWidgets
{
    public static UnityItemInfoRow ProgressBar(Color fillColor, Color trackColor) => new(context =>
    {
        var layout = context.Root.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = 36;
        var track = WindowUI.Stretch(context.Root, "Capacity track");
        track.anchorMax = new Vector2(1, 0);
        track.sizeDelta = new Vector2(0, 6);
        track.pivot = Vector2.zero;
        track.anchoredPosition = Vector2.zero;
        var background = track.gameObject.AddComponent<Image>();
        background.color = trackColor;
        background.raycastTarget = false;
        var fill = WindowUI.Stretch(track, "Fill");
        var image = fill.gameObject.AddComponent<Image>();
        image.color = fillColor;
        image.raycastTarget = false;
        var label = Text(context, "Capacity");
        label.rectTransform.offsetMin = new Vector2(0, 6);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.fontSize = 13;
        return new ItemInfoRowBinding(entry =>
        {
            label.text = string.IsNullOrEmpty(entry.Title) ? entry.Text : entry.Title + "  " + entry.Text;
            float fraction = entry.Gauge is { } gauge ? Mathf.Clamp01((float)(gauge.Value / gauge.Maximum)) : 0;
            fill.anchorMax = new Vector2(fraction, 1);
        });
    });

    internal static ItemInfoRowBinding Body(ItemInfoRowContext context) => AdvancedText(context, false);

    private static ItemInfoRowBinding AdvancedText(ItemInfoRowContext context, bool heading)
    {
        var label = Text(context, heading ? "Item name" : "Item details");
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.fontSize = heading ? 16 : 13;
        label.fontStyle = heading ? FontStyles.Bold : FontStyles.Normal;
        var layout = context.Root.gameObject.AddComponent<LayoutElement>();
        return new ItemInfoRowBinding(entry =>
        {
            label.text = string.IsNullOrEmpty(entry.Title) ? entry.Text : entry.Title + "   " + entry.Text;
            layout.preferredHeight = Mathf.Max(18, label.GetPreferredValues(label.text, context.Root.rect.width, Mathf.Infinity).y);
        });
    }

    internal static ItemInfoRowBinding Plain(ItemInfoRowContext context)
    {
        var label = Text(context, "Text");
        label.fontSize = context.Visuals?.TooltipFontSize ?? 13;
        label.enableWordWrapping = true;
        label.alignment = TextAlignmentOptions.TopLeft;
        var layout = context.Root.gameObject.AddComponent<LayoutElement>();
        return new ItemInfoRowBinding(entry =>
        {
            var formatter = new ProbablyOverhaul.Rendering.ItemInfoText(context.View, ShopItemInfoRows.TooltipText);
            ShopItemInfoRows.WriteTooltipRow(formatter, entry);
            label.text = formatter.ToString();
            float available = context.Root.rect.width;
            layout.preferredWidth = label.GetPreferredValues(label.text).x;
            layout.preferredHeight = Mathf.Max(20, label.GetPreferredValues(label.text, available > 0 ? available : float.PositiveInfinity, float.PositiveInfinity).y);
        });
    }

    private static TMP_Text Text(ItemInfoRowContext context, string name)
    {
        var label = WindowUI.Label(WindowUI.Stretch(context.Root, name), context.Font, 16, TextAlignmentOptions.Center);
        label.color = context.TextColor;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }
}
