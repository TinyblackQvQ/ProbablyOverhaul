using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Shop;

/// <summary>Shared metered account that can reserve units and their price for an atomic draw.</summary>
public interface IReservableElectricityAccount : IShopElectricityAccount
{
    PowerReservation ReserveUpTo(int maximum, decimal rate);
}
