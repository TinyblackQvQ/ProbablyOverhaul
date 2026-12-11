using ProbablyOverhaul.Components;

namespace SupplyPack;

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
