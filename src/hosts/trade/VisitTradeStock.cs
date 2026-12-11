using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>The physical goods committed to one customer visit, shared by its live trade sessions and stock providers.</summary>
public sealed class VisitTradeStock : IHostStateComponent, IHostComponentLifetime
{
    public static VisitTradeStock Find(ShopVisit visit) => visit?.TryGet<VisitTradeStock>(out var stock) == true ? stock : null;
    public static IEnumerable<IGameItem> Items(ShopVisit visit) => Find(visit)?.Entries.Keys ?? Array.Empty<IGameItem>();
    public static bool Contains(ShopVisit visit, IGameItem item) => item != null && Find(visit)?.Entries.ContainsKey(item) == true;
    public static bool IsPriced(ShopVisit visit, IGameItem item) =>
        item != null && Find(visit)?.Entries.TryGetValue(item, out var terms) == true && terms.Basis.HasValue;

    public static ResourceId Id { get; } = new("ps", "component", "customer_stock");
    public ResourceId StateId => Id;
    private readonly ShopSession shop;
    private readonly ShopVisit visit;
    private readonly Dictionary<IGameItem, CustomerStockTerms> entries = new(ItemReferenceComparer.Instance);
    private int priced;
    public IReadOnlyDictionary<IGameItem, CustomerStockTerms> Entries { get; }
    public bool HasPricedGoods => priced != 0;
    public IGameItem CommissionWorkpiece { get; private set; }

    internal VisitTradeStock(ShopSession shop, ShopVisit visit)
    {
        this.shop = shop ?? throw new ArgumentNullException(nameof(shop));
        this.visit = visit ?? throw new ArgumentNullException(nameof(visit));
        Entries = new ReadOnlyDictionary<IGameItem, CustomerStockTerms>(entries);
    }

    /// <summary>Take custody of a displayed item without assigning a price or changing its owner.</summary>
    public bool TryTakeCustody(IGameItem item)
    {
        using var transfer = ItemPossession.BeginTransfer();
        shop.RequireAccess();
        if (shop.CurrentVisit != visit || item == null || !shop.FrontCounter.Contains(item) && !shop.Counter.Contains(item))
            return false;
        bool wasStock = entries.ContainsKey(item);
        SetTerms(item, default);
        if (wasStock && visit.TryGet<ICounterBarterGoods>(out var goods)) goods.Relinquish(item);
        shop.ActiveTrade?.UpdateItem(visit, item);
        return true;
    }

    /// <summary>Release a displayed item from the visit without a sale.</summary>
    public bool TryReleaseCustody(IGameItem item)
    {
        using var transfer = ItemPossession.BeginTransfer();
        shop.RequireAccess();
        if (shop.CurrentVisit != visit || !Release(item)) return false;
        if (visit.TryGet<ICounterBarterGoods>(out var goods)) goods.Relinquish(item);
        shop.ActiveTrade?.UpdateItem(visit, item);
        return true;
    }

    /// <summary>List or reprice an item already on either counter. Settlement transfers title.</summary>
    public bool TryConsign(IGameItem item, long price, bool applyMarket = false, int adjustmentPercent = 0,
        ResourceId? adjustmentReason = null)
    {
        using var transfer = ItemPossession.BeginTransfer();
        shop.RequireAccess();
        var trade = shop.ActiveTrade;
        if (trade is not { IsClosed: false } || trade.Second != visit || item == null || price < 0 ||
            ReferenceEquals(item, CommissionWorkpiece) || !shop.FrontCounter.Contains(item) && !shop.Counter.Contains(item))
            return false;
        if (!IsPriced(visit, item) && !shop.Catalog.AllowsNewOffer.Value(shop, item)) return false;
        if (trade.IsClosed || shop.ActiveTrade != trade || !shop.FrontCounter.Contains(item) && !shop.Counter.Contains(item))
            return false;
        SetTerms(item, new CustomerStockTerms(price, applyMarket, adjustmentPercent, adjustmentReason));
        trade.UpdateItem(visit, item);
        return true;
    }

    public void SetTerms(IGameItem item, CustomerStockTerms terms, bool commission = false)
    {
        shop.RequireSessionThread();
        if (!ReferenceEquals(shop.CurrentVisit, visit) || !ReferenceEquals(visit.Get<VisitTradeStock>(), this))
            throw new InvalidOperationException("Customer stock belongs to the active visit.");
        if (!shop.Counter.Owns(item) && !shop.FrontCounter.Owns(item))
            throw new ArgumentException("Only counter items can be listed or repriced.", nameof(item));
        Record(item, terms, commission);
    }

    /// <summary>Record custody while placing a detached item. Its physical location determines success.</summary>
    public bool TryReceive(IGameItem item, CustomerStockTerms terms, Action place)
    {
        shop.RequireSessionThread();
        if (place == null) throw new ArgumentNullException(nameof(place));
        if (shop.CurrentVisit != visit || !ReferenceEquals(Find(visit), this) ||
            item?.Lifecycle != ItemLifecycle.Alive || item.IsMounted || item.IsHeld() ||
            item.Components.Possession != null || entries.ContainsKey(item)) return false;
        var counter = shop.FrontCounter;
        var scales = shop.Counter;
        using var transfer = ItemPossession.BeginTransfer();
        try
        {
            Record(item, terms, false);
            place();
            return counter.Owns(item) || scales.Owns(item);
        }
        finally { if (!counter.Owns(item) && !scales.Owns(item)) Release(item); }
    }

    private void Record(IGameItem item, CustomerStockTerms terms, bool commission)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive) throw new ArgumentException("Expected a live stock item.");
        if (terms.Basis.HasValue && (commission || ReferenceEquals(CommissionWorkpiece, item)) ||
            commission && CommissionWorkpiece != null && !ReferenceEquals(CommissionWorkpiece, item))
            throw new ArgumentException("A commission requires one unpriced workpiece.");
        bool added = !entries.TryGetValue(item, out var previous);
        if (added) item.Destroyed += Destroyed;
        if (previous.Basis.HasValue != terms.Basis.HasValue) priced += terms.Basis.HasValue ? 1 : -1;
        entries[item] = terms;
        if (commission) CommissionWorkpiece = item;
        if (added) ItemPossession.Transfer(item, null);
        else if (!previous.Basis.HasValue && terms.Basis.HasValue && visit.TryGet<ICounterBarterGoods>(out var barter))
            barter.Relinquish(item);
    }

    public bool Release(IGameItem item)
    {
        shop.RequireSessionThread();
        if (item == null || !entries.Remove(item, out var previous)) return false;
        if (previous.Basis.HasValue) priced--;
        if (ReferenceEquals(CommissionWorkpiece, item)) CommissionWorkpiece = null;
        item.Destroyed -= Destroyed;
        if (ReferenceEquals(shop.CurrentVisit, visit))
        {
            if (item.Lifecycle == ItemLifecycle.Alive && (shop.Counter.Owns(item) || shop.FrontCounter.Owns(item)))
            {
                shop.FrontCounter.ReleaseShelvedOffer(item);
                ItemPossession.Transfer(item, shop.Player.HeldItems);
            }
            if (entries.Count == 0) shop.FrontCounter.ResetStockPages();
        }
        return true;
    }

    /// <summary>Withdraw outstanding listings at this visit's counters. Unsold player property stays in place.</summary>
    public void WithdrawAll()
    {
        shop.RequireSessionThread();
        if (!ReferenceEquals(shop.CurrentVisit, visit)) return;
        using var transfer = ItemPossession.BeginTransfer();
        foreach (var item in new List<IGameItem>(entries.Keys))
        {
            if (!entries.ContainsKey(item)) continue;
            if (shop.Player.OwnerId.Equals(item.OwnerId))
            {
                Release(item);
                continue;
            }
            if (!shop.FrontCounter.RemoveStock(item)) shop.Counter.RemoveStock(item);
            Release(item);
            shop.Get<ShopCounterTrade>().ReturnPlayerContents(item);
            item.Destroy();
        }
        shop.FrontCounter.ResetStockPages();
    }

    private void Destroyed(IGameItem item)
    {
        Release(item);
        if (visit.TryGet<ICounterBarterGoods>(out var barter)) barter.Relinquish(item);
    }

    public JObject SaveState(IItemFactory factory)
    {
        var rows = new JArray();
        foreach (var pair in entries)
        {
            var item = pair.Key;
            if (!shop.Counter.Owns(item) && !shop.FrontCounter.Owns(item))
                throw new InvalidOperationException("Finish transferring counter goods before saving this visit.");
            var terms = pair.Value;
            var row = new JObject { ["item"] = factory.WriteReference(item) };
            if (terms.Basis.HasValue) row["price"] = terms.Basis.Value;
            if (terms.Market) row["market"] = true;
            if (terms.Adjustment != 0) row["adjustment"] = terms.Adjustment;
            if (terms.Reason.HasValue) row["reason"] = terms.Reason.Value.FullId;
            if (item == CommissionWorkpiece) row["commission"] = true;
            JArray retained = null;
            ItemContents.VisitDescendants(item, child =>
            {
                if (!shop.Player.HeldItems.Contains(child)) return false;
                (retained ??= new()).Add(factory.WriteReference(child));
                return true;
            });
            if (retained != null) row["retained"] = retained;
            rows.Add(row);
        }
        return new JObject { ["entries"] = rows };
    }

    public void RestoreState(JObject state, IItemFactory factory)
    {
        if (state["entries"] is not JArray rows || entries.Count != 0)
            throw new ArgumentException("Expected a snapshot for an empty customer stock.");
        foreach (var token in rows)
        {
            if (token is not JObject row || factory.ReadReference(row["item"])?.Target is not { } item ||
                item.IsHeld() || item.IsMounted || entries.ContainsKey(item))
                throw new ArgumentException("Missing, held or duplicate stock item.");
            if (row["price"] is { Type: not JTokenType.Integer } || row["adjustment"] is { Type: not JTokenType.Integer } ||
                row["market"] is { Type: not JTokenType.Boolean } || row["commission"] is { Type: not JTokenType.Boolean } ||
                row["reason"] is { Type: not JTokenType.String })
                throw new ArgumentException("Invalid stock terms.");
            var terms = new CustomerStockTerms((long?)row["price"], row.Value<bool>("market"), row.Value<int>("adjustment"),
                row["reason"] != null ? ResourceId.Parse((string)row["reason"]) : null);
            Record(item, terms, row.Value<bool>("commission"));
            if (row["retained"] == null) continue;
            if (row["retained"] is not JArray saved) throw new ArgumentException("Invalid retained property.");
            var retained = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
            foreach (var link in saved)
                if (factory.ReadReference(link)?.Target is not { } part || !retained.Add(part))
                    throw new ArgumentException("Missing or duplicate retained property.");
            ItemContents.VisitDescendants(item, child =>
            {
                if (!retained.Remove(child)) return false;
                ItemPossession.Transfer(child, shop.Player.HeldItems);
                return true;
            });
            if (retained.Count != 0) throw new ArgumentException("Retained property must belong to this stock item.");
        }
    }

    public void OnRemoved()
    {
        foreach (var item in entries.Keys) item.Destroyed -= Destroyed;
        entries.Clear();
        priced = 0;
        CommissionWorkpiece = null;
    }
}
