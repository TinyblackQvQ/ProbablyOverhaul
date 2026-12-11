using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.NewGame;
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
    internal Scenes.SceneRegistry SceneRegistry { get; private set; }
    private bool usingService;
    internal bool UsingService => usingService;
    public Player Player { get; }
    public ShopCatalog Catalog { get; }
    public CustomerDefinition CurrentCustomer => CurrentVisit != null && Catalog.TryGetCustomer(CurrentVisit.Customer, out var entry) ? entry : null;
    public Dialogue.DialogueText CurrentCustomerName => CurrentVisit?.DisplayName ?? CurrentCustomer?.LocalizedName;
    public bool CanWelcomeCustomer(CustomerDefinition entry) => !Get<RunOutcome>().EndingPending && Get<RunOutcome>().Ending == null && !Get<ShopTravel>().IsOutside && Get<ShopStorefront>().IsShutterOpen && CurrentCustomer == null &&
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
        if (Get<ShopCounterTrade>().BarterSettling || Get<ShopTravel>().HasMerchantCounters || !Catalog.VisitInteractive.Value(this) || !Get<DialogueSession>().AllowsDismiss || CurrentVisit?.TryGet<ICounterDismissal>(out var dismissal) == true && dismissal.Intercept(this,CurrentVisit)) return false;
        return Depart();
    }

    public event Action<ShopSession> VisitLeaving;
    internal bool Depart()
    {
        if (CurrentVisit == null) return false;
        VisitLeaving?.Invoke(this);
        InvokeService(CurrentCustomer?.Depart.Value);
        Get<ShopCounterTrade>().CloseTrade();
        Get<ShopCounterTrade>().ReleaseVisitorGoods();
        Get<DialogueSession>().Close();
        var departed = CurrentVisit;
        CurrentVisit = null;
        try { shopEvents.Publish(new ShopCustomerDeparted(departed)); }
        finally { departed.Dispose(); }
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
}
