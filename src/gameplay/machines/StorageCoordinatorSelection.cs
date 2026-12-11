using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

internal static class StorageCoordinatorSelection
{
    internal static ShopWindowTarget StorageWindowTarget(this ShopSession shop, StorageBinding binding) => shop.LocateStorageItem(binding.Item, true);

    internal static IStorageCoordinator FirstStorageCoordinator(this ShopSession shop, IReadOnlyList<ShopArea> visibleRoots)
    {
        if (shop.Player.Runtime == null || !shop.Player.Runtime.TryGet<StorageCoordinators>(out var devices)) return null;
        StorageCoordinator first = null;
        int best = int.MaxValue;
        bool sharedRoot = false;
        foreach (var device in devices.Mounted)
        {
            var location = shop.StorageWindowTarget(device.Owner);
            if (location == null || !shop.Get<ShopItemActions>().CanOpenWindow(location) || shop.Get<ShopTravel>().IsOutside != location.Pocket.HasValue) continue;
            int index = 0;
            if (!shop.Get<ShopTravel>().IsOutside)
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
        if (shop.Get<ShopTravel>().IsOutside)
        {
            if (shop.Get<ShopTravel>().OutingGround != null) foreach (var item in shop.Get<ShopTravel>().OutingGround.ContainedItems) queue.Enqueue(item);
            foreach (var slot in new[] { CarrySlot.LeftHand, CarrySlot.Backpack, CarrySlot.RightHand })
                if (shop.Player.Get<PlayerCarryInventory>()[slot] is { } item) queue.Enqueue(item);
        }
        else foreach (var item in shop.GetGrid(visibleRoots[best]).ContainedItems) queue.Enqueue(item);
        while (queue.Count != 0)
        {
            var item = queue.Dequeue();
            if (!shop.Player.HeldItems.Contains(item) || item.Storage is ILockableStorage { IsLocked:true }) continue;
            if (item.TryGet<IStorageCoordinator>(out var device)) return device;
            if (item.Components.Contents != null)
                foreach (var child in item.Components.Contents.ContainedItems) queue.Enqueue(child);
        }
        return null;
    }
}
