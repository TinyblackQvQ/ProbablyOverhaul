using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Gameplay;

public interface IPlayerItemUse : IItemComponent
{
    DialogueText ActionName { get; }
    bool CanUse(Player player);
    bool TryUse(Player player);
}
