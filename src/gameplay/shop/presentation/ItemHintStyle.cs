using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Presentation;

public sealed class ItemHintStyle : IItemInfoPresentation
{
    public static readonly ItemHintStyle Action = new(), Reward = new(), Complete = new(), Progress = new(), Muted = new(), Recovery = new(), Stolen = new();
    public static readonly ItemHintStyle Warning = new(), Caution = new();
    public static readonly ItemHintStyle Nutrition = new(), Signal = new(), Instruction = new(), Durability = new(), Label = new();
    private ItemHintStyle() { }
}
