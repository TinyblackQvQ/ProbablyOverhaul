using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>One occurrence of a customer. Its serialized data travels from the queue to the counter.</summary>
public sealed class ShopVisit : StatefulComponentHost
{
    public ResourceId Customer { get; }
    /// <summary>The content which attracted this occurrence, such as a showcase category or a market event.</summary>
    public ResourceId? Attraction { get; set; }
    public JObject Data { get; }
    /// <summary>A visit can present a different identity from the registered customer.</summary>
    public DialogueText DisplayName { get; set; }
    /// <summary>A visit can supply its own arrest script over the security subject's ordinary response.</summary>
    public IArrestConversation ArrestConversation => TryGet<IArrestConversation>(out var script) ? script :
        TryGet<ICounterSecuritySubject>(out var subject) ? subject as IArrestConversation : null;
    public long? Budget { get; internal set; }
    public int PerfumeInfluence { get; internal set; }
    internal int PerfumePricePercent => PerfumeInfluence switch { 1 => 15, 2 => 25, _ => 0 };
    public bool RequireVariety { get; set; }
    public bool RefusesContraband { get; set; }
    /// <summary>Per-visit analysis result. A zero bonus still consumes this visitor's analysis.</summary>
    public int? BargainAnalysisBonus { get; private set; }
    private bool applyingAnalysis;
    /// <summary>Optionally charge the source once the visit is reserved. A failed charge leaves analysis available.</summary>
    public bool TryApplyBargainAnalysis(int bonus, Func<bool> consume = null)
    {
        if (bonus < 0) throw new ArgumentOutOfRangeException(nameof(bonus));
        if (BargainAnalysisBonus.HasValue || applyingAnalysis) return false;
        applyingAnalysis = true;
        try
        {
            if (consume?.Invoke() == false) return false;
            BargainAnalysisBonus = bonus;
            return true;
        }
        finally { applyingAnalysis = false; }
    }
    private JObject savedConversation;
    private JObject pendingComponents;
    internal void RestoreConversation(IConversation model)
    {
        if (savedConversation != null)
        {
            model.Cursor = (string)savedConversation["line"];
            model.Finished = savedConversation.Value<bool>("finished");
            savedConversation = null;
        }
    }
    internal bool Admitted { get; set; }
    internal HashSet<ResourceId> BoughtKinds;
    public CustomerPurchases Purchases { get; private set; }
    internal void Receive(IGameItem item, long paid, int day)
    {
        (Purchases ??= new CustomerPurchases(Customer, day)).Receive(item, paid);
    }
    private bool budgetInitialized, assembled;
    internal void Prepare(ShopSession shop, CustomerDefinition customer)
    {
        if (assembled) return;
        bool freshBudget = !budgetInitialized;
        if (customer.Trade != null)
        {
            if (!budgetInitialized)
            {
                Budget = customer.Trade.StartingBudget?.Invoke(shop);
                RequireVariety = customer.Trade.RequireVariety;
                if (Budget < 0) throw new ArgumentException("Invalid starting budget.");
                budgetInitialized = true;
            }
            var bargaining = new CustomerBargaining(shop,this,customer.Trade);
            Set<IBargaining>(bargaining);
            Set<IBargainForecast>(bargaining);
            Set<IVisitPressure>(bargaining);
            var buyer = new CustomerTradeAbility(this, shop.Day, customer.Trade, shop.RetailMarkupPercent, shop.Market);
            Set<ITradeAbility>(buyer);
            if (customer.Trade.AcceptsDonations) Set<IDonationOffer>(buyer);
        }
        customer.Assemble(shop, this);
        if (freshBudget && customer.Trade?.Bid != null)
        {
            int chance = customer.Trade.RefuseContrabandChance?.Invoke(shop) ??
                (TryGet<ICustomerIdentity>(out var identity) && identity.IsSecurityOfficer ? 100 : 0);
            RefusesContraband |= chance >= 100 || chance > 0 && GameplayRandom.Current.Next(100) < chance;
        }
        if (freshBudget && Budget is long basis) Budget = FactionRanks.Budget(shop, this, basis);
        if (TryGet<IConversation>(out var model)) RestoreConversation(model);
        if (pendingComponents != null)
        {
            ReadComponentState(pendingComponents, shop.ItemFactory);
            pendingComponents = null;
        }
        assembled = true;
    }
    public ShopVisit(ResourceId customer, JObject data = null)
    {
        if (customer.Kind != "customer") throw new ArgumentException("Expected a customer ID.", nameof(customer));
        Customer = customer;
        Data = data == null ? new JObject() : (JObject)data.DeepClone();
    }

    internal JObject Save(IItemFactory factory, string currentLine = null)
    {
        var data = (JObject)Data.DeepClone();
        if (currentLine != null && data.Value<bool>("arrest.shot") && data.ContainsKey("arrest.line"))
            data["arrest.line"] = currentLine;
        var result = new JObject { ["customer"] = Customer.FullId, ["data"] = data };
        if (Attraction.HasValue) result["attraction"] = Attraction.Value.FullId;
        if (TryGet<IConversation>(out var model))
            result["conversation"] = new JObject { ["line"] = model.Cursor, ["finished"] = model.Finished };
        else if (savedConversation != null) result["conversation"] = savedConversation.DeepClone();
        if (pendingComponents != null) result["components"] = pendingComponents.DeepClone();
        else WriteComponentState(result, factory);
        if (budgetInitialized) result["budget"] = Budget.HasValue ? new JValue(Budget.Value) : JValue.CreateNull();
        if (Purchases?.Sales.Count > 0) result["purchases"] = Purchases.Save(factory);
        if (PerfumeInfluence != 0) result["perfume"] = PerfumeInfluence;
        if (RequireVariety) result["variety"] = true;
        if (RefusesContraband) result["refuses_contraband"] = true;
        if (BargainAnalysisBonus.HasValue) result["bargain_analysis"] = BargainAnalysisBonus.Value;
        if (BoughtKinds != null)
        {
            var kinds = new JArray();
            foreach (var id in BoughtKinds) kinds.Add(id.FullId);
            result["boughtKinds"] = kinds;
        }
        return result;
    }
    internal static ShopVisit Read(JToken value, IItemFactory factory)
    {
        if (value is not JObject obj || obj["customer"]?.Type != JTokenType.String || obj["data"] is not JObject state)
            throw new ArgumentException("Invalid shop visit data.");
        var budget = obj["budget"];
        if (budget != null && budget.Type != JTokenType.Null && (budget.Type != JTokenType.Integer || (long)budget < 0))
            throw new ArgumentException("Invalid customer budget.");
        var visit = new ShopVisit(ResourceId.Parse((string)obj["customer"]), state) { Budget = (long?)budget, budgetInitialized = budget != null };
        visit.RefusesContraband = obj.Value<bool>("refuses_contraband");
        if (obj["bargain_analysis"] is { } bonus)
        {
            if (bonus.Type != JTokenType.Integer) throw new ArgumentException("Invalid bargain analysis bonus.");
            visit.TryApplyBargainAnalysis((int)bonus);
        }
        if (obj["attraction"] is JValue origin) visit.Attraction = ResourceId.Parse(origin.Value<string>());
        if (obj["components"] is { } components)
        {
            if (components is not JObject) throw new ArgumentException("Invalid customer components.");
            visit.pendingComponents = (JObject)components.DeepClone();
        }
        if (obj["conversation"] != null)
            visit.savedConversation = obj["conversation"] is JObject saved ? (JObject)saved.DeepClone() : throw new ArgumentException("Invalid conversation data.");
        visit.PerfumeInfluence = obj.Value<int>("perfume");
        visit.RequireVariety = obj.Value<bool>("variety");
        if (obj["boughtKinds"] != null)
        {
            if (obj["boughtKinds"] is not JArray ids) throw new ArgumentException("Invalid customer purchase history.");
            visit.BoughtKinds = new HashSet<ResourceId>();
            foreach (var id in ids) visit.BoughtKinds.Add(ResourceId.Parse((string)id));
        }
        if (obj["purchases"] != null) visit.Purchases = CustomerPurchases.Read(obj["purchases"], factory, visit.Customer);
        return visit;
    }
}

public sealed partial class ShopSession
{
    private LinkedList<ShopVisit> waiting = new();
    public int WaitingCustomers => waiting.Count;
    public static readonly ResourceId StoreScene = ResourceId.Parse("ps::scene/store");
    public DialogueSession Conversation { get; } = new();
    public ShopVisit CurrentVisit { get; private set; }
    public bool SkipIntro => run?.SkipIntro ?? false;
    public bool Endless => run?.Endless ?? false;

    public void QueueCustomer(ShopVisit visit, bool next = false)
    {
        RequireAccess();
        Enqueue(generatingQueue ?? waiting, visit, next);
    }

    internal bool Enqueue(LinkedList<ShopVisit> queue, ShopVisit visit, bool next)
    {
        if (visit == null || !Catalog.TryGetCustomer(visit.Customer, out var definition)) throw new ArgumentException("Expected a registered visitor.");
        if (visit.Admitted) throw new InvalidOperationException("A shop visit can only be queued once.");
        if (definition.Available?.Invoke(this) == false) return false;
        visit.Prepare(this, definition);
        visit.Admitted = true;
        if (next) queue.AddFirst(visit);
        else queue.AddLast(visit);
        RecordVisitInterval(definition);
        return true;
    }

    public bool TryCallNextCustomer()
    {
        RequireServiceAccess();
        if (Ending != null || EndingPending || CurrentVisit != null || IsOutside || !IsShutterOpen) return false;
        while (waiting.First != null)
        {
            var visit = waiting.First.Value;
            if (Catalog.TryGetCustomer(visit.Customer, out var entry))
            {
                waiting.RemoveFirst();
                try { StartVisit(visit, entry); }
                catch { waiting.AddFirst(visit); throw; }
                NotifyArrival(visit);
                return true;
            }
            visit.Dispose();
            waiting.RemoveFirst(); // The definition may be absent when loading a save from a different mod set.
        }
        return false;
    }

    private void StartVisit(ShopVisit visit, CustomerDefinition entry)
    {
        CurrentVisit = visit;
        try
        {
            visit.Admitted = true;
            visit.Prepare(this, entry);
            BeginTrade(visit);
            InvokeService(entry.Arrive);
        }
        catch { CloseTrade(); Conversation.Close(); WithdrawStock(); CurrentVisit = null; throw; }
    }

    private void NotifyArrival(ShopVisit visit)
    {
        shopEvents.Publish(new ShopCustomerArrived(visit.Customer));
        if (CurrentVisit == visit) OpenCustomerConversation();
    }
    private void OpenCustomerConversation()
    {
        if (ResumeArrest(restoring: true)) return;
        if (!Conversation.IsActive && CurrentVisit?.TryGet<IConversation>(out var model) == true && !model.Finished)
            Conversation.Open(model);
        ResumeTradeDialogue();
    }

    private void ResumeTradeDialogue()
    {
        if (!Conversation.IsActive && CurrentVisit?.TryGet<IAppraisalClient>(out var appraiser) == true && appraiser is AppraisalClient appraisal)
            appraisal.ResumeReply(this);
        if (!Conversation.IsActive && CurrentVisit?.TryGet<ICustomerSaleInspection>(out var inspection) == true) inspection.Resume(this,CurrentVisit);
        if (!Conversation.IsActive && CurrentVisit?.TryGet<IBargaining>(out var terms) == true && terms is IBargainDialogue bargain) bargain.Resume();
        if (!Conversation.IsActive && CurrentVisit?.TryGet<ITradeConversation>(out var replies) == true) replies.Resume(this);
    }

    private void ClearWaiting()
    {
        List<Exception> errors = null;
        while (waiting.First != null)
        {
            var visit = waiting.First.Value;
            waiting.RemoveFirst();
            try { visit.Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors != null) throw new AggregateException("Waiting customer cleanup failed.", errors);
    }

    private void WriteVisits(JObject data, IItemFactory factory)
    {
        if (CurrentVisit != null) data["visit"] = CurrentVisit.Save(factory, Conversation.Cursor);
        if (waiting.Count == 0) return;
        var entries = new JArray();
        foreach (var visit in waiting) entries.Add(visit.Save(factory));
        data["waiting"] = entries;
    }

    private void ReadVisits(JObject data, IItemFactory factory)
    {
        var queue = new LinkedList<ShopVisit>();
        if (data["waiting"] != null)
        {
            if (data["waiting"] is not JArray entries) throw new ArgumentException("Invalid shop queue.");
            foreach (var entry in entries)
            {
                if (entry is JObject queued && queued["purchases"] != null) throw new ArgumentException("A waiting customer cannot own purchases.");
                var visit = ShopVisit.Read(entry, factory);
                visit.Admitted = true;
                queue.AddLast(visit);
            }
        }
        var current = data["visit"] == null ? null : ShopVisit.Read(data["visit"], factory);
        if (current != null) current.Admitted = true;
        CurrentVisit?.Dispose();
        ClearWaiting();
        CurrentVisit = current;
        waiting = queue;
    }
}
