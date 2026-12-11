using ProbablyOverhaul.Gameplay;

namespace ProbablyOverhaul.Shop;

/// <summary>A stack can retain the player's luck when a seller first offers it.</summary>
public interface IScratchTicketStack : IPlayerItemUse
{
    void SetSpawnLuck(int luck);
}
