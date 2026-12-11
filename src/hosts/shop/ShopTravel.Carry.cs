using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopTravel
{
    private IEnumerable<(IGameItem Item, InventorySurface Source, SlotPlacement Placement)> CarriableBags()
    {
        var visited = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        IEnumerable<(IGameItem, InventorySurface, SlotPlacement)> Walk(InventorySurface source, SlotPlacement placement, ShopWindowTarget target)
        {
            var item = placement.Item;
            if (!visited.Add(item) || item.Lifecycle != ItemLifecycle.Alive || VisitTradeStock.Contains(shop.CurrentVisit, item)) yield break;
            if (item.Categories.Contains(PlayerCarryInventory.BackpackCategory)) yield return (item, source, placement);
            if (!item.TryGet<IItemContents>(out var contents) || item.Storage is not { } storage) yield break;
            item.TryGet<IItemInventoryPanel>(out var panel);
            foreach (var child in contents.ContainedItems)
            {
                SlotPlacement position;
                if (!(storage is IItemGridStorage grid && grid.TryGetPlacement(child, out position)) &&
                    !(panel != null && panel.TryGetPlacement(child, out position))) continue;
                var holder = new InventorySurface(shop, target, storage, position.MainIndex);
                var nested = new ShopWindowTarget(target, storage, position.MainIndex, child);
                foreach (var bag in Walk(holder, position, nested)) yield return bag;
            }
        }
        for (int i = 0; i < shop.GridCount; i++)
        {
            var source = new InventorySurface(shop, (ShopArea)i);
            foreach (var placement in source.Root.Placed)
                foreach (var bag in Walk(source, placement, new ShopWindowTarget(source.Area, placement.Item))) yield return bag;
        }
    }

    public IReadOnlyList<IGameItem> GetTravelBackpacks()
    {
        var result = new List<IGameItem>();
        if (!CanOpenTransit) return result;
        if (shop.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack] is { } equipped) result.Add(equipped);
        foreach (var bag in CarriableBags()) result.Add(bag.Item);
        foreach (var item in shop.Storage.WaitingForSpace)
            if (item.Categories.Contains(PlayerCarryInventory.BackpackCategory)) result.Add(item);
        return result;
    }

    internal bool PackForTravel(IGameItem selected, out InventorySurface source, out SlotPlacement original)
    {
        source = default;
        original = default;
        if (ReferenceEquals(selected.Components.InventoryHolder,shop.Storage) && selected.Categories.Contains(PlayerCarryInventory.BackpackCategory))
        {
            source = new InventorySurface(shop, ShopArea.Storage);
            original = new SlotPlacement(selected,-1,-1,false);
            try { return shop.Storage.RemoveStock(selected) && shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.Backpack,selected); }
            finally { if (!selected.IsHeld() && selected.Lifecycle == ItemLifecycle.Alive) shop.Storage.RestoreDetached(selected); }
        }
        foreach (var bag in CarriableBags())
        {
            if (!ReferenceEquals(selected, bag.Item)) continue;
            source = bag.Source;
            original = bag.Placement;
            try { return source.Remove(original) && shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.Backpack, selected); }
            finally
            {
                if (shop.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack] != selected) RestorePackingSource(source, original);
            }
        }
        return false;
    }

    internal void RestorePackingSource(InventorySurface source, SlotPlacement original)
    {
        var item = original.Item;
        if (item.Lifecycle != ItemLifecycle.Alive) return;
        if (original.OriginIndex < 0) { if (!item.IsHeld()) source.Root.RestoreDetached(item); return; }
        if (source.Window != null && !shop.Get<ShopItemActions>().CanOpenWindow(source.Window))
        {
            shop.RestoreItem(item, ShopArea.Storage);
            return;
        }
        if (source.Locate(item, out _)) return;
        try { source.Put(item, original.OriginIndex); }
        finally
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !source.Locate(item, out _))
                shop.RestoreItem(item, ShopArea.Storage);
        }
    }

    private static readonly ShopArea[] ReturnAreas = { ShopArea.Counter, ShopArea.Storage, ShopArea.DisplayCase };
    internal static readonly CarrySlot[] ReturnSlots = { CarrySlot.Backpack, CarrySlot.RightHand, CarrySlot.LeftHand };
    private bool watchingCarrySpace, carrySpaceChanged;

    internal void Attach()
    {
        if (Outing.Ground is { } ground)
        {
            ground.SetTemperatureScope(shop.Temperatures);
            ground.GroundAdmission = MayLeaveOnGround;
        }
        if (shop.Player.Get<PlayerCarryInventory>().HasPendingReturns)
        {
            WatchCarrySpace(true);
            carrySpaceChanged = true;
        }
    }

    internal void WatchCarrySpace(bool watch)
    {
        if (watchingCarrySpace == watch) return;
        watchingCarrySpace = watch;
        foreach (var area in ReturnAreas)
        {
            var grid = shop.HomeGrid(area);
            if (watch) grid.LayoutChanged += OnCarrySpaceChanged;
            else grid.LayoutChanged -= OnCarrySpaceChanged;
        }
        if (!watch) carrySpaceChanged = false;
    }

    private void OnCarrySpaceChanged() => carrySpaceChanged = true;

    internal void RetryReturnedItems()
    {
        // Layout callbacks run inside export, placement and rollback. Retry on the next stable simulation step.
        if (!watchingCarrySpace || ItemPossession.TransferInProgress) return;
        if (!shop.Player.Get<PlayerCarryInventory>().HasPendingReturns) WatchCarrySpace(false);
        else if (carrySpaceChanged && !IsOutside && !shop.ChangingInventory && !shop.UsingService) UnpackReturnedItems(false);
    }

    internal void UnpackReturnedItems(bool returning)
    {
        var carry = shop.Player.Get<PlayerCarryInventory>();
        using var transfer = ItemPossession.BeginTransfer();
        WatchCarrySpace(true);
        carrySpaceChanged = false;
        shop.ChangingInventory = true;
        try
        {
            foreach (var slot in ReturnSlots)
            {
                if (!returning && !carry.AwaitsReturn(slot)) continue;
                var item = carry[slot];
                try { if (item != null) Unpack(carry,slot,item); }
                finally { carry.SetAwaitingReturn(slot, item != null && ReferenceEquals(item, carry[slot])); }
            }
        }
        catch when (returning)
        {
            foreach (var slot in ReturnSlots) carry.SetAwaitingReturn(slot, carry[slot] != null);
            carrySpaceChanged = true;
            throw;
        }
        finally
        {
            shop.ChangingInventory = false;
            WatchCarrySpace(carry.HasPendingReturns);
        }
    }

    /// <summary>Place a detached returning item on the home counter, in storage, then in the display. If all are full, storage retains it until space opens.</summary>
    public void ReturnToShop(IGameItem item) => ReturnToShop(item, ShopArea.Storage);

    private void ReturnToShop(IGameItem item, ShopArea overflow)
    {
        shop.RequireSessionThread();
        if (item == null || item.Lifecycle != ItemLifecycle.Alive || item.IsHeld() || item.IsMounted) throw new System.ArgumentException("A detached live item is required.",nameof(item));
        foreach (var area in ReturnAreas)
        {
            var grid = shop.HomeGrid(area);
            if (grid.FindReturnPlacement(item,out var placement) && grid.PlaceReturnedItem(placement)) return;
        }
        shop.HomeGrid(overflow).KeepForNextSpace(item);
    }
    /// <summary>Place an equipped item on a visiting merchant's active trade counter.</summary>
    public bool TryRetrieveCarrySlot(CarrySlot slot, ShopArea target, int x, int y)
    {
        shop.RequireServiceAccess();
        if (!IsOutside || !HasMerchantCounters || !ShopSession.IsTradeArea(target) || shop.Player.Get<PlayerCarryInventory>()[slot] is not { } item) return false;
        return shop.TryPlaceSelection(new InventorySurface(shop,slot),new InventorySurface(shop,target),
            new HashSet<IGameItem>(ItemReferenceComparer.Instance) { item },default,x,y);
    }
    private void Unpack(PlayerCarryInventory carry, CarrySlot slot, IGameItem item)
    {
        foreach (var area in ReturnAreas)
        {
            var grid = shop.HomeGrid(area);
            if (!grid.FindReturnPlacement(item,out var placement)) continue;
            try
            {
                if (carry.TryUnequip(slot,out _)) grid.PlaceReturnedItem(placement);
            }
            finally
            {
                if (!item.IsHeld() && item.Lifecycle == ItemLifecycle.Alive &&
                    !carry.TryEquip(slot,item)) shop.HomeGrid(ShopArea.Storage).RestoreDetached(item);
            }
            return;
        }
        // A full shop leaves the item owned by its player in the equipped position.
    }
}
