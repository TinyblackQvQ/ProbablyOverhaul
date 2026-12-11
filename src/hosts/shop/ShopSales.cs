using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public readonly struct ShopSale
{
    public IGameItem Item { get; }
    public long Paid { get; }
    internal ShopSale(IGameItem item, long paid) { Item = item; Paid = paid; }
}

/// <summary>Goods bought during one visit, kept for feedback at the next business opening.</summary>
public class CustomerPurchases
{
    public ResourceId Customer { get; }
    public int Day { get; }
    public IReadOnlyList<ShopSale> Sales { get; }
    private readonly List<ShopSale> sales = new();
    internal CustomerPurchases(ResourceId customer, int day)
    {
        Customer = customer;
        Day = day;
        Sales = sales.AsReadOnly();
    }
    internal void Receive(IGameItem item, long price)
    {
        sales.Add(new ShopSale(item, price));
        item.Destroyed += Remove;
    }
    internal void Remove(IGameItem item)
    {
        for (int i = 0; i < sales.Count; i++)
            if (ReferenceEquals(sales[i].Item, item)) { sales.RemoveAt(i); break; }
        item.Destroyed -= Remove;
    }
    internal void Release()
    {
        List<Exception> errors = null;
        while (sales.Count != 0)
        {
            int i = sales.Count - 1;
            var item = sales[i].Item;
            sales.RemoveAt(i);
            item.Destroyed -= Remove;
            try { item.Destroy(); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        if (errors != null) throw new AggregateException(errors);
    }
    internal JObject Save(IItemFactory factory) => new()
    {
        ["customer"] = Customer.FullId, ["day"] = Day,
        ["items"] = factory.SaveMany(sales.Select(s => s.Item)),
        ["paid"] = new JArray(sales.Select(s => s.Paid))
    };
    internal static CustomerPurchases Read(JToken value, IItemFactory factory, ResourceId? expected = null)
    {
        if (value is not JObject obj || obj["customer"]?.Type != JTokenType.String ||
            obj["day"]?.Type != JTokenType.Integer || (int)obj["day"] < 1 ||
            obj["items"] is not JObject items || items["items"] is not JArray roots ||
            obj["paid"] is not JArray paid || paid.Count != roots.Count)
            throw new ArgumentException("Invalid sold goods.");
        var customer = ResourceId.Parse((string)obj["customer"]);
        if (customer.Kind != "customer" || expected.HasValue && !expected.Value.Equals(customer))
            throw new ArgumentException("Invalid buyer of sold goods.");
        foreach (var price in paid)
            if (price.Type != JTokenType.Integer || (long)price < 0) throw new ArgumentException("Invalid sale price.");
        var batch = new CustomerPurchases(customer, (int)obj["day"]);
        var restored = factory.RestoreMany(items);
        for (int i = 0; i < restored.Count; i++) batch.Receive(restored[i], (long)paid[i]);
        return batch;
    }
}

/// <summary>Runs synchronously while the purchased items are still available. Queued follow-ups own their own data.</summary>
public readonly struct ShopSalesReview
{
    public IReadOnlyList<CustomerPurchases> Buyers { get; }
    internal ShopSalesReview(IReadOnlyList<CustomerPurchases> buyers) { Buyers = buyers; }
}

public sealed class ShopSalesHistory : Components.IComponent
{
    private readonly ShopSession shop;
    internal ShopSalesHistory(ShopSession shop) => this.shop = shop;

    private readonly List<CustomerPurchases> pastSales = new();
    internal bool Reviewing { get; private set; }
    public IEventSource<ShopSalesReview> ReviewingSales => shop.shopEvents.GetSource<ShopSalesReview>();
    internal void KeepVisitorPurchases()
    {
        if (shop.CurrentVisit?.Get<VisitTrading>().FilePurchases() is CustomerPurchases batch) pastSales.Add(batch);
    }
    internal void ReviewPreviousSales()
    {
        // Outstanding sales are chronological. Reopening during the same day keeps today's purchases.
        int count = 0;
        while (count < pastSales.Count && pastSales[count].Day < shop.Day) count++;
        if (count == 0) return;
        var due = pastSales.GetRange(0, count);
        pastSales.RemoveRange(0, count);
        Reviewing = true;
        try { shop.shopEvents.Publish(new ShopSalesReview(due.AsReadOnly())); }
        finally
        {
            try { ReleaseSales(due); }
            finally { Reviewing = false; }
        }
    }
    internal void Clear() => ReleaseSales(pastSales);

    private static void ReleaseSales(List<CustomerPurchases> batches)
    {
        List<Exception> errors = null;
        foreach (var batch in batches)
            try { batch.Release(); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        batches.Clear();
        if (errors != null) throw new AggregateException(errors);
    }
    internal void WritePastSales(JObject data, IItemFactory factory)
    {
        if (pastSales.Count != 0) data["pastSales"] = new JArray(pastSales.Where(b => b.Sales.Count != 0).Select(b => b.Save(factory)));
    }
    internal void ReadPastSales(JObject data, IItemFactory factory)
    {
        if (data["pastSales"] == null) return;
        if (data["pastSales"] is not JArray entries) throw new ArgumentException("Invalid past sales.");
        foreach (var entry in entries) pastSales.Add(CustomerPurchases.Read(entry, factory));
    }
}
