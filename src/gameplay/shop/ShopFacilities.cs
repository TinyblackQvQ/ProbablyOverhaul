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
