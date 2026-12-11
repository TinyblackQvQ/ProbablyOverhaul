using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace SupplyPack;

public interface IRationCharge : IItemComponent
{
    int ChargesLeft { get; }
    IModifiableProperty<int, int> MaxCharges { get; }
    bool TryConsume();
}
