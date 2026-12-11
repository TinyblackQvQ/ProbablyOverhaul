using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>The reward goods still offered by this visitor. The shop owns the actual items and saves them once.</summary>
internal sealed class OrderRewardStock : IHostStateComponent
{
    internal static readonly ResourceId Id = new("ps", "component", "equipment_reward_stock");
    public ResourceId StateId => Id;
    private readonly List<ItemReference> items = new();

    internal static OrderRewardStock For(ShopVisit visit)
    {
        if (!visit.TryGet<OrderRewardStock>(out var stock)) visit.Set(stock = new OrderRewardStock());
        return stock;
    }

    internal IEnumerable<IGameItem> Offered
    {
        get { foreach (var link in items) if (link.Target is { } item) yield return item; }
    }

    internal void Track(IGameItem item) => items.Add(ItemReference.To(item));
    internal bool Contains(IGameItem item) => items.Exists(link => ReferenceEquals(link.Target, item));
    internal void Release(IGameItem item) => items.RemoveAll(link => link.Target == null || ReferenceEquals(link.Target, item));

    internal void Withdraw(ShopSession shop)
    {
        foreach (var link in items.ToArray())
            if (link.Target is not { } item || !shop.IsCustomerStock(item) || shop.TryWithdrawCustomerProperty(item)) items.Remove(link);
    }

    public JObject SaveState(IItemFactory factory)
    {
        var links = new JArray();
        foreach (var link in items)
            if (link.Target is { } item) links.Add(factory.WriteReference(item));
        return links.Count == 0 ? null : new JObject { ["items"] = links };
    }

    public void RestoreState(JObject state, IItemFactory factory)
    {
        if (state["items"] is not JArray saved) throw new ArgumentException("Missing order reward goods.");
        var restored = new List<ItemReference>(saved.Count);
        foreach (var token in saved)
            restored.Add(factory.ReadReference(token) ?? throw new ArgumentException("Invalid order reward item link."));
        items.Clear();
        items.AddRange(restored);
    }
}
