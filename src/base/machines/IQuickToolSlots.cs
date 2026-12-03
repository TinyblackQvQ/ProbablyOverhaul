using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>Numbered sockets from which a player can select a held tool.</summary>
public interface IQuickToolSlots : IItemStorageAccess
{
    int UnlockedCount { get; }
    bool TryUnlockSlot(long addedValue);
}
