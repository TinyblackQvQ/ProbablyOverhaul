using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Players;

/// <summary>Credit account for this player. Its nonnegative balance is saved with the player.</summary>
public interface IPlayerWallet : IComponent
{
    long Balance { get; }
    void Add(long amount);
    void SetBalance(long amount);
}
