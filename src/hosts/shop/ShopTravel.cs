using ProbablyOverhaul.NewGame;
using System;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopTravel : Components.IComponent
{
    private readonly ShopSession shop;
    internal ShopTravel(ShopSession shop) => this.shop = shop;
    private PlayerOuting Outing => shop.Player.Get<PlayerOuting>();
    public event Action DestinationChanged;
    private ResourceId? DestinationId { get => Outing.Destination; set => Outing.Destination = value; }
    public OutsideDestinationDefinition CurrentDestination => DestinationId.HasValue && shop.Catalog.TryGetOutsideDestination(DestinationId.Value, out var entry) ? entry : null;
    public bool IsOutside => DestinationId.HasValue;
    internal void PrepareDestinationScene(Scenes.IScene instance) => CurrentDestination?.PrepareScene.Value(instance, shop.Player);

    public int LastOutingDay { get => Outing.LastOutingDay; private set => Outing.LastOutingDay = value; }
    internal bool WentOutLastNight => LastOutingDay > 0 && shop.Day - 1 == LastOutingDay;
    public int OutingRestNightsLeft
    {
        get
        {
            int rest = shop.Player.Get<PlayerProperties>().GetOrDefault(ShopHostProperties.OutingRestNights);
            return LastOutingDay <= 0 || rest <= 0 ? 0 : (int)Math.Clamp((long)LastOutingDay + 1 + rest - shop.Day, 0, rest);
        }
    }
    public void SetLastOutingDay(int day)
    {
        shop.RequireAccess();
        if (day < 0) throw new ArgumentOutOfRangeException(nameof(day));
        LastOutingDay = day;
    }
    public void ClearOutingCooldown() => SetLastOutingDay(0);

    public bool CanOpenTransit => shop.Catalog.OpenTransit.Value(shop) && shop.Get<RunOutcome>().Ending == null && !IsOutside && (shop.HasDayCycle ? shop.Get<ShopStorefront>().ClosedForDay : !shop.Get<ShopStorefront>().IsShutterOpen) && shop.CurrentCustomer == null;

    public bool CanTravelTo(OutsideDestinationDefinition entry) => CanOpenTransit &&
        shop.Catalog.TryGetOutsideDestination(entry.Id, out var registered) && ReferenceEquals(entry, registered) && entry.Discovered.Value(shop) &&
        entry.Available.Value(shop) && shop.Catalog.EnterDestination.Value(shop, entry);

    public bool TryTravelTo(ResourceId id) => TryTravelTo(id, null);

    public bool TryTravelTo(ResourceId id, IGameItem backpack)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        shop.RequireServiceAccess();
        if (!shop.Catalog.TryGetOutsideDestination(id, out var entry) || !CanTravelTo(entry)) return false;
        var formerBag = entry.UsesCarriedInventory ? shop.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack] : null;
        bool formerPending = shop.Player.Get<PlayerCarryInventory>().AwaitsReturn(CarrySlot.Backpack);
        bool exchange = formerBag != null && !ReferenceEquals(formerBag, backpack);
        if (exchange && !shop.Player.Get<PlayerCarryInventory>().TryUnequip(CarrySlot.Backpack, out _)) return false;
        bool packed = entry.UsesCarriedInventory && backpack != null && !ReferenceEquals(shop.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack], backpack);
        InventorySurface source = default;
        SlotPlacement original = default;
        if (packed)
        {
            try { if (!PackForTravel(backpack,out source,out original)) return false; }
            finally { if (exchange && shop.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack] != backpack) RestoreFormerBag(); }
        }
        int previousOuting = LastOutingDay;
        DestinationId = id;
        LastOutingDay = shop.Day;
        try
        {
            Outing.BeginVisit(shop.Runtime, shop.Temperatures);
            Outing.Ground.GroundAdmission = MayLeaveOnGround;
            if (entry.Merchant != null) EnterMerchant(entry.Merchant);
            shop.InvokeService(entry.Enter.Value);
        }
        catch
        {
            if (HasMerchantCounters) LeaveMerchant();
            Outing.EndVisit();
            LastOutingDay = previousOuting;
            DestinationId = null;
            if (packed && ReferenceEquals(shop.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack], backpack) &&
                shop.Player.Get<PlayerCarryInventory>().TryUnequip(CarrySlot.Backpack, out _)) RestorePackingSource(source, original);
            if (exchange) RestoreFormerBag();
            throw;
        }
        if (exchange) ReturnToShop(formerBag);
        DestinationChanged?.Invoke();
        return true;
        void RestoreFormerBag()
        {
            if (formerBag.IsHeld() || formerBag.Lifecycle != ItemLifecycle.Alive) return;
            if (shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.Backpack,formerBag))
            {
                shop.Player.Get<PlayerCarryInventory>().SetAwaitingReturn(CarrySlot.Backpack,formerPending);
            }
            else ReturnToShop(formerBag);
        }
    }

    public bool TryReturnFromOutside() => TryReturnFromOutside(false);

    public bool TryReturnFromOutside(bool abandonGroundItems)
    {
        shop.RequireServiceAccess();
        if (shop.Get<ShopCounterTrade>().BarterSettling || !IsOutside || !abandonGroundItems && Outing.Ground?.IsEmpty == false) return false;
        using var possessionTransfer = ItemPossession.BeginTransfer();
        var route = CurrentDestination;
        try
        {
            shop.InvokeService(shop =>
            {
                route?.Return.Value(shop);
                if (HasMerchantCounters) LeaveMerchant();
                Outing.EndVisit();
                DestinationId = null;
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
}
