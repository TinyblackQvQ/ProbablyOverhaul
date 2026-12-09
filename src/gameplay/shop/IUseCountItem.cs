using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Discrete finite-use stock carried by an item, with optional merging, auto-valuation and overnight refill.</summary>
public interface IUseCountItem : IItemComponent
{
    int Uses { get; }
    int MaxUses { get; }
    bool Transferable { get; }
    bool DestroyOnEmpty { get; }
    int RefillDays { get; }
    int RefillProgress { get; }

    bool CanUse(int count = 1);
    bool TryUse(int count = 1);
    void Replenish(int count);
    void SetUses(int count);
    void SetMaxUses(int maxUses);
    bool CanPourInto(IGameItem target);
    int TryPourInto(IGameItem target);

    event Action<IUseCountItem> Changed;
}
