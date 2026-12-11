using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace SupplyPack;

#region host-service
public interface ISupplyLedger : IComponent
{
    int RestockedCount { get; }
    void RecordRestock(int count);
}

public sealed class ShopSupplyLedger : ISupplyLedger
{
    public int RestockedCount { get; private set; }

    public void RecordRestock(int count)
    {
        if (count > 0) RestockedCount += count;
    }
}
#endregion

#region shared-marker
public interface IShiftSupplyTag : IItemComponent
{
    string Label { get; }
}

public sealed class ShiftSupplyTag : IShiftSupplyTag, ISharableComponent
{
    public ShiftSupplyTag(string label) => Label = label;
    public string Label { get; }
}
#endregion

#region custom-event
public readonly struct RationRestockedEvent
{
    public RationRestockedEvent(int addedCount) => AddedCount = addedCount;
    public int AddedCount { get; }
}
#endregion
