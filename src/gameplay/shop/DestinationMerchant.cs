using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>The registered merchant's arrival populates a fresh stock counter. Both parties use the normal trade session.</summary>
public sealed class DestinationMerchant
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

public sealed partial class ShopSession
{
    private ShopGrid awayCounter, awayStock;
    public bool HasMerchantCounters => awayCounter != null;
    internal bool TradingCounterOpen => IsOutside ? HasMerchantCounters : IsShutterOpen;

    private void CreateMerchantCounters(DestinationMerchant merchant)
    {
        var home = HomeGrid(ShopArea.Counter);
        awayCounter = new ShopGrid(home.Width, home.Height) { Session = this, Area = ShopArea.Counter };
        awayStock = new ShopGrid(merchant.StockWidth, merchant.StockHeight) { Session = this, Area = ShopArea.FrontCounter };
        foreach (var grid in new[] { awayCounter, awayStock })
        {
            grid.SetTemperatureScope(Temperatures);
            if (runtime != null) grid.Mount(runtime);
        }
    }

    private void EnterMerchant(DestinationMerchant merchant)
    {
        if (!Catalog.TryGetCustomer(merchant.Customer, out var definition) || definition.Trade == null)
            throw new InvalidOperationException("The destination requires a registered trading customer: " + merchant.Customer);
        CreateMerchantCounters(merchant);
        var visit = new ShopVisit(merchant.Customer);
        try { StartVisit(visit, definition); }
        catch { visit.Dispose(); throw; }
        OpenCustomerConversation();
    }

    private void UnpackMerchantCounter()
    {
        foreach (var pocket in equippedPockets)
        {
            var slot = Hand(pocket);
            var item = Player.Carry[slot];
            if (item == null || !MayLeaveOnGround(item) || awayCounter.FindInput(item) < 0 || !Player.Carry.TryUnequip(slot,out _)) continue;
            try { awayCounter.PlaceInFirstSpace(item); }
            finally { if (!item.IsHeld() && item.Lifecycle == Items.ItemLifecycle.Alive && !Player.Carry.TryEquip(slot,item)) awayCounter.RestoreDetached(item); }
        }
    }

    private void LeaveMerchant()
    {
        if (CurrentVisit != null) Depart();
        awayCounter.TransferContentsTo(ReturnToShop);
        awayStock.TransferContentsTo(ReturnToShop);
        Outing.Ground?.TransferContentsTo(ReturnToShop);
        ReleaseMerchantCounters();
    }

    private void ReleaseMerchantCounters()
    {
        if (awayCounter == null) return;
        awayCounter.Unmount(); awayStock.Unmount();
        awayCounter.DestroyContents(); awayStock.DestroyContents();
        awayCounter = awayStock = null;
    }
}
