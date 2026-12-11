using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>The actual items in the current visit's displayed barter bundle. The counter stores the items;
/// this component remembers which titles the visitor offers in exchange.</summary>
public sealed class CounterBarterGoods : ICounterBarterGoods, IReadOnlyList<IGameItem>, IHostComponentLifetime
{
    internal static readonly ResourceId Id = new("ps", "component", "counter_barter_goods");
    ResourceId IHostStateComponent.StateId => Id;
    private readonly ShopVisit visit;
    private ShopSession shop;
    private List<ItemReference> displayed = new();

    internal CounterBarterGoods(ShopVisit visit) => this.visit = visit;

    /// <summary>Get this visit's shared offer, including one restored before the shop was mounted.</summary>
    public static ICounterBarterGoods For(ShopSession shop, ShopVisit visit)
    {
        if (shop == null) throw new ArgumentNullException(nameof(shop));
        if (visit == null) throw new ArgumentNullException(nameof(visit));
        shop.RequireAccess();
        if (!visit.TryGet<ICounterBarterGoods>(out var goods)) visit.Set(goods = new CounterBarterGoods(visit));
        goods.Bind(shop);
        return goods;
    }

    public void Bind(ShopSession shop)
    {
        if (shop == null) throw new ArgumentNullException(nameof(shop));
        if (this.shop != null && this.shop != shop) throw new InvalidOperationException("Barter goods belong to another shop.");
        this.shop = shop;
    }

    /// <summary>Displayed titles in bundle order. A missing title leaves an empty entry and prevents partial delivery.</summary>
    public IReadOnlyList<IGameItem> Items => this;
    public int Count => Completed ? 0 : displayed.Count;
    public IGameItem this[int index] => !Completed ? displayed[index]?.Target : throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IGameItem> GetEnumerator()
    {
        if (Completed) yield break;
        foreach (var link in displayed) yield return link?.Target;
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    /// <summary>True after settlement, including during possession, receipt and trade callbacks.</summary>
    public bool Completed => Settlement.Completed;
    public CounterBarterSettlement Settlement { get; private set; } = new();
    private bool Active => shop.CurrentVisit == visit && visit.TryGet<ICounterBarterGoods>(out var current) && ReferenceEquals(current, this);
    private bool updating;
    private bool intact;
    public bool CanSettle => !updating && intact && !Completed;
    private int version;
    public int Version => unchecked(version + (Completed ? 1 : 0));

    /// <summary>Replace the displayed bundle with distinct, detached items. Failed admission leaves the previous offer in place.
    /// On success the visitor holds these items until withdrawal or settlement.</summary>
    public bool TryShow(IReadOnlyList<IGameItem> items, bool nearCenter = false)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        shop.RequireSessionThread();
        if (updating || shop.Get<ShopCounterTrade>().BarterSettling || !Active || items.Count == 0) return false;
        shop.RequireAccess();
        using var transfer = ItemPossession.BeginTransfer();
        updating = true;
        try
        {
            var next = new List<ItemReference>(items.Count);
            var distinct = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
            foreach (var item in items)
            {
                if (item?.Lifecycle != ItemLifecycle.Alive || item.IsHeld() || item.IsMounted || !ShopGrid.CanLift(item) ||
                    item.Components.Possession != null || VisitTradeStock.Contains(shop.CurrentVisit, item) || !distinct.Add(item)) return false;
                next.Add(ItemReference.To(item));
            }

            var previous = Completed ? null : displayed;
            var parked = new List<(ShopGrid Grid, IGameItem Item, int Origin)>();
            int staged = 0;
            bool installed = false;
            Exception failure = null;
            try
            {
                // Vacate the old footprint before deciding positions, including center-first rewards.
                // Keep its titles and exact instances until every new item has been admitted.
                if (previous != null)
                    foreach (var link in previous)
                    {
                        var old = link?.Target;
                        if (!shop.Get<ShopCounterTrade>().IsBarterGood(old)) continue;
                        var grid = shop.FrontCounter.Owns(old) ? shop.FrontCounter : shop.Counter;
                        if (!grid.TryGetPlacement(old, out var position)) continue;
                        parked.Add((grid, old, position.OriginIndex));
                        if (!shop.Get<ShopCounterTrade>().ParkBarterGood(grid, old)) return false;
                    }
                while (staged < next.Count)
                {
                    var item = next[staged++].Target;
                    if (!shop.Get<ShopCounterTrade>().PlaceCustomerProperty(item, nearCenter, notify: false)) return false;
                }
                if (!Active) return false;
                displayed = next;
                installed = true;
                version = unchecked(Version + 1);
                Settlement = new();
                intact = true;
                if (previous != null) Discard(previous);
            }
            catch (Exception error) { failure = error; throw; }
            finally
            {
                if (!installed)
                {
                    List<Exception> errors = null;
                    for (int i = staged - 1; i >= 0; --i)
                        try { shop.Get<ShopCounterTrade>().RemoveBarterGood(next[i].Target, destroy: false); }
                        catch (Exception error) { (errors ??= new()).Add(error); }
                    foreach (var old in parked)
                        if (!old.Item.IsHeld() && VisitTradeStock.Contains(shop.CurrentVisit, old.Item))
                            try { shop.Get<ShopCounterTrade>().RestoreParkedBarterGood(old.Grid, old.Item, old.Origin); }
                            catch (Exception error) { (errors ??= new()).Add(error); }
                    if (errors != null)
                    {
                        if (failure != null) errors.Insert(0, failure);
                        throw new AggregateException("Barter display rollback failed.", errors);
                    }
                }
            }
        }
        finally
        {
            updating = false;
            if (!Active) Withdraw();
        }
        shop.ActiveTrade?.UpdateItem(visit, null);
        return true;
    }

    /// <summary>Withdraw and destroy only this bundle's remaining visitor-owned items. Player contents are returned.</summary>
    public void Withdraw()
    {
        shop.RequireSessionThread();
        if (updating || shop.Get<ShopCounterTrade>().BarterSettling || shop.CurrentVisit != visit || Count == 0) return;
        shop.RequireAccess();
        using var transfer = ItemPossession.BeginTransfer();
        updating = true;
        try
        {
            var previous = displayed;
            displayed = new();
            intact = false;
            version++;
            Discard(previous);
        }
        finally { updating = false; }
        shop.ActiveTrade?.UpdateItem(visit, null);
    }

    void IHostComponentLifetime.OnRemoved()
    {
        // A live replacement owns a different bundle. Disposal of the visit already releases its stock.
        if (shop?.CurrentVisit == visit && visit.TryGet<ICounterBarterGoods>(out _)) Withdraw();
    }

    private void Discard(List<ItemReference> bundle)
    {
        List<Exception> errors = null;
        foreach (var link in bundle)
            try { shop.Get<ShopCounterTrade>().RemoveBarterGood(link?.Target, destroy: true); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors != null) throw new AggregateException("Barter withdrawal failed.", errors);
    }

    public void Relinquish(IGameItem item)
    {
        if (Completed) return;
        for (int i = 0; i < displayed.Count; i++)
            if (displayed[i] is { } link && (link.Target == null || ReferenceEquals(link.Target, item)))
            {
                displayed[i] = null;
                intact = false;
                version++;
            }
    }

    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        if (Completed) return new JObject { ["completed"] = true };
        if (displayed.Count == 0) return null;
        var items = new JArray();
        foreach (var link in displayed)
            items.Add(link?.Target is { } item ? factory.WriteReference(item) : JValue.CreateNull());
        return new JObject { ["items"] = items };
    }

    void IHostStateComponent.RestoreState(JObject state, IItemFactory factory)
    {
        if (state["completed"]?.Type == JTokenType.Boolean && (bool)state["completed"] && state.Count == 1)
        {
            displayed.Clear();
            Settlement = new(completed: true);
            intact = false;
            version++;
            return;
        }
        if (state["items"] is not JArray items || items.Count == 0 || state.Count != 1)
            throw new ArgumentException("Invalid barter goods.");
        var restored = new List<ItemReference>(items.Count);
        var distinct = new HashSet<ItemReference>();
        foreach (var token in items)
        {
            var link = factory.ReadReference(token);
            if (link != null && !distinct.Add(link)) throw new ArgumentException("Duplicate barter good.");
            restored.Add(link);
        }
        displayed = restored;
        intact = !restored.Contains(null);
        Settlement = new();
        version++;
    }
}
