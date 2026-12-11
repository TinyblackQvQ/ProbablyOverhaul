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
public class ShopVisit : StatefulComponentHost
{
    public ResourceId Customer { get; }
    /// <summary>Persistent identity of the customer represented by this visit.</summary>
    public ResourceId OwnerId { get; }
    /// <summary>The content which attracted this occurrence, such as a showcase category or a market event.</summary>
    public ResourceId? Attraction { get; set; }
    public JObject Data { get; }
    /// <summary>A visit can present a different identity from the registered customer.</summary>
    public DialogueText DisplayName { get; set; }
    public long? Budget { get; internal set; }
    public bool RequireVariety { get; set; }
    public bool RefusesContraband { get; set; }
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
    internal void InitializeBudget(long? startingBudget, bool requireVariety)
    {
        if (startingBudget < 0) throw new ArgumentOutOfRangeException(nameof(startingBudget));
        Budget = startingBudget;
        RequireVariety = requireVariety;
        budgetInitialized = true;
    }
    internal void Prepare(ShopSession shop, CustomerDefinition customer)
    {
        if (assembled) return;
        var assembly = new VisitAssembly(shop, this, customer, !budgetInitialized);
        shop.Catalog.PreparingVisit?.Invoke(assembly);
        customer.Assemble.Value(shop, this);
        shop.Catalog.PreparedVisit?.Invoke(assembly);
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
        OwnerId = new ResourceId(customer.Source, "owner", "customer/" + customer.Id);
        Data = data == null ? new JObject() : (JObject)data.DeepClone();
    }

    internal JObject Save(IItemFactory factory)
    {
        var data = (JObject)Data.DeepClone();
        var result = new JObject { ["customer"] = Customer.FullId, ["data"] = data };
        if (Attraction.HasValue) result["attraction"] = Attraction.Value.FullId;
        if (TryGet<IConversation>(out var model))
            result["conversation"] = new JObject { ["line"] = model.Cursor, ["finished"] = model.Finished };
        else if (savedConversation != null) result["conversation"] = savedConversation.DeepClone();
        WriteComponentState(result, factory);
        if (pendingComponents != null)
        {
            var sections = (JObject)(result["components"] ??= new JObject());
            foreach (var pending in pendingComponents.Properties())
                if (!sections.ContainsKey(pending.Name)) sections.Add(pending.Name, pending.Value.DeepClone());
        }
        if (budgetInitialized) result["budget"] = Budget.HasValue ? new JValue(Budget.Value) : JValue.CreateNull();
        if (Purchases?.Sales.Count > 0) result["purchases"] = Purchases.Save(factory);
        if (RequireVariety) result["variety"] = true;
        if (RefusesContraband) result["refuses_contraband"] = true;
        if (BoughtKinds != null)
        {
            var kinds = new JArray();
            foreach (var id in BoughtKinds) kinds.Add(id.FullId);
            result["boughtKinds"] = kinds;
        }
        return result;
    }
    internal static ShopVisit Read(JToken value, IItemFactory factory, ShopSession shop)
    {
        if (value is not JObject obj || obj["customer"]?.Type != JTokenType.String || obj["data"] is not JObject state)
            throw new ArgumentException("Invalid shop visit data.");
        var budget = obj["budget"];
        if (budget != null && budget.Type != JTokenType.Null && (budget.Type != JTokenType.Integer || (long)budget < 0))
            throw new ArgumentException("Invalid customer budget.");
        var visit = new ShopVisit(ResourceId.Parse((string)obj["customer"]), state) { Budget = (long?)budget, budgetInitialized = budget != null };
        try
        {
            visit.RefusesContraband = obj.Value<bool>("refuses_contraband");
            if (obj["attraction"] is JValue origin) visit.Attraction = ResourceId.Parse(origin.Value<string>());
            if (obj["components"] is { } components)
            {
                if (components is not JObject) throw new ArgumentException("Invalid customer components.");
                foreach (var section in ((JObject)components).Properties())
                {
                    if (shop.Catalog.VisitStateReaders.TryGetValue(section.Name, out var restore))
                    {
                        if (section.Value is not JObject data) throw new ArgumentException("Invalid visit state: " + section.Name);
                        restore(shop, visit, data, factory);
                    }
                    else (visit.pendingComponents ??= new JObject()).Add(section.Name, section.Value.DeepClone());
                }
            }
            if (obj["conversation"] != null)
                visit.savedConversation = obj["conversation"] is JObject saved ? (JObject)saved.DeepClone() : throw new ArgumentException("Invalid conversation data.");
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
        catch
        {
            try { visit.Purchases?.Release(); }
            finally { visit.Dispose(); }
            throw;
        }
    }
}

public partial class ShopSession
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

    internal bool Enqueue(LinkedList<ShopVisit> queue, ShopVisit visit, bool next, int? insertIndex = null)
    {
        if (visit == null || !Catalog.TryGetCustomer(visit.Customer, out var definition)) throw new ArgumentException("Expected a registered visitor.");
        if (visit.Admitted) throw new InvalidOperationException("A shop visit can only be queued once.");
        if (!definition.Available.Value(this)) return false;
        visit.Prepare(this, definition);
        visit.Admitted = true;
        if (insertIndex.HasValue)
        {
            int target = Math.Clamp(insertIndex.Value, 0, queue.Count);
            if (target == 0) queue.AddFirst(visit);
            else if (target == queue.Count) queue.AddLast(visit);
            else
            {
                var node = queue.First;
                for (int i = 0; i < target; i++) node = node.Next;
                queue.AddBefore(node, visit);
            }
        }
        else if (next) queue.AddFirst(visit);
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
            InvokeService(entry.Arrive.Value);
        }
        catch { CloseTrade(); Conversation.Close(); VisitTradeStock.Find(CurrentVisit)?.WithdrawAll(); CurrentVisit = null; throw; }
    }

    private void NotifyArrival(ShopVisit visit)
    {
        shopEvents.Publish(new ShopCustomerArrived(visit));
        if (CurrentVisit == visit) OpenCustomerConversation();
    }
    private void OpenCustomerConversation()
    {
        if (Catalog.ResumeVisit.Value(this)) return;
        if (!Conversation.IsActive && CurrentVisit?.TryGet<IConversation>(out var model) == true && !model.Finished)
            Conversation.Open(model);
        ResumeTradeDialogue();
    }

    public event Action<ShopSession> ResumingTradeDialogue;

    private void ResumeTradeDialogue()
    {
        if (!Conversation.IsActive) ResumingTradeDialogue?.Invoke(this);
        if (!Conversation.IsActive && CurrentVisit?.TryGet<ICustomerSaleInspection>(out var inspection) == true) inspection.Resume(this,CurrentVisit);
        if (!Conversation.IsActive && CurrentVisit?.TryGet<IBargaining>(out var terms) == true && terms is IBargainDialogue bargain) bargain.Resume();
        if (!Conversation.IsActive && CurrentVisit?.TryGet<ITradeConversation>(out var replies) == true) replies.Resume(this);
    }

    private void ClearWaiting() => ClearWaiting(waiting);

    private static void ClearWaiting(LinkedList<ShopVisit> visits)
    {
        List<Exception> errors = null;
        while (visits.First != null)
        {
            var visit = visits.First.Value;
            visits.RemoveFirst();
            try { visit.Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors != null) throw new AggregateException("Waiting customer cleanup failed.", errors);
    }

    private void WriteVisits(JObject data, IItemFactory factory)
    {
        if (CurrentVisit != null) data["visit"] = CurrentVisit.Save(factory);
        if (waiting.Count == 0) return;
        var entries = new JArray();
        foreach (var visit in waiting) entries.Add(visit.Save(factory));
        data["waiting"] = entries;
    }

    private void ReadVisits(JObject data, IItemFactory factory)
    {
        var queue = new LinkedList<ShopVisit>();
        ShopVisit current;
        try
        {
            if (data["waiting"] != null)
            {
                if (data["waiting"] is not JArray entries) throw new ArgumentException("Invalid shop queue.");
                foreach (var entry in entries)
                {
                    if (entry is JObject queued && queued["purchases"] != null) throw new ArgumentException("A waiting customer cannot own purchases.");
                    var visit = ShopVisit.Read(entry, factory, this);
                    if (VisitTradeStock.Find(visit)?.Entries.Count > 0)
                    {
                        visit.Dispose();
                        throw new ArgumentException("A queued visit cannot hold counter items.");
                    }
                    visit.Admitted = true;
                    queue.AddLast(visit);
                }
            }
            current = data["visit"] == null ? null : ShopVisit.Read(data["visit"], factory, this);
            if (current != null) current.Admitted = true;
        }
        catch (Exception error)
        {
            try { ClearWaiting(queue); }
            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
        var previous = CurrentVisit;
        var previousQueue = waiting;
        CurrentVisit = current;
        waiting = queue;
        try { previous?.Purchases?.Release(); }
        finally
        {
            try { previous?.Dispose(); }
            finally { ClearWaiting(previousQueue); }
        }
    }
}
