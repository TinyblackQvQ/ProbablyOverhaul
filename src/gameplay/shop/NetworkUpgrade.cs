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

public sealed partial class ShopCatalog
{
    private readonly Dictionary<ResourceId,NetworkUpgradeDefinition> network = new();
    public IReadOnlyList<NetworkUpgradeDefinition> NetworkUpgrades { get; private set; } = Array.Empty<NetworkUpgradeDefinition>();
    public bool TryGetNetworkUpgrade(ResourceId id,out NetworkUpgradeDefinition value) => network.TryGetValue(id,out value);
    internal void Register(NetworkUpgradeDefinition value)
    {
        if (value.RenewalDays < 0 || value.RenewalCostMultiplier < 1 || value.RenewalCostIncrease < 0) throw new ArgumentException("Invalid network renewal terms.");
        network[value.Id] = value;
    }
    internal IReadOnlyList<NetworkUpgradeDefinition> CloseNetworkUpgrades()
    {
        var done = new HashSet<ResourceId>();
        var visiting = new HashSet<ResourceId>();
        void Visit(NetworkUpgradeDefinition upgrade)
        {
            if (done.Contains(upgrade.Id)) return;
            if (!visiting.Add(upgrade.Id)) throw new InvalidOperationException("Cyclic network prerequisite at " + upgrade.Id);
            foreach (var id in upgrade.Prerequisites)
            {
                if (!network.TryGetValue(id,out var prerequisite)) throw new InvalidOperationException("Unknown network prerequisite " + id);
                Visit(prerequisite);
            }
            visiting.Remove(upgrade.Id);
            done.Add(upgrade.Id);
        }
        foreach (var entry in network.Values) Visit(entry);
        return NetworkUpgrades = new List<NetworkUpgradeDefinition>(network.Values).AsReadOnly();
    }
}

public readonly struct NetworkUpgradePurchase
{
    public ResourceId Upgrade { get; }
    internal NetworkUpgradePurchase(ResourceId upgrade) => Upgrade=upgrade;
}

public sealed partial class ShopSession
{
    private readonly struct NetworkPurchase
    {
        public readonly int Day, Count;
        public readonly bool Held;
        public NetworkPurchase(int day, int count, bool held) { Day = day; Count = count; Held = held; }
    }
    private long networkRevision;
    private Dictionary<ResourceId,NetworkPurchase> networkPurchases = new();
    public Events.IEventSource<NetworkUpgradePurchase> NetworkUpgradePurchased => shopEvents.GetSource<NetworkUpgradePurchase>();
    public int? PurchasedOn(ResourceId id) => networkPurchases.TryGetValue(id,out var purchase) && purchase.Held ? purchase.Day : null;
    public bool HasNetworkUpgrade(ResourceId id) => networkPurchases.TryGetValue(id,out var purchase) && purchase.Held;
    public int NetworkFavor => Player.Properties.GetOrDefault(ShopPlayerProperties.NetworkFavor);
    internal void AddNetworkFavor(long value)
    {
        if (value > 0) Player.Properties.Set(ShopPlayerProperties.NetworkFavor,(int)Math.Min(int.MaxValue,NetworkFavor + (decimal)value));
    }
    internal int NetworkCooldown(NetworkUpgradeDefinition upgrade) =>
        upgrade.RenewalDays is int days && networkPurchases.TryGetValue(upgrade.Id,out var previous) && previous.Day >= 0
            ? (int)Math.Clamp((long)previous.Day + days - Day,0,int.MaxValue) : 0;
    internal bool PurchasedYesterday(ResourceId id) => networkPurchases.TryGetValue(id,out var purchase) &&
        purchase.Held && purchase.Day >= 0 && purchase.Day == Day-1;

    public long NetworkPrice(NetworkUpgradeDefinition upgrade)
    {
        decimal factor = Difficulty?.UpgradePriceMultiplier ?? 1;
        factor *= Math.Max(0m, 100m - Player.Properties.GetOrDefault(ShopReputationProperties.NetworkDiscountPercent)) / 100m;
        if (Player.Properties.TryGet(ShopPlayerProperties.NetworkPricePercent, out int percent)) factor *= percent / 100m;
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
        RequireServiceAccess();
        if (!Catalog.TryGetNetworkUpgrade(id,out var upgrade) || !upgrade.RenewalDays.HasValue ||
            !networkPurchases.TryGetValue(id,out var purchase) || !purchase.Held) return false;
        networkPurchases[id] = new NetworkPurchase(purchase.Day, purchase.Count, false);
        networkRevision++;
        return true;
    }

    /// <summary>Enable a starting scenario's existing connections without charging or delivering purchase rewards.</summary>
    public void GrantNetworkAccess(ResourceId id)
    {
        RequireServiceAccess();
        if (!Catalog.TryGetNetworkUpgrade(id,out _)) throw new ArgumentException("Unknown network upgrade.",nameof(id));
        if (networkPurchases.TryAdd(id,new NetworkPurchase(-1,0,true))) networkRevision++;
    }
    public bool CanPurchaseNetworkUpgrade(NetworkUpgradeDefinition upgrade)
    {
        if (upgrade == null || Ending != null || IsOutside || (decimal)Player.Credits + NetworkFavor < NetworkPrice(upgrade) || HasNetworkUpgrade(upgrade.Id) ||
            !Catalog.TryGetNetworkUpgrade(upgrade.Id,out var entry) || !ReferenceEquals(entry,upgrade)) return false;
        if (networkPurchases.TryGetValue(upgrade.Id,out var previous) && previous.Day >= 0 &&
            (!upgrade.RenewalDays.HasValue || (long)Day - previous.Day < upgrade.RenewalDays.Value)) return false;
        foreach (var id in upgrade.Prerequisites) if (!HasNetworkUpgrade(id)) return false;
        return true;
    }
    public bool TryPurchaseNetworkUpgrade(ResourceId id)
    {
        RequireServiceAccess();
        if (!Catalog.TryGetNetworkUpgrade(id,out var entry) || !CanPurchaseNetworkUpgrade(entry)) return false;
        InvokeService(_ =>
        {
            var items = new List<IGameItem>();
            var batch = new NetworkUpgradeRewards(factory,items,Text);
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
            try { entry.ApplyToShop?.Invoke(this); }
            catch { foreach (var item in items) item.Destroy(); throw; }
            networkPurchases[id] = new NetworkPurchase(Day,checked(previous.Count+1),true);
            networkRevision++;
            int favor = (int)Math.Min(cost,NetworkFavor);
            if (favor > 0) Player.Properties.Set(ShopPlayerProperties.NetworkFavor,NetworkFavor-favor);
            if (cost > favor) Player.AddCredits(favor-cost);
            RestoreItems(items);
            shopEvents.Publish(new NetworkUpgradePurchase(id));
        });
        return true;
    }
    private void WriteNetworkUpgrades(JObject data)
    {
        var result = new JObject();
        foreach (var pair in networkPurchases) result.Add(pair.Key.FullId,new JObject { ["day"] = pair.Value.Day, ["count"] = pair.Value.Count, ["held"] = pair.Value.Held });
        data["networkUpgrades"] = result;
    }
    private void ReadNetworkUpgrades(JObject data)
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
        networkRevision++;
    }
}
