using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

internal sealed class MachineStatusRow : IItemInfoPresentation
{
    private static readonly MachineStatusRow ready = new("tooltip_machine_ready");
    private static readonly MachineStatusRow blocked = new("tooltip_machine_blocked");
    private static readonly MachineStatusRow literal = new(null);
    private static readonly MachineStatusRow keyed = new(null);
    private readonly string messageKey;
    private sealed class KeyedContent
    {
        internal string Fallback { get; }
        internal string Argument { get; }
        internal KeyedContent(string fallback, string argument) { Fallback = fallback; Argument = argument; }
    }
    private MachineStatusRow(string messageKey) => this.messageKey = messageKey;

    internal static ItemInfoEntry From(ProcessCheck check)
    {
        if (check.MessageKey != null) return new ItemInfoEntry(check.MessageKey, "tooltip_machine_status", keyed)
            .WithContent(check.Message == null ? (object)check.Argument : new KeyedContent(check.Message, check.Argument));
        if (!string.IsNullOrEmpty(check.Message)) return new ItemInfoEntry(check.Message, "tooltip_machine_status", literal);
        return check.CanRun ? new ItemInfoEntry("tooltip_machine_ready", "tooltip_machine_status", ready)
            : new ItemInfoEntry("tooltip_machine_blocked", "tooltip_machine_status", blocked);
    }

    internal ItemInfoEntry Translate(ItemInfoEntry entry, Func<string, string> translate)
    {
        string title = translate("tooltip_machine_status") ?? entry.Title;
        string key = ReferenceEquals(this, keyed) ? entry.Text : messageKey;
        if (ReferenceEquals(this, keyed) && entry.Content is KeyedContent data)
            return new ItemInfoEntry(ProcessCheck.Format(translate(key) ?? data.Fallback ?? entry.Text, data.Argument), title);
        return new ItemInfoEntry(key == null ? entry.Text : ProcessCheck.Format(translate(key) ?? entry.Text, entry.Content as string), title);
    }
}
