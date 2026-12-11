namespace SupplyPack;

public readonly struct RationRestockedEvent
{
    public RationRestockedEvent(int addedCount) => AddedCount = addedCount;
    public int AddedCount { get; }
}
