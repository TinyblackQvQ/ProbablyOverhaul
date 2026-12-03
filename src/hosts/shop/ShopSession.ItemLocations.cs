using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    internal ShopWindowTarget StorageWindowTarget(IGameItem item) => LocateStorageItem(item, false);

    // Only a previously bound item can open a store inventory remotely. Ordinary shop and outing
    // pointers still go through their own area permissions. The window rechecks the physical path.

    internal ShopWindowTarget LocateStorageItem(IGameItem item, bool linked)
    {
        if (item == null || !Player.HeldItems.Contains(item)) return null;
        var slots = item.Slots();
        if (slots?.Holder is IItemOwnedComponent nested && nested.Owner != null)
        {
            var parent = LocateStorageItem(nested.Owner,linked);
            var storage = slots.Holder as IItemStorageAccess ?? nested.Owner.Storage;
            if (parent == null || storage == null || !slots.TryGetPlacement(item,out var place)) return null;
            return new ShopWindowTarget(parent,storage,place.MainIndex,item);
        }
        if (IsOutside)
        {
            if (ReferenceEquals(item,Player.Carry[CarrySlot.LeftHand])) return new ShopWindowTarget(OutingPocket.LeftHand,item);
            if (ReferenceEquals(item,Player.Carry[CarrySlot.Backpack])) return new ShopWindowTarget(OutingPocket.Backpack,item);
            if (ReferenceEquals(item,Player.Carry[CarrySlot.RightHand])) return new ShopWindowTarget(OutingPocket.RightHand,item);
            if (slots?.Holder == OutingGround && OutingGround != null) return new ShopWindowTarget(OutingPocket.Ground,item);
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
