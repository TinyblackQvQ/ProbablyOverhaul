using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Shop;

public readonly struct ShopNightCompleted
{
    public int Day { get; }
    internal ShopNightCompleted(int day) => Day = day;
}

public readonly struct ShopShutterOpened
{
    public int Day { get; }
    internal ShopShutterOpened(int day) => Day = day;
}

public readonly struct PhoneServicePurchased
{
    public ResourceId Service { get; }
    internal PhoneServicePurchased(ResourceId service) => Service = service;
}

public readonly struct ShopCustomerArrived
{
    public ResourceId Customer { get; }
    internal ShopCustomerArrived(ResourceId customer) => Customer = customer;
}

/// <summary>Only valid during daily customer generation. Multiple contributors may offer the same visitor.</summary>
public readonly struct OpeningShopCustomers
{
    public GenerateShopCustomers Queue { get; }
    internal OpeningShopCustomers(GenerateShopCustomers queue) { Queue = queue; }
}

public readonly struct ShopCustomerDeparted
{
    public ShopVisit Visit { get; }
    internal ShopCustomerDeparted(ShopVisit visit) => Visit = visit;
}

public sealed class GenerateShopCustomers
{
    private readonly ShopSession shop;
    private HashSet<ResourceId> invitations;
    private readonly LinkedList<ShopVisit> queue;
    private List<ResourceId> displayCandidates;
    public int Day { get; }
    internal GenerateShopCustomers(int day, ShopSession shop, HashSet<ResourceId> invitations, LinkedList<ShopVisit> queue)
    { Day = day; this.shop = shop; this.invitations = invitations; this.queue = queue; }

    public IEnumerable<ShopVisit> PendingVisits
    {
        get
        {
            if (invitations == null) throw new InvalidOperationException("Customer generation has finished.");
            foreach (var visit in queue) yield return visit;
        }
    }

    internal bool Contains(ResourceId id)
    {
        foreach (var visit in queue) if (visit.Customer.Equals(id)) return true;
        return false;
    }

    /// <summary>Test a random-pool admission, including the saved cooldown and today's queue.</summary>
    public bool CanDrawRegular(ResourceId customer) => shop.Catalog.TryGetCustomer(customer, out var definition) &&
        shop.RegularVisitDue(customer) && !Contains(customer) && definition.Available?.Invoke(shop) != false;

    /// <summary>Admit a regular or market-pool occurrence. Use Enqueue for an authored visit that must take place.</summary>
    public bool TryEnqueueRegular(ShopVisit visit) => visit != null && shop.RegularVisitDue(visit.Customer) &&
        !Contains(visit.Customer) && TryEnqueue(visit);

    internal ResourceId? Attraction { get; set; }

    public void Enqueue(ShopVisit visit, bool next = false) => TryEnqueue(visit, next);

    /// <summary>Checks this visitor's availability now. Once admitted, the occurrence keeps its place until called.</summary>
    public bool TryEnqueue(ShopVisit visit, bool next = false)
    {
        if (invitations == null) throw new InvalidOperationException("Customer generation has finished.");
        if (visit != null) visit.Attraction ??= Attraction;
        return shop.Enqueue(queue, visit, next);
    }

    public void Offer(ResourceId customer)
    {
        if (invitations == null) throw new InvalidOperationException("Customer generation has finished.");
        if (!shop.Catalog.TryGetCustomer(customer, out var entry))
            throw new ArgumentException("Unknown customer: " + customer);
        if (entry.RequiresInvitation) invitations.Add(customer);
    }

    internal void Close() => invitations = null;

    internal void TrackDisplayVisit(ResourceId customer) => (displayCandidates ??= new()).Add(customer);

    internal void RecordDisplayVisits(Dictionary<ResourceId, int> missed)
    {
        if (displayCandidates == null) return;
        foreach (var customer in displayCandidates)
        {
            if (Contains(customer)) missed.Remove(customer);
            else
            {
                missed.TryGetValue(customer, out int days);
                if (days < int.MaxValue) missed[customer] = days + 1;
            }
        }
    }
}

public sealed partial class ShopSession
{
    private GameRun run;
    private StoryCatalog stories;
    private ResourceId scene;
    private int generatedDay;
    private LinkedList<ShopVisit> generatingQueue;
    private Dictionary<ResourceId, long> nextRegularDay = new();
    private Dictionary<ResourceId, long> stagedRegularDays;
    internal bool RegularVisitDue(ResourceId id) => !(stagedRegularDays ?? nextRegularDay).TryGetValue(id, out long due) || Day >= due;
    private void RecordVisitInterval(CustomerDefinition customer) =>
        (stagedRegularDays ?? nextRegularDay)[customer.Id] = (long)Day + customer.RevisitDays;
    private bool endingDay;
    private HashSet<ResourceId> invitations = new();
    private readonly Dictionary<ResourceId, int> missedDisplayVisits = new();
    public int MissedDisplayVisits(ResourceId customer) =>
        missedDisplayVisits.TryGetValue(customer, out int days) ? days : 0;
    private readonly EventBus shopEvents;
    public IEventSource<ShopNightCompleted> NightCompleted => shopEvents.GetSource<ShopNightCompleted>();
    public IEventSource<ShopShutterOpened> ShutterOpened => shopEvents.GetSource<ShopShutterOpened>();
    public IEventSource<PhoneServicePurchased> ServicePurchased => shopEvents.GetSource<PhoneServicePurchased>();
    public IEventSource<ShopCustomerDeparted> CustomerDeparted => shopEvents.GetSource<ShopCustomerDeparted>();
    public IEventSource<ShopCustomerArrived> CustomerArrived => shopEvents.GetSource<ShopCustomerArrived>();
    public IEventSource<OpeningShopCustomers> GeneratingOpeningCustomers => shopEvents.GetSource<OpeningShopCustomers>();
    public IEventSource<GenerateShopCustomers> GeneratingCustomers => shopEvents.GetSource<GenerateShopCustomers>();
    public IReadOnlyList<CustomerDefinition> CustomerChoices { get; private set; }
    public StoryEventHost StoryEvents { get; private set; }
    public int BaseAttractiveness { get; set; } = 250;
    public int ProjectorAttractiveness { get; set; }
    public int GarbageLevel { get; private set; }
    public int TrashPenalty => GarbageLevel <= 2 ? 0 : (int)(BaseAttractiveness * (GarbageLevel * .05));
    public int Attractiveness => (int)Math.Clamp((long)BaseAttractiveness - TrashPenalty + ProjectorAttractiveness, int.MinValue, int.MaxValue);
    internal int RetailMarkupPercent => run?.Difficulty?.RetailMarkupPercent ?? 0;
    public int Day => run?.Day ?? 1;
    internal NewGame.DifficultyDefinition Difficulty => run?.Difficulty;
    public long PropertyPrice => (Difficulty?.PropertyBasePrice ?? 12000) +
        Math.Min(Difficulty?.PropertyIncreaseCap ?? 5000, Math.Max(0L, Day - 50L) * (Difficulty?.PropertyDailyStep ?? 50));
    public ShopLease Lease { get; private set; }
    public string Ending => run?.Ending;
    public ResourceId? StartingScenarioId => run?.Scenario.Id;
    public bool CanResumeAfterPurchase => run?.CanResumeAfterPurchase == true;
    public bool ResumeAfterPurchase() => run?.ResumeAfterPurchase() == true;
    public void StartLease(ShopLease lease)
    {
        RequireAccess();
        if (Lease != null) throw new InvalidOperationException("The shop already has a lease.");
        Lease = lease ?? throw new ArgumentNullException(nameof(lease));
    }
    internal void FinishRun(string ending) => run.Finish(ending);
    public void FinishRun(ResourceId ending)
    {
        RequireSessionThread();
        if (ending.Kind != "ending") throw new ArgumentException("Expected an ending resource.", nameof(ending));
        run?.Finish(ending.FullId);
    }
    public bool HasDayCycle => run != null;
    public bool CanEndDay => !EndingPending && ClosedForDay && !IsOutside && HasDayCycle && runtime != null && Ending == null && Lease?.Due(Day) != true &&
        Conversation.AllowsDismiss && !endingDay && !processingNight && !committingTrade && !reviewingSales;

    internal bool BelongsTo(GameRun owner) => ReferenceEquals(run, owner);

    public static ShopSession ForRun(GameRun run, ContentRegistration content, ResourceId scene,
        int storageWidth = 0, int storageHeight = 10, int counterWidth = 18, int counterHeight = 4,
        ItemCategoryDefinition dossierItems = null, Action<Exception> reportListenerError = null)
    {
        if (run == null) throw new ArgumentNullException(nameof(run));
        if (content == null) throw new ArgumentNullException(nameof(content));
        if (scene.Kind != "scene") throw new ArgumentException("Expected a scene ID.", nameof(scene));
        if (dossierItems == null) content.Categories.TryGet(ResourceId.Parse("ps::category/dossier_item"), out dossierItems);
        if (storageWidth == 0) storageWidth = run.Player.Properties.TryGet(ShopPlayerProperties.StartingStorageWidth, out int width) ? width : 24;
        return new ShopSession(run.Player, content.ItemFactory, content.Shop, storageWidth, storageHeight, counterWidth, counterHeight,
            dossierItems, reportListenerError, run, content, scene);
    }

    private void MountStoryEvents()
    {
        if (CurrentVisit != null && CurrentCustomer != null)
        {
            CurrentVisit.Prepare(this, CurrentCustomer);
            BeginTrade(CurrentVisit);
        }
        if (run == null) { OpenCustomerConversation(); return; }
        endingDay = true;
        try
        {
            StoryEvents = run.Stories.Mount(stories, scene, this, runtime);
            OpenCustomerConversation();
            if (IsShutterOpen) GenerateCustomersForToday();
        }
        finally { endingDay = false; }
    }

    /// <summary>Run overnight work and enter the next morning. Opening the shutter generates that day's visitors.</summary>
    public void EndDay()
    {
        RequireServiceAccess();
        if (!CanEndDay)
            throw new InvalidOperationException("End the day from an idle, mounted run.");
        StoryEvents.RequireIdle();
        endingDay = true;
        try
        {
            if (Day == int.MaxValue) throw new InvalidOperationException("Run day limit reached.");
            SettleServices();
            ProcessNightItems();
            ResolveStorefrontNight();
            if (Player.RecoverOvernight(Gameplay.GameplayRandom.Current) is WoundRecovery recovery)
                AddNightReportLine(Texts.Bind(WoundReport, recovery switch
                {
                    WoundRecovery.Stabilized => "stabilized",
                    WoundRecovery.Healed => "healed",
                    WoundRecovery.MobilityRegained => "mobility_regained",
                    WoundRecovery.Healing => "healing",
                    WoundRecovery.MobilityLost => "mobility_lost",
                    WoundRecovery.MajorWorsening => "major_worsening",
                    WoundRecovery.MinorWorsening => "minor_worsening",
                    _ => throw new ArgumentOutOfRangeException(nameof(recovery))
                }));
            if (OutingRestNightsLeft == 1 && lastOutingDay < Day)
                AddNightReportLine(Texts.Bind(OutingReport,"ready"));
            if (lastOutingDay == Day && !Player.Properties.Get(ShopPlayerProperties.WaiveOutingPenalty))
                AddNightReportLine(Texts.Bind(OutingReport, "attendance_penalty"));
            ReportWithdrawal(AlcoholReport, ShopPlayerProperties.AlcoholDependence, ShopPlayerProperties.DaysSinceAlcoholUse);
            ReportWithdrawal(NicotineReport, ShopPlayerProperties.NicotineDependence, ShopPlayerProperties.DaysSinceNicotineUse);
            ReportWithdrawal(NarcoticReport, ShopPlayerProperties.NarcoticDependence, ShopPlayerProperties.DaysSinceNarcoticUse);
            if (AdvanceSentinel()) return;
            shopEvents.Publish(new ShopNightCompleted(Day));
            Investigation.Advance(this);
            run.AdvanceDay();
            ResetMorning();
        }
        finally { endingDay = false; }
    }

    private static readonly ResourceId WoundReport = new("ps", "night_report", "wounds"),
        OutingReport = new("ps", "night_report", "outing"), AlcoholReport = new("ps", "night_report", "alcohol"),
        NicotineReport = new("ps", "night_report", "nicotine"), NarcoticReport = new("ps", "night_report", "narcotic"),
        SentinelReport = new("ps", "night_report", "sentinel");

    private void ReportWithdrawal(ResourceId report, PlayerPropertyKey<bool> dependent, PlayerPropertyKey<int> daysKey)
    {
        if (!Player.Properties.TryGet(dependent,out bool active) || !active) return;
        int days = Player.Properties.Get(daysKey) + 1;
        if (days >= 20) AddNightReportLine(Texts.Bind(report, "recovery"));
        else if (days >= 3 && (daysKey != ShopPlayerProperties.DaysSinceNarcoticUse ||
            Player.Properties.Get(ShopPlayerProperties.DaysSinceNarcoticRelief) >= 2))
            AddNightReportLine(Texts.Bind(report, "withdrawal"));
    }

    private bool AdvanceSentinel()
    {
        if (!Player.Properties.TryGet(ShopPlayerProperties.Sentinel,out bool active) || !active) return false;
        int days = Player.Properties.Get(ShopPlayerProperties.DaysSinceInjection) + 1;
        int DamageAt(int day) => day >= 14 ? 3 : day >= 10 ? 2 : day >= 7 ? 1 : 0;
        int damage = Player.Properties.Get(ShopPlayerProperties.SentinelDamage) + DamageAt(days);
        Player.Properties.Set(ShopPlayerProperties.DaysSinceInjection,days);
        Player.Properties.Set(ShopPlayerProperties.SentinelDamage,damage);
        if (days >= 6) AddNightReportLine(Texts.Bind(SentinelReport,
            days >= 14 ? "critical" : days >= 10 ? "severe" : days >= 7 ? "moderate" : "mild"));
        if (damage >= 20) { FinishRun("sentinel"); return true; }
        if (damage > 0 && damage + DamageAt(Math.Max(days+1,7)) >= 20)
            AddNightReportLine(Texts.Bind(SentinelReport, "collapse_lethal"));
        else if (damage > 0 && days >= 6)
            AddNightReportLine(Texts.Bind(SentinelReport, damage >= 15 ? "collapse_final" :
                damage >= 10 ? "collapse_advanced" : "collapse_light"));
        return false;
    }

    private void ResetMorning()
    {
        DialogueHistory.Clear();
        IsShutterOpen = ClosedForDay = false;
        generatedDay = 0;
        ClearWaiting();
        invitations.Clear();
        RefreshCustomerChoices();
    }

    private void GenerateCustomersForToday()
    {
        if (generatedDay == Day) return;
        var next = new HashSet<ResourceId>();
        var queue = generatedDay == 0 ? new LinkedList<ShopVisit>(waiting) : new LinkedList<ShopVisit>();
        var request = new GenerateShopCustomers(Day, this, next, queue);
        generatingQueue = queue;
        stagedRegularDays = new Dictionary<ResourceId, long>();
        foreach (var entry in nextRegularDay)
            if (entry.Value > Day) stagedRegularDays.Add(entry.Key, entry.Value);
        try
        {
            ReviewPreviousSales();
            shopEvents.Publish(new OpeningShopCustomers(request));
            Market?.GenerateVisitors(this, request);
            shopEvents.Publish(request);
            nextRegularDay = stagedRegularDays;
        }
        catch
        {
            foreach (var visit in queue)
                if (generatedDay != 0 || !waiting.Contains(visit)) visit.Dispose();
            throw;
        }
        finally { request.Close(); generatingQueue = null; stagedRegularDays = null; }
        request.RecordDisplayVisits(missedDisplayVisits);
        if (generatedDay != 0) ClearWaiting();
        invitations = next;
        waiting = queue;
        generatedDay = Day;
        RefreshCustomerChoices();
    }

    internal bool HasInvitations => invitations.Count != 0;
    private void RefreshCustomerChoices()
    {
        if (invitations.Count == 0)
        {
            CustomerChoices = Catalog.RegularCustomers;
            return;
        }
        var choices = new List<CustomerDefinition>();
        foreach (var entry in Catalog.Customers)
            if (!entry.RequiresInvitation || invitations.Contains(entry.Id)) choices.Add(entry);
        CustomerChoices = choices.AsReadOnly();
    }

    private void WriteInvitations(JObject data)
    {
        var future = new JObject();
        foreach (var entry in nextRegularDay)
            if (entry.Value > Day) future.Add(entry.Key.FullId, entry.Value);
        if (future.HasValues) data["nextRegularVisit"] = future;
        if (missedDisplayVisits.Count > 0)
        {
            var missed = new JObject();
            foreach (var entry in missedDisplayVisits) missed[entry.Key.FullId] = entry.Value;
            data["missedDisplayVisits"] = missed;
        }
        if (generatedDay == 0) return;
        var ids = new JArray();
        foreach (var id in invitations) ids.Add(id.FullId);
        data["customersDay"] = generatedDay;
        data["invitedCustomers"] = ids;
    }

    private void ReadInvitations(JObject data)
    {
        nextRegularDay.Clear();
        if (data["nextRegularVisit"] is JObject future)
            foreach (var entry in future.Properties())
            {
                var id = ResourceId.Parse(entry.Name);
                if (id.Kind != "customer" || entry.Value.Type != JTokenType.Integer || entry.Value.Value<long>() < 1)
                    throw new ArgumentException("Invalid next regular visit day.");
                nextRegularDay.Add(id, entry.Value.Value<long>());
            }
        missedDisplayVisits.Clear();
        if (data["missedDisplayVisits"] is JObject missed)
            foreach (var entry in missed.Properties())
            {
                var id = ResourceId.Parse(entry.Name);
                if (id.Kind != "customer" || entry.Value.Type != JTokenType.Integer || entry.Value.Value<int>() < 1)
                    throw new ArgumentException("Invalid missed display visit count.");
                missedDisplayVisits.Add(id, entry.Value.Value<int>());
            }
        var day = data["customersDay"];
        var ids = data["invitedCustomers"];
        if (day == null && ids == null)
        {
            generatedDay = 0;
            invitations.Clear();
            RefreshCustomerChoices();
            return;
        }
        if (day?.Type != JTokenType.Integer || day.Value<int>() < 1 || !(ids is JArray list))
            throw new ArgumentException("Invalid daily customer invitations.");
        var restored = new HashSet<ResourceId>();
        foreach (var entry in list)
        {
            if (entry.Type != JTokenType.String) throw new ArgumentException("Expected a customer ID.");
            var id = ResourceId.Parse(entry.Value<string>());
            if (id.Kind != "customer") throw new ArgumentException("Expected a customer ID.");
            restored.Add(id);
        }
        generatedDay = day.Value<int>();
        invitations = restored;
        RefreshCustomerChoices();
    }
}
