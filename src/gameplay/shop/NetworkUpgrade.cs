using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Build rewards on detached items before charging the player.</summary>
public class NetworkUpgradeDefinition : FunctionDefinition
{
    private int? renewalDays;
    private bool consumedOnPurchase;
    private int renewalCostMultiplier = 1;
    private long renewalCostIncrease;
    public DialogueText Title { get; }
    public IWritableBaseProperty<long> Price { get; }
    /// <summary>Optional logical profession or domain group ID (for example Specialist profession groups).</summary>
    public ResourceId? Group { get; set; }
    /// <summary>A consumed upgrade can be purchased again after this many days from the last purchase.</summary>
    public int? RenewalDays { get => renewalDays; set { RequireEditable(); renewalDays = value; } }
    /// <summary>Immediate services apply at checkout and become available again when their cooldown ends.</summary>
    public bool ConsumedOnPurchase { get => consumedOnPurchase; set { RequireEditable(); consumedOnPurchase = value; } }
    public int RenewalCostMultiplier { get => renewalCostMultiplier; set { RequireEditable(); renewalCostMultiplier = value; } }
    public long RenewalCostIncrease { get => renewalCostIncrease; set { RequireEditable(); renewalCostIncrease = value; } }
    public IReadOnlyList<ResourceId> Prerequisites { get; }
    public HandlerSlot<Func<ShopSession, bool>> IsVisible { get; }
    public HandlerSlot<Func<ShopSession, decimal, decimal>> PriceFactor { get; }
    public HandlerSlot<Func<ShopSession, string>> StatusNote { get; }
    public HandlerSlot<Action<ShopSession>> ApplyToShop { get; }
    public HandlerSlot<Action<NetworkUpgradeRewards>> Rewards { get; }
    /// <summary>Attach ongoing benefits on purchase, starting grant and restoration. One-time rewards belong to Rewards and ApplyToShop.</summary>
    public HandlerSlot<Action<NetworkBenefitBinding>> WhileHeld { get; }
    public NetworkUpgradeDefinition(ResourceId id, DialogueText title, long cost,
        Action<NetworkUpgradeRewards> rewards = null, ResourceId[] prerequisites = null, Action<ShopSession> applyToShop = null,
        Action<NetworkBenefitBinding> whileHeld = null, Func<ShopSession,bool> isVisible = null) : base(id)
    {
        if (id.Kind != "network_upgrade") throw new ArgumentException("Expected a network upgrade ID.",nameof(id));
        if (cost < 0) throw new ArgumentOutOfRangeException(nameof(cost));
        Title = title ?? throw new ArgumentNullException(nameof(title));
        IsVisible = DefineFunction<Func<ShopSession,bool>>(isVisible ?? (static _ => true), nameof(IsVisible));
        PriceFactor = DefineFunction<Func<ShopSession, decimal, decimal>>(static (_, factor) => factor, nameof(PriceFactor));
        StatusNote = DefineFunction<Func<ShopSession, string>>(static _ => null, nameof(StatusNote));
        Price = new ModifiableProperty<long>(cost, static (a, b) => checked(a + b),
            static value => { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); });
        Rewards = DefineFunction<Action<NetworkUpgradeRewards>>(rewards ?? (static _ => { }), nameof(Rewards));
        ApplyToShop = DefineFunction<Action<ShopSession>>(applyToShop ?? (static _ => { }), nameof(ApplyToShop));
        WhileHeld = DefineFunction<Action<NetworkBenefitBinding>>(whileHeld ?? (static _ => { }), nameof(WhileHeld));
        Prerequisites = prerequisites == null ? Array.Empty<ResourceId>() : Array.AsReadOnly((ResourceId[])prerequisites.Clone());
    }
}

public sealed class NetworkBenefitBinding
{
    private List<Action> removals;
    private bool released;
    public ShopSession Shop { get; }
    internal NetworkBenefitBinding(ShopSession shop) => Shop = shop;

    /// <summary>Each call contributes one independent modifier, released with this entitlement.</summary>
    public void Contribute<T, TModifier>(IModifiableProperty<T, TModifier> property, TModifier modifier)
    {
        if (released) throw new ObjectDisposedException(nameof(NetworkBenefitBinding));
        if (property == null) throw new ArgumentNullException(nameof(property));
        var source = new object();
        OnRelease(() => property.RemoveModifier(source));
        property.SetModifier(source, modifier);
    }

    public void OnRelease(Action release)
    {
        if (released) throw new ObjectDisposedException(nameof(NetworkBenefitBinding));
        (removals ??= new List<Action>()).Add(release ?? throw new ArgumentNullException(nameof(release)));
    }

    internal void Release()
    {
        if (released) return;
        released = true;
        var actions = removals;
        removals = null;
        if (actions == null) return;
        List<Exception> errors = null;
        for (int i = actions.Count - 1; i >= 0; i--)
            try { actions[i](); } catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors != null) throw new AggregateException(errors);
    }
}

public sealed class NetworkUpgradeRewards
{
    private List<IGameItem> items;
    public ShopSession Shop { get; }
    public IItemFactory Factory { get; }
    public Func<string,string,string> Text { get; }
    internal NetworkUpgradeRewards(ShopSession shop, IItemFactory factory, List<IGameItem> items, Func<string,string,string> text)
    { Shop = shop; Factory = factory; this.items = items; Text = text; }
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
        if (value.RenewalDays < 0 || (value.ConsumedOnPurchase && !value.RenewalDays.HasValue) ||
            value.RenewalCostMultiplier < 1 || value.RenewalCostIncrease < 0)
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
        foreach (var entry in network.Values) { Validate(entry); Visit(entry); }
    }
}

/// <summary>A shop entitlement changed, or the entire account was restored (Upgrade is null).</summary>
public readonly struct NetworkAccessChanged
{
    public ResourceId? Upgrade { get; }
    internal NetworkAccessChanged(ResourceId? upgrade) => Upgrade = upgrade;
}

public readonly struct NetworkUpgradePurchase
{
    public ResourceId Upgrade { get; }
    internal NetworkUpgradePurchase(ResourceId upgrade) => Upgrade=upgrade;
}

public sealed class NetworkAccount : IHostStateComponent, IHostComponentLifetime
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "network_account");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    private readonly ShopSession ownerShop;
    private bool changing, removed;
    internal NetworkAccount(ShopSession shop)
    {
        ownerShop = shop;
        shop.ExchangeSettled += SettleFavor;
    }

    private void SettleFavor(Trading.TradeReceipt receipt)
    {
        if (ownerShop.Difficulty?.TradeFavorRate is > 0m)
            AddNetworkFavor((long)decimal.Round(receipt.QuotedPrice * ownerShop.Difficulty.TradeFavorRate * ownerShop.Difficulty.WildFavorGainMultiplier, MidpointRounding.ToEven));
    }

    private readonly struct Change : IDisposable
    {
        private readonly NetworkAccount account;
        internal Change(NetworkAccount account)
        {
            if (account.removed) throw new ObjectDisposedException(nameof(NetworkAccount));
            if (account.changing) throw new InvalidOperationException("A network entitlement change is already in progress.");
            this.account = account;
            account.changing = true;
        }
        public void Dispose() => account.changing = false;
    }
    internal static FlowOrdering DefineFlow(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, writer => writer.OnShopCreated(static shop => shop.Set(new NetworkAccount(shop))));
        return plan.DefineDefinitions(BuiltInFlows.NetworkUpgrades, NetworkUpgradeRegistration.Validate, NetworkUpgradeRegistration.ValidatePrerequisites);
    }


    private readonly Dictionary<ResourceId, NetworkBenefitBinding> heldBenefits = new();
    private void AttachBenefits(NetworkUpgradeDefinition definition)
    {
        if (removed) throw new ObjectDisposedException(nameof(NetworkAccount));
        var binding = new NetworkBenefitBinding(ownerShop);
        try
        {
            definition.WhileHeld.Value(binding);
            if (removed) throw new ObjectDisposedException(nameof(NetworkAccount));
            heldBenefits.Add(definition.Id, binding);
        }
        catch { binding.Release(); throw; }
    }
    private void DetachBenefits(ResourceId id)
    {
        if (heldBenefits.Remove(id, out var binding)) binding.Release();
    }
    public void OnRemoved()
    {
        if (removed) return;
        removed = true;
        ownerShop.ExchangeSettled -= SettleFavor;
        var bindings = new List<NetworkBenefitBinding>(heldBenefits.Values);
        heldBenefits.Clear();
        networkPurchases.Clear();
        List<Exception> errors = null;
        foreach (var binding in bindings)
            try { binding.Release(); } catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors != null) throw new AggregateException(errors);
    }

    private readonly struct NetworkPurchase
    {
        public int Day { get; }
        public int Count { get; }
        public bool Held { get; }
        public NetworkPurchase(int day, int count, bool held) { Day = day; Count = count; Held = held; }
    }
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

    private readonly List<(object Source, Func<NetworkUpgradeDefinition, decimal, decimal> Modifier)> priceModifiers = new();
    private readonly List<(object Source, Func<NetworkUpgradeDefinition, string> Provider)> statusNotes = new();

    public void SetPriceModifier(object source, Func<NetworkUpgradeDefinition, decimal, decimal> modifier)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (modifier == null) throw new ArgumentNullException(nameof(modifier));
        for (int i = 0; i < priceModifiers.Count; i++)
            if (ReferenceEquals(priceModifiers[i].Source, source))
            {
                priceModifiers[i] = (source, modifier);
                return;
            }
        priceModifiers.Add((source, modifier));
    }

    public bool RemovePriceModifier(object source)
    {
        for (int i = 0; i < priceModifiers.Count; i++)
            if (ReferenceEquals(priceModifiers[i].Source, source))
            {
                priceModifiers.RemoveAt(i);
                return true;
            }
        return false;
    }

    public void SetStatusNote(object source, Func<NetworkUpgradeDefinition, string> provider)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (provider == null) throw new ArgumentNullException(nameof(provider));
        for (int i = 0; i < statusNotes.Count; i++)
            if (ReferenceEquals(statusNotes[i].Source, source))
            {
                statusNotes[i] = (source, provider);
                return;
            }
        statusNotes.Add((source, provider));
    }

    public bool RemoveStatusNote(object source)
    {
        for (int i = 0; i < statusNotes.Count; i++)
            if (ReferenceEquals(statusNotes[i].Source, source))
            {
                statusNotes.RemoveAt(i);
                return true;
            }
        return false;
    }

    public string ResolveStatusNote(NetworkUpgradeDefinition upgrade)
    {
        if (upgrade == null) return null;
        string note = upgrade.StatusNote.Value(ownerShop);
        if (!string.IsNullOrEmpty(note)) return note;
        for (int i = 0; i < statusNotes.Count; i++)
        {
            note = statusNotes[i].Provider(upgrade);
            if (!string.IsNullOrEmpty(note)) return note;
        }
        return null;
    }

    public long NetworkPrice(NetworkUpgradeDefinition upgrade)
    {
        decimal factor = ownerShop.Difficulty?.UpgradePriceMultiplier ?? 1;
        factor *= Math.Max(0m, 100m - ownerShop.Player.Properties.GetOrDefault(ShopReputationProperties.NetworkDiscountPercent)) / 100m;
        if (ownerShop.Player.Properties.TryGet(ShopPlayerProperties.NetworkPricePercent, out int percent)) factor *= percent / 100m;
        factor = upgrade.PriceFactor.Value(ownerShop, factor);
        for (int i = 0; i < priceModifiers.Count; i++) factor = priceModifiers[i].Modifier(upgrade, factor);
        if (factor < 0m) factor = 0m;
        networkPurchases.TryGetValue(upgrade.Id, out var purchase);
        decimal basis = Math.Min(long.MaxValue, upgrade.Price.Value + (decimal)upgrade.RenewalCostIncrease * purchase.Count);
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
        using var change = new Change(this);
        if (!ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(id,out var upgrade) || !upgrade.RenewalDays.HasValue ||
            !networkPurchases.TryGetValue(id,out var purchase) || !purchase.Held) return false;
        networkPurchases[id] = new NetworkPurchase(purchase.Day, purchase.Count, false);
        try { DetachBenefits(id); }
        finally { ownerShop.Events.Publish(new NetworkAccessChanged(id)); }
        return true;
    }

    /// <summary>Enable a starting scenario's existing connections without charging or delivering purchase rewards.</summary>
    public void GrantNetworkAccess(ResourceId id)
    {
        ownerShop.RequireServiceAccess();
        using var change = new Change(this);
        if (!ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(id,out var upgrade)) throw new ArgumentException("Unknown network upgrade.",nameof(id));
        bool existing = networkPurchases.TryGetValue(id, out var previous);
        if (existing && previous.Held) return;
        networkPurchases[id] = new NetworkPurchase(existing ? previous.Day : -1, previous.Count, true);
        try { AttachBenefits(upgrade); }
        catch
        {
            if (existing) networkPurchases[id] = previous; else networkPurchases.Remove(id);
            throw;
        }
        ownerShop.Events.Publish(new NetworkAccessChanged(id));
    }
    public bool CanPurchaseNetworkUpgrade(NetworkUpgradeDefinition upgrade)
    {
        if (upgrade == null || ownerShop.Ending != null || ownerShop.IsOutside || (decimal)ownerShop.Player.Credits + NetworkFavor < NetworkPrice(upgrade) || HasNetworkUpgrade(upgrade.Id) ||
            !ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(upgrade.Id,out var entry) || !ReferenceEquals(entry,upgrade) ||
            !upgrade.IsVisible.Value(ownerShop)) return false;
        if (networkPurchases.TryGetValue(upgrade.Id,out var previous) && previous.Day >= 0 &&
            (!upgrade.RenewalDays.HasValue || (long)ownerShop.Day - previous.Day < upgrade.RenewalDays.Value)) return false;
        foreach (var id in upgrade.Prerequisites) if (!HasNetworkUpgrade(id)) return false;
        return true;
    }
    public bool TryPurchaseNetworkUpgrade(ResourceId id)
    {
        ownerShop.RequireServiceAccess();
        using var change = new Change(this);
        if (!ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(id,out var entry) || !CanPurchaseNetworkUpgrade(entry)) return false;
        ownerShop.InvokeService(_ =>
        {
            var items = new List<IGameItem>();
            var batch = new NetworkUpgradeRewards(ownerShop, ownerShop.ItemFactory, items, ownerShop.Text);
            try
            {
                entry.Rewards.Value(batch);
                foreach (var item in items)
                    if (item.Lifecycle != ItemLifecycle.Alive || item.IsMounted || item.Components.InventoryHolder != null || item.Components.Possession != null)
                        throw new InvalidOperationException("Reward preparation requires detached live items.");
            }
            catch { foreach (var item in items) item.Destroy(); throw; }
            finally { batch.Close(); }
            long cost = NetworkPrice(entry);
            bool renewing = networkPurchases.TryGetValue(id, out var previous);
            try
            {
                networkPurchases[id] = new NetworkPurchase(ownerShop.Day, checked(previous.Count + 1), !entry.ConsumedOnPurchase);
                if (!entry.ConsumedOnPurchase) AttachBenefits(entry);
                try { entry.ApplyToShop.Value(ownerShop); }
                catch { DetachBenefits(id); throw; }
            }
            catch
            {
                if (renewing) networkPurchases[id] = previous; else networkPurchases.Remove(id);
                foreach (var item in items) item.Destroy();
                throw;
            }
            int favor = (int)Math.Min(cost,NetworkFavor);
            if (favor > 0) ownerShop.Player.Properties.Set(ShopPlayerProperties.NetworkFavor,NetworkFavor-favor);
            if (cost > favor) ownerShop.Player.AddCredits(favor-cost);
            ownerShop.RecordBusiness(BusinessStatEvent.NetworkUpgrade, cost - favor);
            ownerShop.RestoreItems(items);
            ownerShop.Events.Publish(new NetworkAccessChanged(id));
            ownerShop.Events.Publish(new NetworkUpgradePurchase(id));
        });
        return true;
    }
    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = new JObject();
        var result = new JObject();
        foreach (var pair in networkPurchases) result.Add(pair.Key.FullId,new JObject { ["day"] = pair.Value.Day, ["count"] = pair.Value.Count, ["held"] = pair.Value.Held });
        data["networkUpgrades"] = result;
        return data;
    }
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        using var change = new Change(this);
        var definitions = ownerShop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades);
        var purchases = new Dictionary<ResourceId,NetworkPurchase>();
        if (data["networkUpgrades"] is JObject state)
            foreach (var property in state.Properties())
            {
                var id = ResourceId.Parse(property.Name);
                if (!definitions.TryGet(id, out _) || property.Value is not JObject purchase ||
                    purchase["day"]?.Type != JTokenType.Integer || (int)purchase["day"] < -1 ||
                    purchase["count"]?.Type != JTokenType.Integer || (int)purchase["count"] < 0 ||
                    purchase["held"]?.Type != JTokenType.Boolean)
                    throw new ArgumentException("Invalid network purchase.");
                purchases.Add(id,new NetworkPurchase((int)purchase["day"],(int)purchase["count"],(bool)purchase["held"]));
            }
        else if (data["networkUpgrades"] != null) throw new ArgumentException("Invalid network purchase list.");
        var previous = networkPurchases;
        var detached = new List<ResourceId>();
        var attached = new List<ResourceId>();
        networkPurchases = purchases;
        try
        {
            foreach (var entry in previous)
                if (entry.Value.Held && (!purchases.TryGetValue(entry.Key, out var next) || !next.Held))
                {
                    detached.Add(entry.Key);
                    DetachBenefits(entry.Key);
                }
            foreach (var entry in purchases)
                if (entry.Value.Held && !heldBenefits.ContainsKey(entry.Key))
                {
                    AttachBenefits(definitions[entry.Key]);
                    attached.Add(entry.Key);
                }
        }
        catch (Exception failure)
        {
            networkPurchases = previous;
            List<Exception> rollback = null;
            for (int i = attached.Count - 1; i >= 0; i--)
                try { DetachBenefits(attached[i]); }
                catch (Exception error) { (rollback ??= new()).Add(error); }
            foreach (var id in detached)
                try { AttachBenefits(definitions[id]); }
                catch (Exception error) { (rollback ??= new()).Add(error); }
            if (rollback != null) { rollback.Insert(0, failure); throw new AggregateException(rollback); }
            throw;
        }
        ownerShop.Events.Publish(new NetworkAccessChanged(null));
    }
}
