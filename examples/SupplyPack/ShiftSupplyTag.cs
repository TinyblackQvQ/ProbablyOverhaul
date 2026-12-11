using ProbablyOverhaul.Items;

namespace SupplyPack;

public interface IShiftSupplyTag : IItemComponent
{
    string Label { get; }
}

public sealed class ShiftSupplyTag : IShiftSupplyTag, ISharableComponent
{
    public ShiftSupplyTag(string label) => Label = label;
    public string Label { get; }
}
