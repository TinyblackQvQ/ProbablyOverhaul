using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public partial class ShopSession
{
    public event Action DestinationChanged;
    public event Action NetworkServicesRequested;
    internal void OpenNetworkServices() => NetworkServicesRequested?.Invoke();
    internal Scenes.SceneRegistry SceneRegistry { get; private set; }
    private readonly HashSet<ResourceId> purchasedUpgrades = new HashSet<ResourceId>();
    private PlayerOuting Outing => Player.Get<PlayerOuting>();
    private ResourceId? destination { get => Outing.Destination; set => Outing.Destination = value; }
    private bool usingService;
    public Player Player { get; }
    public ShopCatalog Catalog { get; }
    public CustomerDefinition CurrentCustomer => CurrentVisit != null && Catalog.TryGetCustomer(CurrentVisit.Customer, out var entry) ? entry : null;
    public Dialogue.DialogueText CurrentCustomerName => CurrentVisit?.DisplayName ?? CurrentCustomer?.LocalizedName;
    public OutsideDestinationDefinition CurrentDestination => destination.HasValue && Catalog.TryGetOutsideDestination(destination.Value, out var entry) ? entry : null;
    public bool IsOutside => destination.HasValue;
    internal void PrepareDestinationScene(Scenes.IScene instance) => CurrentDestination?.PrepareScene.Value(instance, Player);

    public bool HasPhoneUpgrade(ResourceId id) => purchasedUpgrades.Contains(id);

    public bool CanWelcomeCustomer(CustomerDefinition entry) => !EndingPending && Ending == null && !IsOutside && IsShutterOpen && CurrentCustomer == null &&
        Catalog.TryGetCustomer(entry.Id, out var registered) && ReferenceEquals(entry, registered) &&
        (!entry.RequiresInvitation || Get<ShopVisitQueue>().IsInvited(entry.Id)) && entry.Available.Value(this);

    public bool TryWelcomeCustomer(ResourceId id)
    {
        RequireServiceAccess();
        if (!Catalog.TryGetCustomer(id, out var entry) || !CanWelcomeCustomer(entry)) return false;
        var visit = new ShopVisit(id);
        try { StartVisit(visit, entry); }
        catch { visit.Dispose(); throw; }
        Get<ShopVisitQueue>().AcceptInvitation(id);
        NotifyArrival(visit);
        return true;
    }

    public bool TryDismissCustomer()
    {
        RequireServiceAccess();
        if (settlingCounterBarter || HasMerchantCounters || !Catalog.VisitInteractive.Value(this) || !Conversation.AllowsDismiss || CurrentVisit?.TryGet<ICounterDismissal>(out var dismissal) == true && dismissal.Intercept(this,CurrentVisit)) return false;
        return Depart();
    }

    public event Action<ShopSession> VisitLeaving;
    internal bool Depart()
    {
        if (CurrentVisit == null) return false;
        VisitLeaving?.Invoke(this);
        InvokeService(CurrentCustomer?.Depart.Value);
        CloseTrade();
        ReleaseVisitorGoods();
        Conversation.Close();
        var departed = CurrentVisit;
        CurrentVisit = null;
        try { shopEvents.Publish(new ShopCustomerDeparted(departed)); }
        finally { departed.Dispose(); }
        return true;
    }

    public bool CanUsePhoneService(PhoneServiceDefinition entry)
    {
        if (Ending != null || IsOutside || entry.Cost > Player.Get<IPlayerWallet>().Balance || entry.OneTime && HasPhoneUpgrade(entry.Id) ||
            !Catalog.TryGetPhoneService(entry.Id, out var registered) || !ReferenceEquals(entry, registered)) return false;
        foreach (var prerequisite in entry.Prerequisites)
            if (!HasPhoneUpgrade(prerequisite)) return false;
        return entry.Available.Value(this);
    }

    public bool TryUsePhoneService(ResourceId id)
    {
        RequireServiceAccess();
        if (!Catalog.TryGetPhoneService(id, out var entry) || !CanUsePhoneService(entry)) return false;
        var wallet = Player.Get<IPlayerWallet>();
        long balance = wallet.Balance;
        long cost = entry.Cost;
        if (balance < cost) return false;
        wallet.SetBalance(balance - cost);
        if (entry.OneTime) purchasedUpgrades.Add(id);
        try { InvokeService(entry.Apply.Value); }
        catch
        {
            if (entry.OneTime) purchasedUpgrades.Remove(id);
            wallet.SetBalance(balance);
            throw;
        }
        shopEvents.Publish(new PhoneServicePurchased(id));
        return true;
    }

    internal int lastOutingDay { get => Outing.LastOutingDay; set => Outing.LastOutingDay = value; }
    internal bool WentOutLastNight => lastOutingDay > 0 && Day - 1 == lastOutingDay;
    public int OutingRestNightsLeft
    {
        get
        {
            int rest = Player.Properties.GetOrDefault(ShopHostProperties.OutingRestNights);
            return lastOutingDay <= 0 || rest <= 0 ? 0 : (int)Math.Clamp((long)lastOutingDay + 1 + rest - Day, 0, rest);
        }
    }
    public int LastOutingDay => lastOutingDay;
    public void SetLastOutingDay(int day)
    {
        RequireAccess();
        if (day < 0) throw new ArgumentOutOfRangeException(nameof(day));
        lastOutingDay = day;
    }
    public void ClearOutingCooldown() => SetLastOutingDay(0);

    public bool CanOpenTransit => Catalog.OpenTransit.Value(this) && Ending == null && !IsOutside && (HasDayCycle ? ClosedForDay : !IsShutterOpen) && CurrentCustomer == null;

    public bool CanTravelTo(OutsideDestinationDefinition entry) => CanOpenTransit &&
        Catalog.TryGetOutsideDestination(entry.Id, out var registered) && ReferenceEquals(entry, registered) && entry.Discovered.Value(this) &&
        entry.Available.Value(this) && Catalog.EnterDestination.Value(this, entry);

    public bool TryTravelTo(ResourceId id) => TryTravelTo(id, null);

    public bool TryTravelTo(ResourceId id, IGameItem backpack)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireServiceAccess();
        if (!Catalog.TryGetOutsideDestination(id, out var entry) || !CanTravelTo(entry)) return false;
        var formerBag = entry.UsesCarriedInventory ? Player.Carry[CarrySlot.Backpack] : null;
        bool formerPending = Player.Carry.AwaitsReturn(CarrySlot.Backpack);
        bool exchange = formerBag != null && !ReferenceEquals(formerBag, backpack);
        if (exchange && !Player.Carry.TryUnequip(CarrySlot.Backpack, out _)) return false;
        bool packed = entry.UsesCarriedInventory && backpack != null && !ReferenceEquals(Player.Carry[CarrySlot.Backpack], backpack);
        InventorySurface source = default;
        SlotPlacement original = default;
        if (packed)
        {
            try { if (!PackForTravel(backpack,out source,out original)) return false; }
            finally { if (exchange && Player.Carry[CarrySlot.Backpack] != backpack) RestoreFormerBag(); }
        }
        int previousOuting = lastOutingDay;
        destination = id;
        lastOutingDay = Day;
        try
        {
            Outing.BeginVisit(runtime, Temperatures);
            Outing.Ground.GroundAdmission = MayLeaveOnGround;
            if (entry.Merchant != null) EnterMerchant(entry.Merchant);
            InvokeService(entry.Enter.Value);
        }
        catch
        {
            if (HasMerchantCounters) LeaveMerchant();
            Outing.EndVisit();
            lastOutingDay = previousOuting;
            destination = null;
            if (packed && ReferenceEquals(Player.Carry[CarrySlot.Backpack], backpack) &&
                Player.Carry.TryUnequip(CarrySlot.Backpack, out _)) RestorePackingSource(source, original);
            if (exchange) RestoreFormerBag();
            throw;
        }
        if (exchange) ReturnToShop(formerBag);
        DestinationChanged?.Invoke();
        return true;
        void RestoreFormerBag()
        {
            if (formerBag.IsHeld() || formerBag.Lifecycle != ItemLifecycle.Alive) return;
            if (Player.Carry.TryEquip(CarrySlot.Backpack,formerBag))
            {
                Player.Carry.SetAwaitingReturn(CarrySlot.Backpack,formerPending);
            }
            else ReturnToShop(formerBag);
        }
    }

    public bool TryReturnFromOutside() => TryReturnFromOutside(false);

    public bool TryReturnFromOutside(bool abandonGroundItems)
    {
        RequireServiceAccess();
        if (settlingCounterBarter || !IsOutside || !abandonGroundItems && Outing.Ground?.IsEmpty == false) return false;
        using var possessionTransfer = ItemPossession.BeginTransfer();
        var route = CurrentDestination;
        try
        {
            InvokeService(shop =>
            {
                route?.Return.Value(shop);
                if (HasMerchantCounters) LeaveMerchant();
                Outing.EndVisit();
                destination = null;
                if (route?.UsesCarriedInventory == true)
                {
                    try { route.CarriedItemsReturned.Value(shop); }
                    finally { UnpackReturnedItems(returning:true); }
                }
            });
        }
        finally { if (!IsOutside) DestinationChanged?.Invoke(); }
        return true;
    }

    internal void RequireServiceAccess()
    {
        RequireAccess();
        if (usingService) throw new InvalidOperationException("Shop service calls cannot be reentered.");
    }

    internal void InvokeService(Action<ShopSession> action)
    {
        usingService = true;
        try { action?.Invoke(this); }
        finally { usingService = false; }
    }

    private void WriteServices(JObject data)
    {
        WriteIntroductions(data);
        var upgrades = new JArray();
        foreach (var id in purchasedUpgrades) upgrades.Add(id.FullId);
        data["phoneUpgrades"] = upgrades;
    }

    private void ReadServices(JObject data)
    {
        ReadIntroductions(data);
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
