using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Trading;

public interface IItemAcquisition : IItemComponent
{
    long? LastPurchasePrice { get; }
    void RecordPurchase(long price);
}
