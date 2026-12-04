using System;
using System.Text;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Rendering;

/// <summary>Text renderer for item information. Summary uses the original plain lines.</summary>
public sealed class ItemInfoText : IItemInfoWriter
{
    private readonly ItemInfoView view;
    private string first;
    private StringBuilder lines;

    private readonly Func<ItemInfoEntry, string> formatText;
    public ItemInfoText(ItemInfoView view, Func<ItemInfoEntry, string> formatText = null)
    { this.view = view; this.formatText = formatText; }

    public void Add(ItemInfoEntry entry)
    {
        string text = formatText?.Invoke(entry) ?? entry.Text;
        if (string.IsNullOrEmpty(text))
        {
            if (entry.Presentation != Presentation.UiStyle.ProgressBar || entry.Gauge is not { } amount) return;
            text = $"{amount.Value}/{amount.Maximum}";
        }
        if (view == ItemInfoView.Summary && first == null)
        {
            first = text;
            return;
        }
        lines ??= new StringBuilder(first);
        if (lines.Length != 0) lines.AppendLine();
        if (view == ItemInfoView.Details)
        {
            if (!string.IsNullOrEmpty(entry.Title))
            {
                string title = entry.Title;
                if (title[0] == '[' && title[title.Length - 1] == ']') lines.Append(title);
                else lines.Append('[').Append(title).Append(']');
                lines.Append(' ');
            }
            if (entry.Gauge is { } gauge)
            {
                const int width = 8;
                double fraction = Math.Max(0, Math.Min(1, gauge.Value / gauge.Maximum));
                int filled = (int)(fraction * width);
                lines.Append('[').Append('=', filled);
                if (filled < width) lines.Append('>').Append(' ', width - filled - 1);
                lines.Append("] ");
            }
        }
        lines.Append(text);
    }

    public override string ToString() => lines?.ToString() ?? first ?? "";
}
