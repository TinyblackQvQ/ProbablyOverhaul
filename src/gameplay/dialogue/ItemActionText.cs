using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Dialogue;

internal static class ItemActionText
{
    internal static readonly ResourceId Menu = new("ps", "interface", "item_menu");
    internal static readonly DialogueText Use = new(Menu, "use", "Use");
    internal static readonly DialogueText Consume = new(Menu, "consume", "Consume");
    internal static readonly DialogueText Toggle = new(Menu, "toggle", "Toggle");
    internal static readonly DialogueText Unpack = new(Menu, "unpack", "Unpack");
    internal static readonly DialogueText Cancel = new(Menu, "cancel", "Cancel");
    internal static readonly DialogueText CancelConfirm = new(Menu, "cancel_confirm", "Are you sure you want to cancel?");
    internal static readonly DialogueText PrinterCancelConfirm = new(Menu, "printer_cancel_confirm", "Are you sure you want to cancel? The materials used for this print are lost.");
}
