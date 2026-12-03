using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

public interface IItemMachine : IItemSlotTransfer
{
    int SlotCount { get; }
    new ISlotBase GetSlot(int index);
    bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    new bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    new bool TryExportItem(int index, out IGameItem item, string side = null);
}
