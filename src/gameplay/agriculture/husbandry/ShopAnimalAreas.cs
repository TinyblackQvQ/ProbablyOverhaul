using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

internal sealed class ShopAnimalAreas : IAnimalRoamingArea, IHostComponentLifetime
{
    private readonly ShopGrid[] holders;
    public IReadOnlyList<AnimalEnclosure> RoamingAreas { get; private set; }
    public IReadOnlyList<AnimalEnclosure> OverflowAreas { get; private set; }

    internal ShopAnimalAreas(ShopSession shop)
    {
        holders = new[] { shop.Storage, shop.HomeGrid(ShopArea.Counter), shop.HomeGrid(ShopArea.DisplayCase), shop.HomeGrid(ShopArea.FrontCounter) };
        foreach (var grid in holders) grid.Resized += Refresh;
        Refresh();
    }

    internal static IAnimalRoamingArea For(ISlotStorageOwner holder) => holder is ShopGrid grid &&
        grid.Session?.TryGet<IAnimalRoamingArea>(out var areas) == true ? areas : holder as IAnimalRoamingArea;

    private void Refresh()
    {
        AnimalEnclosure Area(int index)
        {
            var region = holders[index].InventoryRegion;
            return new AnimalEnclosure(region.Storage, region.Grid);
        }
        RoamingAreas = Array.AsReadOnly(new[] { Area(0), Area(1), Area(2) });
        OverflowAreas = Array.AsReadOnly(new[] { Area(1), Area(0), Area(2), Area(3) });
    }

    public void OnRemoved()
    {
        foreach (var grid in holders) grid.Resized -= Refresh;
    }
}
