using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Build rewards on detached items before charging the player.</summary>
public sealed class NetworkUpgradeDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public DialogueText Title { get; }
    public long Cost { get; }
    /// <summary>A consumed upgrade can be purchased again after this many days from the last purchase.</summary>
    public int? RenewalDays { get; set; }
    public int RenewalCostMultiplier { get; set; } = 1;
    public long RenewalCostIncrease { get; set; }
    public IReadOnlyList<ResourceId> Prerequisites { get; }
    public Action<ShopSession> ApplyToShop { get; set; }
    internal Action<NetworkUpgradeRewards> Rewards { get; }
    public NetworkUpgradeDefinition(ResourceId id, DialogueText title, long cost,
        Action<NetworkUpgradeRewards> rewards = null, params ResourceId[] prerequisites)
    {
        if (id.Kind != "network_upgrade") throw new ArgumentException("Expected a network upgrade ID.",nameof(id));
        if (cost < 0) throw new ArgumentOutOfRangeException(nameof(cost));
        Id = id; Title = title ?? throw new ArgumentNullException(nameof(title)); Cost = cost; Rewards = rewards;
        Prerequisites = Array.AsReadOnly((ResourceId[])prerequisites.Clone());
    }
}

public sealed class NetworkUpgradeRewards
{
    private List<IGameItem> items;
    public IItemFactory Factory { get; }
    public Func<string,string,string> Text { get; }
    internal NetworkUpgradeRewards(IItemFactory factory,List<IGameItem> items,Func<string,string,string> text)
    { Factory = factory; this.items = items; Text = text; }
    internal void Close() => items = null;
    public void Add(ResourceId id, Action<IGameItem> prepare = null, int count = 1)
    {
        if (items == null) throw new InvalidOperationException("This reward batch is closed.");
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        for (int i = 0; i < count; i++)
        {
            var item = Factory.Create(id);
            items.Add(item);
            prepare?.Invoke(item);
        }
    }
}

internal static class NetworkUpgradeRegistration
{
    internal static void Validate(NetworkUpgradeDefinition value)
    {
        if (value.RenewalDays < 0 || value.RenewalCostMultiplier < 1 || value.RenewalCostIncrease < 0)
            throw new ArgumentException("Invalid network renewal terms.");
    }

    internal static void ValidatePrerequisites(IReadOnlyDictionary<ResourceId, NetworkUpgradeDefinition> network)
    {
        var done = new HashSet<ResourceId>();
        var visiting = new HashSet<ResourceId>();
        void Visit(NetworkUpgradeDefinition upgrade)
        {
            if (done.Contains(upgrade.Id)) return;
            if (!visiting.Add(upgrade.Id)) throw new InvalidOperationException("Cyclic network prerequisite at " + upgrade.Id);
            foreach (var id in upgrade.Prerequisites)
            {
                if (!network.TryGetValue(id, out var prerequisite)) throw new InvalidOperationException("Unknown network prerequisite " + id);
                Visit(prerequisite);
            }
            visiting.Remove(upgrade.Id);
            done.Add(upgrade.Id);
        }
        foreach (var entry in network.Values) Visit(entry);
    }
}

public readonly struct NetworkUpgradePurchase
{
    public ResourceId Upgrade { get; }
    internal NetworkUpgradePurchase(ResourceId upgrade) => Upgrade=upgrade;
}

public sealed class NetworkAccount : ProbablyOverhaul.Components.IComponent
{
    private readonly ShopSession ownerShop;
    internal NetworkAccount(ShopSession shop) => ownerShop = shop;
    internal static FlowOrdering DefineFlow(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, writer => writer.RegisterShopState(
            static shop => new NetworkAccount(shop), static (state, data) => state.WriteNetworkUpgrades(data), static (state, data) => state.ReadNetworkUpgrades(data)));
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, writer => writer.OnShopCreated(shop => shop.ExchangeSettled += receipt =>
        {
            if (shop.Difficulty?.TradeFavorRate is > 0m)
                shop.Get<NetworkAccount>().AddNetworkFavor((long)decimal.Round(receipt.QuotedPrice * shop.Difficulty.TradeFavorRate));
        }));
        return plan.DefineDefinitions(BuiltInFlows.NetworkUpgrades, NetworkUpgradeRegistration.Validate, NetworkUpgradeRegistration.ValidatePrerequisites);
    }


    private readonly struct NetworkPurchase
    {
        public readonly int Day, Count;
        public readonly bool Held;
        public NetworkPurchase(int day, int count, bool held) { Day = day; Count = count; Held = held; }
    }
    internal long Revision { get; private set; }
    private Dictionary<ResourceId,NetworkPurchase> networkPurchases = new();
    public Events.IEventSource<NetworkUpgradePurchase> NetworkUpgradePurchased => ownerShop.Events.GetEvent<NetworkUpgradePurchase>();
    public int? PurchasedOn(ResourceId id) => networkPurchases.TryGetValue(id,out var purchase) && purchase.Held ? purchase.Day : null;
    public bool HasNetworkUpgrade(ResourceId id) => networkPurchases.TryGetValue(id,out var purchase) && purchase.Held;
    public int NetworkFavor => ownerShop.Player.Properties.GetOrDefault(ShopPlayerProperties.NetworkFavor);
    internal void AddNetworkFavor(long value)
    {
        if (value > 0) ownerShop.Player.Properties.Set(ShopPlayerProperties.NetworkFavor,(int)Math.Min(int.MaxValue,NetworkFavor + (decimal)value));
    }
    internal int NetworkCooldown(NetworkUpgradeDefinition upgrade) =>
        upgrade.RenewalDays is int days && networkPurchases.TryGetValue(upgrade.Id,out var previous) && previous.Day >= 0
            ? (int)Math.Clamp((long)previous.Day + days - ownerShop.Day,0,int.MaxValue) : 0;
    internal bool PurchasedYesterday(ResourceId id) => networkPurchases.TryGetValue(id,out var purchase) &&
        purchase.Held && purchase.Day >= 0 && purchase.Day == ownerShop.Day-1;

    public long NetworkPrice(NetworkUpgradeDefinition upgrade)
    {
        decimal factor = ownerShop.Difficulty?.UpgradePriceMultiplier ?? 1;
        factor *= Math.Max(0m, 100m - ownerShop.Player.Properties.GetOrDefault(ShopReputationProperties.NetworkDiscountPercent)) / 100m;
        if (ownerShop.Player.Properties.TryGet(ShopPlayerProperties.NetworkPricePercent, out int percent)) factor *= percent / 100m;
        networkPurchases.TryGetValue(upgrade.Id, out var purchase);
        decimal basis = Math.Min(long.MaxValue, upgrade.Cost + (decimal)upgrade.RenewalCostIncrease * purchase.Count);
        decimal amount = decimal.Round(basis * factor);
        long price = (long)Math.Clamp(amount, 0, long.MaxValue);
        if (upgrade.RenewalCostMultiplier <= 1 || price == 0) return price;
        for (int i = 0; i < purchase.Count; i++)
        {
            if (price > long.MaxValue / upgrade.RenewalCostMultiplier) return long.MaxValue;
            price *= upgrade.RenewalCostMultiplier;
        }
        return price;
    }

    public bool TryConsumeNetworkUpgrade(ResourceId id)
    {
        ownerShop.RequireServiceAccess();
        if (!ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(id,out var upgrade) || !upgrade.RenewalDays.HasValue ||
            !networkPurchases.TryGetValue(id,out var purchase) || !purchase.Held) return false;
        networkPurchases[id] = new NetworkPurchase(purchase.Day, purchase.Count, false);
        Revision++;
        return true;
    }

    /// <summary>Enable a starting scenario's existing connections without charging or delivering purchase rewards.</summary>
    public void GrantNetworkAccess(ResourceId id)
    {
        ownerShop.RequireServiceAccess();
        if (!ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(id,out _)) throw new ArgumentException("Unknown network upgrade.",nameof(id));
        if (networkPurchases.TryAdd(id,new NetworkPurchase(-1,0,true))) Revision++;
    }
    public bool CanPurchaseNetworkUpgrade(NetworkUpgradeDefinition upgrade)
    {
        if (upgrade == null || ownerShop.Ending != null || ownerShop.IsOutside || (decimal)ownerShop.Player.Credits + NetworkFavor < NetworkPrice(upgrade) || HasNetworkUpgrade(upgrade.Id) ||
            !ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(upgrade.Id,out var entry) || !ReferenceEquals(entry,upgrade)) return false;
        if (networkPurchases.TryGetValue(upgrade.Id,out var previous) && previous.Day >= 0 &&
            (!upgrade.RenewalDays.HasValue || (long)ownerShop.Day - previous.Day < upgrade.RenewalDays.Value)) return false;
        foreach (var id in upgrade.Prerequisites) if (!HasNetworkUpgrade(id)) return false;
        return true;
    }
    public bool TryPurchaseNetworkUpgrade(ResourceId id)
    {
        ownerShop.RequireServiceAccess();
        if (!ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(id,out var entry) || !CanPurchaseNetworkUpgrade(entry)) return false;
        ownerShop.InvokeService(_ =>
        {
            var items = new List<IGameItem>();
            var batch = new NetworkUpgradeRewards(ownerShop.ItemFactory,items,ownerShop.Text);
            try
            {
                entry.Rewards?.Invoke(batch);
                foreach (var item in items)
                    if (item.Lifecycle != ItemLifecycle.Alive || item.IsMounted || item.Components.InventoryHolder != null || item.Components.Possession != null)
                        throw new InvalidOperationException("Reward preparation requires detached live items.");
            }
            catch { foreach (var item in items) item.Destroy(); throw; }
            finally { batch.Close(); }
            long cost = NetworkPrice(entry);
            networkPurchases.TryGetValue(id,out var previous);
            try { entry.ApplyToShop?.Invoke(ownerShop); }
            catch { foreach (var item in items) item.Destroy(); throw; }
            networkPurchases[id] = new NetworkPurchase(ownerShop.Day,checked(previous.Count+1),true);
            Revision++;
            int favor = (int)Math.Min(cost,NetworkFavor);
            if (favor > 0) ownerShop.Player.Properties.Set(ShopPlayerProperties.NetworkFavor,NetworkFavor-favor);
            if (cost > favor) ownerShop.Player.AddCredits(favor-cost);
            ownerShop.RestoreItems(items);
            ownerShop.Events.Publish(new NetworkUpgradePurchase(id));
        });
        return true;
    }
    internal void WriteNetworkUpgrades(JObject data)
    {
        var result = new JObject();
        foreach (var pair in networkPurchases) result.Add(pair.Key.FullId,new JObject { ["day"] = pair.Value.Day, ["count"] = pair.Value.Count, ["held"] = pair.Value.Held });
        data["networkUpgrades"] = result;
    }
    internal void ReadNetworkUpgrades(JObject data)
    {
        var purchases = new Dictionary<ResourceId,NetworkPurchase>();
        if (data["networkUpgrades"] is JObject state)
            foreach (var property in state.Properties())
            {
                var id = ResourceId.Parse(property.Name);
                if (id.Kind != "network_upgrade" || property.Value is not JObject purchase ||
                    purchase["day"]?.Type != JTokenType.Integer || (int)purchase["day"] < -1 ||
                    purchase["count"]?.Type != JTokenType.Integer || (int)purchase["count"] < 0 ||
                    purchase["held"]?.Type != JTokenType.Boolean)
                    throw new ArgumentException("Invalid network purchase.");
                purchases.Add(id,new NetworkPurchase((int)purchase["day"],(int)purchase["count"],(bool)purchase["held"]));
            }
        else if (data["networkUpgrades"] != null) throw new ArgumentException("Invalid network purchase list.");
        networkPurchases = purchases;
        Revision++;
    }
}
