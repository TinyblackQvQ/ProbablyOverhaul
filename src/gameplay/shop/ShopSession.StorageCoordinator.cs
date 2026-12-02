using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    internal ShopWindowTarget StorageWindowTarget(IGameItem item) => LocateStorageItem(item, false);

    // Only a previously bound item can open a store inventory remotely. Ordinary shop and outing
    // pointers still go through their own area permissions. The window rechecks the physical path.
    internal ShopWindowTarget StorageWindowTarget(StorageBinding binding) => LocateStorageItem(binding.Item, true);

    private ShopWindowTarget LocateStorageItem(IGameItem item, bool linked)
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

    internal IStorageCoordinator FirstStorageCoordinator(IReadOnlyList<ShopArea> visibleRoots)
    {
        if (Player.Runtime == null || !Player.Runtime.TryGet<StorageCoordinators>(out var devices)) return null;
        StorageCoordinator first = null;
        int best = int.MaxValue;
        bool sharedRoot = false;
        foreach (var device in devices.Mounted)
        {
            var location = StorageWindowTarget(device.Owner);
            if (location == null || !CanOpenWindow(location) || IsOutside != location.Pocket.HasValue) continue;
            int index = 0;
            if (!IsOutside)
            {
                while (index < visibleRoots.Count && visibleRoots[index] != location.Area) index++;
                if (index == visibleRoots.Count) continue;
            }
            if (index == best) sharedRoot = true;
            if (index >= best) continue;
            best = index;
            sharedRoot = false;
            first = device;
        }
        if (!sharedRoot) return first;
        // More than one device in the first eligible window. The original walks its inventory
        // breadth first, so a loose device precedes a device inside a closed container.
        var queue = new Queue<IGameItem>();
        if (IsOutside)
        {
            if (OutingGround != null) foreach (var item in OutingGround.ContainedItems) queue.Enqueue(item);
            foreach (var slot in new[] { CarrySlot.LeftHand, CarrySlot.Backpack, CarrySlot.RightHand })
                if (Player.Carry[slot] is { } item) queue.Enqueue(item);
        }
        else foreach (var item in GetGrid(visibleRoots[best]).ContainedItems) queue.Enqueue(item);
        while (queue.Count != 0)
        {
            var item = queue.Dequeue();
            if (!Player.HeldItems.Contains(item) || item.Storage is ILockableStorage { IsLocked:true }) continue;
            if (item.TryGet<IStorageCoordinator>(out var device)) return device;
            if (item.Components.Contents != null)
                foreach (var child in item.Components.Contents.ContainedItems) queue.Enqueue(child);
        }
        return null;
    }
}
