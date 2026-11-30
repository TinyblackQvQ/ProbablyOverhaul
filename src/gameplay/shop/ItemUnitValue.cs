using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public sealed class FixedItemValue : IItemUnitValue, ISharableComponent
{
    public long UnitValue { get; }
    public FixedItemValue(long unitValue) => UnitValue = unitValue;
}
