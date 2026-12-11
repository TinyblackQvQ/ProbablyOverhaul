using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class ShopPhoneServices : IComponent
{
    private readonly ShopSession shop;
    private readonly HashSet<ResourceId> purchasedUpgrades = new();
    internal ShopPhoneServices(ShopSession shop) => this.shop = shop;
    public bool HasPhoneUpgrade(ResourceId id) => purchasedUpgrades.Contains(id);

    public bool CanUsePhoneService(PhoneServiceDefinition entry)
    {
        if (shop.Get<RunOutcome>().Ending != null || shop.Get<ShopTravel>().IsOutside || entry.Cost > shop.Player.Get<IPlayerWallet>().Balance || entry.OneTime && HasPhoneUpgrade(entry.Id) ||
            !shop.Catalog.TryGetPhoneService(entry.Id, out var registered) || !ReferenceEquals(entry, registered)) return false;
        foreach (var prerequisite in entry.Prerequisites)
            if (!HasPhoneUpgrade(prerequisite)) return false;
        return entry.Available.Value(shop);
    }

    public bool TryUsePhoneService(ResourceId id)
    {
        shop.RequireServiceAccess();
        if (!shop.Catalog.TryGetPhoneService(id, out var entry) || !CanUsePhoneService(entry)) return false;
        var wallet = shop.Player.Get<IPlayerWallet>();
        long balance = wallet.Balance;
        long cost = entry.Cost;
        if (balance < cost) return false;
        wallet.SetBalance(balance - cost);
        if (entry.OneTime) purchasedUpgrades.Add(id);
        try { shop.InvokeService(entry.Apply.Value); }
        catch
        {
            if (entry.OneTime) purchasedUpgrades.Remove(id);
            wallet.SetBalance(balance);
            throw;
        }
        shop.shopEvents.Publish(new PhoneServicePurchased(id));
        return true;
    }

    internal void Write(JObject data)
    {
        var upgrades = new JArray();
        foreach (var id in purchasedUpgrades) upgrades.Add(id.FullId);
        data["phoneUpgrades"] = upgrades;
    }

    internal void Read(JObject data)
    {
        var upgrades = new List<ResourceId>();
        if (data["phoneUpgrades"] is JArray saved)
        {
            foreach (var id in saved)
            {
                if (id.Type != JTokenType.String) throw new ArgumentException("Expected a saved phone upgrade ID.", nameof(data));
                upgrades.Add(ResourceId.Parse(id.Value<string>()));
            }
        }
        else if (data["phoneUpgrades"] != null)
            throw new ArgumentException("Expected an array of saved phone upgrades.", nameof(data));
        purchasedUpgrades.Clear();
        purchasedUpgrades.UnionWith(upgrades);
    }
}
