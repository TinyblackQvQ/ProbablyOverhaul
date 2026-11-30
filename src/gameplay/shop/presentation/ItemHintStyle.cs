using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Presentation;

public sealed class ItemHintStyle : IItemInfoPresentation
{
    public static readonly ItemHintStyle Action = new(), Reward = new(), Complete = new(), Progress = new(), Muted = new(), Recovery = new();
    private ItemHintStyle() { }
}
