using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public partial class ShopSession
{
    private int stockingAheadDepth;

    /// <summary>One-based page of the current merchant's front counter, at home or at a destination.</summary>
    public int MerchantStockPage => FrontCounter.StockPage;
    public int MerchantStockPageCount => FrontCounter.StockPageCount;
    /// <summary>True while a destination or external merchant is staging paginated offers ahead of visit activation.</summary>
    public bool IsStockingAhead => stockingAheadDepth > 0;

    /// <summary>Clears existing staged front-counter stock and enters a staging scope for ahead-of-visit paginated stocking (matching upstream StockPageHelper.BeginStockingAhead/EndStockingAhead).</summary>
    public IDisposable BeginStockingAhead()
    {
        RequireServiceAccess();
        if (stockingAheadDepth == 0)
        {
            if (ActiveTrade != null)
                throw new InvalidOperationException("Cannot begin stocking ahead while a trade session is active.");
            if (consigned.Count > 0) WithdrawStock();
            else FrontCounter.ResetStockPages();
        }
        stockingAheadDepth = checked(stockingAheadDepth + 1);
        return new StockAheadScope(this);
    }

    /// <summary>Finalizes ahead-of-visit pagination for the active merchant visit, binding staged offers to <see cref="ActiveTrade"/> and publishing deferred <see cref="StockOffered"/> notifications.</summary>
    public int AdoptStockPages()
    {
        RequireServiceAccess();
        var visit = CurrentVisit;
        var trade = ActiveTrade;
        if (visit == null || trade == null || consigned.Count == 0) return 0;
        var staged = new List<IGameItem>(consigned.Count);
        foreach (var entry in consigned)
            if (entry.Value.HasValue && FrontCounter.Owns(entry.Key))
                staged.Add(entry.Key);
        foreach (var item in staged)
            if (ReferenceEquals(CurrentVisit, visit) && ReferenceEquals(ActiveTrade, trade) && IsPricedStock(item) && FrontCounter.Owns(item))
                trade.UpdateItem(visit, item);
        if (stockOffered != null)
        {
            foreach (var item in staged)
            {
                if (!ReferenceEquals(CurrentVisit, visit) || !ReferenceEquals(ActiveTrade, trade)) break;
                if (!IsPricedStock(item) || !FrontCounter.Owns(item)) continue;
                var offer = new ShopStockOffer(this, item);
                try { stockOffered.Publish(offer); }
                finally { offer.Close(); }
            }
        }
        return FrontCounter.StockPageCount;
    }

    private sealed class StockAheadScope : IDisposable
    {
        private readonly ShopSession session;
        private bool disposed;
        internal StockAheadScope(ShopSession session) => this.session = session;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (session.stockingAheadDepth > 0) session.stockingAheadDepth--;
        }
    }

    public bool TryShowMerchantStockPage(int page)
    {
        RequireServiceAccess();
        var counter = FrontCounter;
        if (!TradingCounterOpen || !CanDiscussTrade || page < 1 || page > counter.StockPageCount) return false;
        if (page == counter.StockPage) return true;
        using var transfer = ItemPossession.BeginTransfer();
        changing = true;
        try { counter.ShowStockPage(page); }
        finally { changing = false; }
        return true;
    }

    internal bool IsPricedStock(IGameItem item) => consigned.TryGetValue(item, out var price) && price.HasValue;
}

public partial class ShopGrid
{
    internal int StockPage { get; private set; } = 1;
    internal int StockPageCount { get; private set; } = 1;
    // Only the page receiving new overflow needs a packing grid. The pending entries own the items.
    private int packingPage;
    private bool[] occupied;

    internal void ShelveOffer(IGameItem item)
    {
        if (!TryShelveOffer(item))
            KeepForNextSpace(item); // Even an empty merchandise page is obstructed by the player's own goods.
    }

    internal bool TryShelveOffer(IGameItem item)
    {
        if (!ReserveStockPosition(item, out int page, out int x, out int y)) return false;
        AddPending(item, x, y, false, page);
        return true;
    }

    private bool ReserveStockPosition(IGameItem item, out int page, out int x, out int y)
    {
        page = StockPageCount;
        if (page != StockPage && TryPack(item, page, out x, out y)) return true;
        page = checked(StockPageCount + 1);
        if (!TryPack(item, page, out x, out y)) return false;
        StockPageCount = page;
        return true;
    }

    private bool TryPack(IGameItem item, int page, out int x, out int y)
    {
        var shape = item.Shape.Grid;
        int rot = item.Shape.Rotation;
        if (packingPage != page)
        {
            if (occupied?.Length != slots.Count) occupied = new bool[slots.Count];
            else Array.Clear(occupied, 0, occupied.Length);
            if (page <= StockPageCount)
                foreach (var entry in pending)
                    if (entry.Page == page) MarkFootprint(entry.Item, entry.X, entry.Y);
            packingPage = page;
        }
        x = y = 0;
        for (y = 0; y <= Height - shape.GetHeight(rot); y++)
            for (x = 0; x <= Width - shape.GetWidth(rot); x++)
                if (FitsPage(x, y))
                {
                    MarkFootprint(item, x, y);
                    return true;
                }
        return false;

        bool FitsPage(int x, int y)
        {
            for (int dy = 0; dy < shape.GetHeight(rot); dy++)
                for (int dx = 0; dx < shape.GetWidth(rot); dx++)
                {
                    if (!shape.Contains(dx, dy, rot)) continue;
                    if (occupied[grid.Index(x + dx, y + dy)]) return false;
                    var fixedItem = GetItem(x + dx, y + dy);
                    if (fixedItem != null && !Session.IsPagedStock(fixedItem)) return false;
                }
            return true;
        }
    }

    private void MarkFootprint(IGameItem item, int x, int y)
    {
        var shape = item.Shape.Grid;
        int rot = item.Shape.Rotation;
        for (int dy = 0; dy < shape.GetHeight(rot); dy++)
            for (int dx = 0; dx < shape.GetWidth(rot); dx++)
                if (shape.Contains(dx, dy, rot) && grid.Contains(x + dx, y + dy))
                    occupied[grid.Index(x + dx, y + dy)] = true;
    }

    internal void ShowStockPage(int page)
    {
        var visible = new List<SlotPlacement>(slots.Contents);
        packingPage = 0;
        foreach (var placement in visible)
        {
            var item = placement.Item;
            if (!Session.IsPagedStock(item) || !slots.ContainsItem(item)) continue;
            try { slots.TryExport(placement.MainIndex, out _); }
            finally
            {
                if (item.Lifecycle == ItemLifecycle.Alive && !item.IsHeld())
                    AddPending(item, placement.OriginIndex % Width, placement.OriginIndex / Width, false, StockPage);
            }
        }
        StockPage = page;
        eligiblePending = 0;
        foreach (var entry in pending)
            if (entry.Page == 0 || entry.Page == page) eligiblePending++;
        RetryPending();
        // A player can move their own goods between page visits. Repack only offers the new layout displaced.
        if (eligiblePending == 0) return;
        for (int i = 0; i < pending.Count; i++)
        {
            var entry = pending[i];
            if (entry.Page != page || !ReserveStockPosition(entry.Item, out int next, out int x, out int y)) continue;
            pending[i] = (x, y, entry.Item, false, next);
            eligiblePending--;
        }
    }

    internal void ReleaseShelvedOffer(IGameItem item)
    {
        if (!ReferenceEquals(item.Components.InventoryHolder, this)) return;
        int index = pending.FindIndex(p => ReferenceEquals(p.Item, item));
        if (index < 0 || pending[index].Page == 0) return;
        int oldPage = pending[index].Page;
        pending[index] = (0, 0, item, true, 0);
        if (oldPage != StockPage) eligiblePending++;
        if (oldPage == packingPage) packingPage = 0;
        lastRetryVersion = unchecked(slots.Version - 1);
    }

    internal void ResetStockPages()
    {
        StockPage = StockPageCount = 1;
        packingPage = 0;
        occupied = null;
    }
}
