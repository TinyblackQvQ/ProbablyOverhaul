using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>An installed facility is a shop-owned physical item with the same storage and window contracts as other items.</summary>
public sealed class ShopFacilities : IComponent
{
    private readonly ShopSession shop;
    private readonly ShopGrid grid;
    private int version = -1;
    private readonly Dictionary<ResourceId,IGameItem> installed = new();
    internal ShopFacilities(ShopSession shop) { this.shop=shop; grid=shop.GetGrid(ShopArea.Facilities); }
    public bool TryGet(ResourceId item,out IGameItem facility)
    {
        if (version!=grid.PlacementVersion)
        {
            installed.Clear();
            foreach (var placement in grid.Placed) installed.Add(placement.Item.Definition.Id,placement.Item);
            version=grid.PlacementVersion;
        }
        return installed.TryGetValue(item,out facility);
    }
    public bool TryInstall(ResourceId id,Action<IGameItem> prepare=null)
    {
        shop.RequireSessionThread();
        if (TryGet(id,out _)) return false;
        var item=shop.ItemFactory.Create(id);
        try
        {
            if (!item.TryGet<IShopFixture>(out var fixture) || fixture.CanRelocate)
                throw new ArgumentException("An installed facility requires a fixed shop fixture.",nameof(id));
            prepare?.Invoke(item);
            int width=item.Shape.Grid.GetWidth(item.Shape.Rotation), height=item.Shape.Grid.GetHeight(item.Shape.Rotation);
            if (height>grid.Height) grid.Expand(grid.Width,height);
            for (int x=0;x<=grid.Width-width;x++) if (grid.Place(item,x,0)) return true;
            int end=grid.Width;
            grid.Expand(checked(end+width),grid.Height);
            return grid.Place(item,end,0);
        }
        finally { if (!grid.Contains(item)) item.Destroy(); }
    }
}

internal static class FacilityTransfers
{
    internal static int DropIntoFacility(this ShopSession shop, InventorySurface from, ISet<IGameItem> selected, Resources.ResourceId facilityId)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        shop.RequireAccess();
        if (selected.Count == 0 || facilityId.FullId == null || !shop.CanAccess(ShopArea.Facilities) ||
            !shop.TryGet<ShopFacilities>(out var facilities) || !facilities.TryGet(facilityId, out var facility) ||
            facility.Lifecycle != ItemLifecycle.Alive) return 0;

        var order = new List<SlotPlacement>(selected.Count);
        foreach (var item in selected)
            if (from.Locate(item, out var p)) order.Add(p);
        order.Sort((a, b) => a.MainIndex.CompareTo(b.MainIndex));
        var targetWindow = new ShopWindowTarget(ShopArea.Facilities, facility);
        if (!facility.TryGet<Machines.IWorkstationAccess>(out var access) || !facility.TryGet<IItemInventoryPanel>(out var panel))
        {
            int applied = 0;
            foreach (var placement in order)
            {
                var source = from.Window == null ? new ShopWindowTarget(from.Area,placement.Item) :
                    new ShopWindowTarget(from.Window,from.Storage,placement.MainIndex,placement.Item);
                if (shop.Get<ShopItemActions>().DropOn(source,targetWindow) == Gameplay.ItemDropResult.Accept) applied++;
            }
            return applied;
        }
        var single = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        int count = 0;
        foreach (var placement in order)
        {
            var item = placement.Item;
            int slot = access.FindInput(item);
            if (slot < 0) continue;
            int section = -1;
            for (int s = 0; s < panel.SectionCount; s++)
                if (panel.Region(s).ContainsIndex(slot)) { section = s; break; }
            if (section < 0) continue;
            var to = new InventorySurface(shop, targetWindow, panel, access, section);
            if (!shop.MayTransfer(from, to, item)) continue;
            single.Clear(); single.Add(item);
            var srcRegion = from.RegionFor(placement.OriginIndex);
            if (srcRegion.Width <= 0 || to.Region.Width <= 0) continue;
            int origin = placement.OriginIndex - srcRegion.Start;
            int offset = slot - to.Region.Start;
            if (shop.TryPlaceSelection(from, to, single, default,
                (to.IsSocket ? 0 : offset % to.Region.Width) - origin % srcRegion.Width,
                (to.IsSocket ? 0 : offset / to.Region.Width) - origin / srcRegion.Width)) count++;
        }
        return count;
    }
}
