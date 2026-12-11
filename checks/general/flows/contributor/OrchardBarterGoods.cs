using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace Orchard;

public sealed class OrchardBarterGoods : ICounterBarterGoods
{
    public static readonly ResourceId Id = ResourceId.Parse("orchard_barter::component/rewards");
    private readonly List<ItemReference> selected = new();
    private ShopSession shop;
    public ResourceId StateId => Id;
    public IReadOnlyList<IGameItem> Items => selected.Select(link => link?.Target).ToArray();
    public CounterBarterSettlement Settlement { get; private set; } = new();
    public Action BeforeRead { get; set; }
    public bool CanSettle
    {
        get
        {
            var before = BeforeRead;
            BeforeRead = null;
            before?.Invoke();
            return !Settlement.Completed && selected.Count > 0 && selected.All(link => link?.Target != null);
        }
    }
    public int Version { get; private set; }
    public void Bind(ShopSession shop) => this.shop = shop;

    public IGameItem TakeBack(IGameItem item) =>
        Items.Contains(item) && shop.Get<ShopCounterTrade>().TryWithdrawCustomerProperty(item, destroy: false) ? item : null;

    public bool TryShow(IReadOnlyList<IGameItem> items, bool nearCenter = false)
    {
        Withdraw();
        Settlement = new CounterBarterSettlement();
        foreach (var item in items)
        {
            if (!shop.Get<ShopCounterTrade>().PlaceCustomerProperty(item, nearCenter))
            {
                Withdraw();
                return false;
            }
            selected.Add(ItemReference.To(item));
        }
        Version++;
        return true;
    }

    public void Withdraw()
    {
        var former = Items;
        selected.Clear();
        Version++;
        if (Settlement.Completed) return;
        foreach (var item in former)
            if (item != null) shop.Get<ShopCounterTrade>().TryWithdrawCustomerProperty(item);
    }

    public void Relinquish(IGameItem item)
    {
        int index = selected.FindIndex(link => ReferenceEquals(link?.Target, item));
        if (index < 0) return;
        selected[index] = null;
        Version++;
    }

    public JObject SaveState(IItemFactory factory)
    {
        var links = new JArray();
        if (!Settlement.Completed)
            foreach (var item in Items)
                links.Add(item == null ? JValue.CreateNull() : factory.WriteReference(item));
        return new JObject { ["done"] = Settlement.Completed, ["links"] = links };
    }

    public void RestoreState(JObject state, IItemFactory factory)
    {
        selected.Clear();
        Settlement = new CounterBarterSettlement((bool)state["done"]);
        foreach (var token in (JArray)state["links"]) selected.Add(factory.ReadReference(token));
        Version++;
    }
}
