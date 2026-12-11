using ProbablyOverhaul.Dialogue;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.NewGame;

namespace ProbablyOverhaul.Shop;

public sealed class ShopStorefront : Components.IComponent
{
    private readonly ShopSession shop;
    internal ShopStorefront(ShopSession shop) => this.shop = shop;
    private bool changingShutter;
    public event Action<ShopSession> ShutterClosing;
    public bool IsShutterOpen { get; private set; }
    public bool ClosedForDay { get; private set; }
    public bool CanCloseShutter => !shop.Get<RunOutcome>().EndingPending && IsShutterOpen && shop.Catalog.VisitInteractive.Value(shop) && shop.Get<DialogueSession>().AllowsDismiss && (!shop.HasDayCycle || shop.Catalog.CanSettleDay.Value(shop) &&
        shop.CurrentCustomer?.RequiresVisitBeforeClosing != true && !shop.Get<ShopVisitQueue>().HasRequiredVisit);
    public bool IsPosterRaised { get; private set; }

    public void SetShutterOpen(bool open)
    {
        shop.RequireAccess();
        if (changingShutter || open == IsShutterOpen || shop.Get<ShopTravel>().IsOutside || shop.Get<RunOutcome>().Ending != null) return;
        changingShutter = true;
        try
        {
            if (open)
            {
                if (ClosedForDay || shop.HasDayCycle && shop.Runtime == null) return;
                if (shop.HasDayCycle) shop.Get<ShopVisitQueue>().GenerateForToday();
                else shop.Get<ShopSalesHistory>().ReviewPreviousSales();
                IsShutterOpen = true;
                shop.shopEvents.Publish(new ShopShutterOpened(shop.Day));
            }
            else if (CanCloseShutter)
            {
                if (shop.CurrentVisit != null && !shop.TryDismissCustomer()) return;
                if (shop.HasDayCycle) ShutterClosing?.Invoke(shop);
                IsShutterOpen = false;
                ClosedForDay = shop.HasDayCycle;
                shop.Get<ShopVisitQueue>().ClearWaiting();
            }
        }
        finally { changingShutter = false; }
    }

    public void SetPosterRaised(bool raised)
    {
        shop.RequireAccess();
        IsPosterRaised = raised;
    }

    internal void ResetMorning() => IsShutterOpen = ClosedForDay = false;
    internal JObject Save() => new JObject
    {
        ["shutterOpen"] = IsShutterOpen, ["closedForDay"] = ClosedForDay, ["posterRaised"] = IsPosterRaised
    };
    internal void Read(JObject data)
    {
        IsShutterOpen = data.Value<bool>("shutterOpen");
        ClosedForDay = !IsShutterOpen && data.Value<bool>("closedForDay");
        IsPosterRaised = data.Value<bool>("posterRaised");
    }
}
