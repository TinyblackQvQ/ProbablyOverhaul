using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public partial class ShopSession
{
    internal ShopWindowTarget StorageWindowTarget(IGameItem item) => LocateStorageItem(item, false);

    // Only a previously bound item can open a store inventory remotely. Ordinary shop and outing
    // pointers still go through their own area permissions. The window rechecks the physical path.

    internal ShopWindowTarget LocateStorageItem(IGameItem item, bool linked)
    {
        if (item == null || !Player.HeldItems.Contains(item)) return null;
        var slots = item.Slots();
        var holder = item.ImmediateHolder();
        if (holder is IItemOwnedComponent nested && nested.Owner != null)
        {
            var parent = LocateStorageItem(nested.Owner,linked);
            var storage = holder as IItemStorageAccess ?? nested.Owner.Storage;
            int slot = item.HolderIndex();
            if (parent == null || storage == null || slot < 0) return null;
            return new ShopWindowTarget(parent,storage,slot,item);
        }
        if (Get<ShopTravel>().IsOutside)
        {
            if (ReferenceEquals(item,Player.Get<PlayerCarryInventory>()[CarrySlot.LeftHand])) return new ShopWindowTarget(OutingPocket.LeftHand,item);
            if (ReferenceEquals(item,Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack])) return new ShopWindowTarget(OutingPocket.Backpack,item);
            if (ReferenceEquals(item,Player.Get<PlayerCarryInventory>()[CarrySlot.RightHand])) return new ShopWindowTarget(OutingPocket.RightHand,item);
            if (slots?.Holder == Get<ShopTravel>().OutingGround && Get<ShopTravel>().OutingGround != null) return new ShopWindowTarget(OutingPocket.Ground,item);
        }
        for (int i = 0; i < grids.Length; i++)
        {
            var area = (ShopArea)i;
            if (linked && ReferenceEquals(slots?.Holder,HomeGrid(area))) return ShopWindowTarget.BoundHome(area,item,HomeGrid(area));
            if (ReferenceEquals(slots?.Holder,GetGrid(area))) return new ShopWindowTarget(area,item);
        }
        return null;
    }
}
