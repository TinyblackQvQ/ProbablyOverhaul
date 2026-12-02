using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    public event Action NetworkServicesRequested;
    internal void OpenNetworkServices() => NetworkServicesRequested?.Invoke();
    internal Scenes.SceneRegistry SceneRegistry { get; private set; }
    internal event Action DestinationChanged;
    private static readonly ShopCatalog EmptyCatalog = CreateEmptyCatalog();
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
    internal void PrepareDestinationScene(Scenes.IScene instance) => CurrentDestination?.PrepareScene?.Invoke(instance, Player);

    public bool HasPhoneUpgrade(ResourceId id) => purchasedUpgrades.Contains(id);

    public bool CanWelcomeCustomer(CustomerDefinition entry) => !EndingPending && Ending == null && !IsOutside && IsShutterOpen && CurrentCustomer == null &&
        Catalog.TryGetCustomer(entry.Id, out var registered) && ReferenceEquals(entry, registered) &&
        (!entry.RequiresInvitation || invitations.Contains(entry.Id)) && entry.Available?.Invoke(this) != false;

    public bool TryWelcomeCustomer(ResourceId id)
    {
        RequireServiceAccess();
        if (!Catalog.TryGetCustomer(id, out var entry) || !CanWelcomeCustomer(entry)) return false;
        var visit = new ShopVisit(id);
        try { StartVisit(visit, entry); }
        catch { visit.Dispose(); throw; }
        if (invitations.Remove(id)) RefreshCustomerChoices();
        NotifyArrival(visit);
        return true;
    }

    public bool TryDismissCustomer()
    {
        RequireServiceAccess();
        if (HasMerchantCounters || Escorting(CurrentVisit) || !Conversation.AllowsDismiss || CurrentVisit?.TryGet<ICounterDismissal>(out var dismissal) == true && dismissal.Intercept(this,CurrentVisit)) return false;
        return Depart();
    }

    private bool Depart()
    {
        if (CurrentVisit == null) return false;
        aimingAt = null;
        InvokeService(CurrentCustomer?.Depart);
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
        if (Ending != null || IsOutside || entry.Cost > Player.Credits || entry.OneTime && HasPhoneUpgrade(entry.Id) ||
            !Catalog.TryGetPhoneService(entry.Id, out var registered) || !ReferenceEquals(entry, registered)) return false;
        foreach (var prerequisite in entry.Prerequisites)
            if (!HasPhoneUpgrade(prerequisite)) return false;
        return entry.Available?.Invoke(this) != false;
    }

    public bool TryUsePhoneService(ResourceId id)
    {
        RequireServiceAccess();
        if (!Catalog.TryGetPhoneService(id, out var entry) || !CanUsePhoneService(entry)) return false;
        long balance = Player.Credits;
        Player.SetCredits(balance - entry.Cost);
        if (entry.OneTime) purchasedUpgrades.Add(id);
        try { InvokeService(entry.Apply); }
        catch
        {
            if (entry.OneTime) purchasedUpgrades.Remove(id);
            Player.SetCredits(balance);
            throw;
        }
        shopEvents.Publish(new PhoneServicePurchased(id));
        return true;
    }

    internal int RegularVisitorCount(int baseCount)
    {
        var request = new RegularVisitorAttendance(Player, baseCount, WentOutLastNight ? 1 : 0);
        runtime?.Events.Publish(request);
        return (int)Math.Clamp((long)request.Count - request.OutingPenalty, 0, 6);
    }

    private int lastOutingDay { get => Outing.LastOutingDay; set => Outing.LastOutingDay = value; }
    internal bool WentOutLastNight => lastOutingDay > 0 && Day - 1 == lastOutingDay;
    public int OutingRestNightsLeft
    {
        get
        {
            int rest = Player.Properties.GetOrDefault(ShopPlayerProperties.OutingRestNights);
            return lastOutingDay <= 0 || rest <= 0 ? 0 : (int)Math.Clamp((long)lastOutingDay + 1 + rest - Day, 0, rest);
        }
    }
    public bool CanOpenTransit => Scavenging.ScavengingInjuries.Read(Player).Severity <= 5 && Player.Get<Story.StoryFlags>().Get<bool>("tutorial.afterhoursIntroduced") && Market?.TransitClosed != true && OutingRestNightsLeft == 0 && (!HasDayCycle || lastOutingDay != Day) && Ending == null && !IsOutside && (HasDayCycle ? ClosedForDay : !IsShutterOpen) && CurrentCustomer == null;

    public bool CanTravelTo(OutsideDestinationDefinition entry) => CanOpenTransit &&
        Catalog.TryGetOutsideDestination(entry.Id, out var registered) && ReferenceEquals(entry, registered) && entry.Discovered?.Invoke(this) != false &&
        entry.Available?.Invoke(this) != false && Market?.ActiveOutings(this, entry.Id).Any(e => e.ClosesDestination) != true;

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
            InvokeService(entry.Enter);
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
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireServiceAccess();
        if (!IsOutside || !abandonGroundItems && Outing.Ground?.IsEmpty == false) return false;
        InvokeService(shop =>
        {
            CurrentDestination?.Return?.Invoke(shop);
            if (HasMerchantCounters) LeaveMerchant();
            if (CurrentDestination?.UsesCarriedInventory == true) UnpackReturnedItems(returning:true);
            Outing.EndVisit();
            destination = null;
        });
        DestinationChanged?.Invoke();
        return true;
    }

    private void RequireServiceAccess()
    {
        RequireAccess();
        if (usingService) throw new InvalidOperationException("Shop service calls cannot be reentered.");
    }

    private void InvokeService(Action<ShopSession> action)
    {
        usingService = true;
        try { action?.Invoke(this); }
        finally { usingService = false; }
    }

    private void WriteServices(JObject data)
    {
        WriteNetworkUpgrades(data);
        WriteIntroductions(data);
        WriteNightServices(data);
        WriteOrders(data);
        var upgrades = new JArray();
        foreach (var id in purchasedUpgrades) upgrades.Add(id.FullId);
        data["phoneUpgrades"] = upgrades;
    }

    private void ReadServices(JObject data)
    {
        ReadNetworkUpgrades(data);
        ReadIntroductions(data);
        ReadNightServices(data);
        ReadOrders(data);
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

    private static ShopCatalog CreateEmptyCatalog()
    {
        var catalog = new ShopCatalog();
        catalog.CloseCustomers();
        catalog.ClosePhoneServices();
        catalog.CloseDestinations();
        catalog.Publish();
        return catalog;
    }
}
