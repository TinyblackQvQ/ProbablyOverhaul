using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Dialogue;

internal static class ItemActionText
{
    internal static readonly ResourceId Menu = new("ps", "interface", "item_menu");
    internal static readonly DialogueText Use = new(Menu, "use", "Use");
    internal static readonly DialogueText Consume = new(Menu, "consume", "Consume");
    internal static readonly DialogueText Toggle = new(Menu, "toggle", "Toggle");
    internal static readonly DialogueText Unpack = new(Menu, "unpack", "Unpack");
}
