using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>The inventory owning a machine can place output that did not fit in the machine's tray.</summary>
public interface IItemOverflowDestination : ISlotStorageOwner { bool TryPlaceOverflow(IGameItem item); }
