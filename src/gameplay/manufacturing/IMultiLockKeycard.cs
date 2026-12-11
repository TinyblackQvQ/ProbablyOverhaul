using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Multi-charge reusable keycard contract intentionally distinct from single-use <see cref="ICrateKeycard"/> so it is neither consumed on unlock nor accepted by ruined machine swipers.</summary>
public interface IMultiLockKeycard : IItemComponent
{
    IReadOnlyDictionary<string, int> Charges { get; }
    bool StaysInInput { get; }
    void SetStaysInInput(bool value);
    int GetCharges(CrateLockType lockType);
    int GetCharges(string lockId);
    bool CanOpen(CrateLockType lockType);
    bool TryConsumeFor(CrateLockType lockType, out CrateLockType usedType);
    bool TryConsumeExact(string lockId);
    bool CanAbsorb(IGameItem disposableCard);
    bool TryAbsorb(IGameItem disposableCard);
    bool CanWriteOutput(ResourceId targetCardId);
    bool TryRecordWrittenOutput(ResourceId targetCardId);
    event Action Changed;
}

/// <summary>Supports payment alongside other charges. Return null if one exact charge cannot be
/// reserved. A reserved charge is unavailable to other consumers until resolved.</summary>
public interface IReservableKeycard : IMultiLockKeycard
{
    ItemResourceReservation ReserveExact(string lockId);
}
