using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Marks a persistent world stash fixture placed on an outing ground that is excluded from abandon warnings and ground sweepers.</summary>
public interface IPersistentOutingStashItem : IItemComponent
{
    bool IsRepaired { get; }
    bool IgnoreInAbandonCheck { get; }
}

/// <summary>Marks a holder or container item whose nested items are isolated from shop grid electricity and projection hooks.</summary>
public interface IUnpoweredStorageScope : IItemComponent
{
    bool SuppressesShopPower { get; }
}

/// <summary>Ancestry checks for items stored inside an off-grid persistent outing stash.</summary>
public static class OutingStashScope
{
    public static bool IsPowerSuppressed(IGameItem item)
    {
        var current = item?.ImmediateHolder();
        while (current != null)
        {
            if (current is IUnpoweredStorageScope { SuppressesShopPower: true })
                return true;
            if (current is IItemOwnedComponent owned && owned.Owner != null)
            {
                if (owned.Owner.TryGet<IUnpoweredStorageScope>(out var scope) && scope.SuppressesShopPower)
                    return true;
                current = owned.Owner.ImmediateHolder();
            }
            else
            {
                break;
            }
        }
        return false;
    }
}
