using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>The registered merchant's arrival populates a fresh stock counter. Both parties use the normal trade session.</summary>
public class DestinationMerchant
{
    public ResourceId Customer { get; }
    public int StockWidth { get; }
    public int StockHeight { get; }
    public DestinationMerchant(ResourceId customer, int stockWidth, int stockHeight)
    {
        if (customer.Kind != "customer" || stockWidth < 1 || stockHeight < 1) throw new ArgumentException("Invalid destination merchant.");
        Customer = customer; StockWidth = stockWidth; StockHeight = stockHeight;
    }
}

public sealed partial class ShopTravel
{
    internal ShopGrid AwayCounter { get; private set; }
    internal ShopGrid AwayStock { get; private set; }
    public bool HasMerchantCounters => AwayCounter != null;
    internal bool TradingCounterOpen => IsOutside ? HasMerchantCounters : shop.Get<ShopStorefront>().IsShutterOpen;

    internal void CreateMerchantCounters(DestinationMerchant merchant)
    {
        var home = shop.HomeGrid(ShopArea.Counter);
        AwayCounter = new ShopGrid(home.Width, home.Height) { Session = shop, Area = ShopArea.Counter };
        AwayStock = new ShopGrid(merchant.StockWidth, merchant.StockHeight) { Session = shop, Area = ShopArea.FrontCounter };
        foreach (var grid in new[] { AwayCounter, AwayStock })
        {
            grid.SetTemperatureScope(shop.Temperatures);
            if (shop.Runtime != null) grid.Mount(shop.Runtime);
        }
    }

    internal void EnterMerchant(DestinationMerchant merchant)
    {
        if (!shop.Catalog.TryGetCustomer(merchant.Customer, out var definition) || definition.Trade == null)
            throw new InvalidOperationException("The destination requires a registered trading customer: " + merchant.Customer);
        CreateMerchantCounters(merchant);
        var visit = new ShopVisit(merchant.Customer);
        try { shop.StartVisit(visit, definition); }
        catch { visit.Dispose(); throw; }
        shop.OpenCustomerConversation();
    }

    internal void LeaveMerchant()
    {
        if (shop.CurrentVisit != null) shop.Depart();
        void ReturnGoods(IGameItem item) => ReturnToShop(item, ShopArea.Counter);
        AwayCounter.TransferContentsTo(ReturnGoods);
        AwayStock.TransferContentsTo(ReturnGoods);
        Outing.Ground?.TransferContentsTo(ReturnGoods);
        ReleaseMerchantCounters();
    }

    internal void ReleaseMerchantCounters()
    {
        if (AwayCounter == null) return;
        AwayCounter.Unmount(); AwayStock.Unmount();
        AwayCounter.DestroyContents(); AwayStock.DestroyContents();
        AwayCounter = AwayStock = null;
    }
}
