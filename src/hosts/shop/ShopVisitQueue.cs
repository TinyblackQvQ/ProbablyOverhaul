using ProbablyOverhaul.NewGame;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Waiting visits, invitations and daily admission history for one shop.</summary>
public sealed class ShopVisitQueue : IComponent
{
    private readonly ShopSession shop;
    private LinkedList<ShopVisit> waiting = new();
    public int Count => waiting.Count;
    internal bool HasRequiredVisit => waiting.Any(v =>
        shop.Catalog.TryGetCustomer(v.Customer, out var customer) && customer.RequiresVisitBeforeClosing);
    public event Action<ShopSession, GenerateShopCustomers> GeneratingMarketVisitors;
    public IReadOnlyList<CustomerDefinition> CustomerChoices { get; private set; }
    internal ShopVisitQueue(ShopSession shop)
    {
        this.shop = shop ?? throw new ArgumentNullException(nameof(shop));
        RefreshCustomerChoices();
    }

    private int generatedDay;
    private LinkedList<ShopVisit> generatingQueue;
    private Dictionary<ResourceId, long> nextRegularDay = new();
    private Dictionary<ResourceId, long> stagedRegularDays;
    internal bool RegularVisitDue(ResourceId id) => !(stagedRegularDays ?? nextRegularDay).TryGetValue(id, out long due) || shop.Day >= due;
    private void RecordVisitInterval(CustomerDefinition customer) =>
        (stagedRegularDays ?? nextRegularDay)[customer.Id] = (long)shop.Day + customer.RevisitDays;
    private HashSet<ResourceId> invitations = new();
    private readonly Dictionary<ResourceId, int> missedDisplayVisits = new();
    public int MissedDisplayVisits(ResourceId customer) =>
        missedDisplayVisits.TryGetValue(customer, out int days) ? days : 0;

    public void Enqueue(ShopVisit visit, bool next = false)
    {
        shop.RequireAccess();
        Enqueue(generatingQueue ?? waiting, visit, next);
    }

    internal bool Enqueue(LinkedList<ShopVisit> queue, ShopVisit visit, bool next, int? insertIndex = null)
    {
        if (visit == null || !shop.Catalog.TryGetCustomer(visit.Customer, out var definition)) throw new ArgumentException("Expected a registered visitor.");
        if (visit.Admitted) throw new InvalidOperationException("A shop visit can only be queued once.");
        if (!definition.Available.Value(shop)) return false;
        int desired = shop.Catalog.VisitQueuePosition.Value(visit, queue.Count, insertIndex ?? (next ? 0 : queue.Count));
        if (visit.Admitted) throw new InvalidOperationException("The visit was already admitted during queue placement.");
        visit.Prepare(shop, definition);
        int target = Math.Clamp(desired, 0, queue.Count);
        visit.Admitted = true;
        if (target == 0) queue.AddFirst(visit);
        else if (target == queue.Count) queue.AddLast(visit);
        else
        {
            var node = queue.First;
            for (int i = 0; i < target; i++) node = node.Next;
            queue.AddBefore(node, visit);
        }
        RecordVisitInterval(definition);
        return true;
    }

    public bool TryCallNext()
    {
        shop.RequireServiceAccess();
        if (shop.Get<RunOutcome>().Ending != null || shop.Get<RunOutcome>().EndingPending || shop.CurrentVisit != null || shop.Get<ShopTravel>().IsOutside || !shop.Get<ShopStorefront>().IsShutterOpen) return false;
        while (waiting.First != null)
        {
            var visit = waiting.First.Value;
            if (shop.Catalog.TryGetCustomer(visit.Customer, out var entry))
            {
                waiting.RemoveFirst();
                try { shop.StartVisit(visit, entry); }
                catch { waiting.AddFirst(visit); throw; }
                shop.NotifyArrival(visit);
                return true;
            }
            visit.Dispose();
            waiting.RemoveFirst(); // The definition may be absent when loading a save from a different mod set.
        }
        return false;
    }

    internal void ResetMorning()
    {
        generatedDay = 0;
        ClearWaiting();
        invitations.Clear();
        RefreshCustomerChoices();
    }

    internal void GenerateForToday()
    {
        if (generatedDay == shop.Day) return;
        var next = new HashSet<ResourceId>();
        var queue = generatedDay == 0 ? new LinkedList<ShopVisit>(waiting) : new LinkedList<ShopVisit>();
        var request = new GenerateShopCustomers(shop.Day, shop, next, queue);
        generatingQueue = queue;
        stagedRegularDays = new Dictionary<ResourceId, long>();
        foreach (var entry in nextRegularDay)
            if (entry.Value > shop.Day) stagedRegularDays.Add(entry.Key, entry.Value);
        try
        {
            shop.Get<ShopSalesHistory>().ReviewPreviousSales();
            shop.Events.Publish(new OpeningShopCustomers(request));
            GeneratingMarketVisitors?.Invoke(shop, request);
            shop.Events.Publish(request);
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
        generatedDay = shop.Day;
        RefreshCustomerChoices();
    }

    internal bool IsInvited(ResourceId id) => invitations.Contains(id);
    internal void AcceptInvitation(ResourceId id)
    {
        if (invitations.Remove(id)) RefreshCustomerChoices();
    }

    internal bool HasInvitations => invitations.Count != 0;
    private void RefreshCustomerChoices()
    {
        if (invitations.Count == 0)
        {
            CustomerChoices = shop.Catalog.RegularCustomers;
            return;
        }
        var choices = new List<CustomerDefinition>();
        foreach (var entry in shop.Catalog.Customers)
            if (!entry.RequiresInvitation || invitations.Contains(entry.Id)) choices.Add(entry);
        CustomerChoices = choices.AsReadOnly();
    }

    private void WriteInvitations(JObject data)
    {
        var future = new JObject();
        foreach (var entry in nextRegularDay)
            if (entry.Value > shop.Day) future.Add(entry.Key.FullId, entry.Value);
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

    internal void ClearWaiting() => ClearWaiting(waiting);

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

    internal void Write(JObject data, IItemFactory factory)
    {
        WriteInvitations(data);
        if (waiting.Count == 0) return;
        var entries = new JArray();
        foreach (var visit in waiting) entries.Add(visit.Save(factory));
        data["waiting"] = entries;
    }

    internal void Read(JObject data, IItemFactory factory)
    {
        var queue = new LinkedList<ShopVisit>();
        try
        {
            ReadInvitations(data);
            if (data["waiting"] != null)
            {
                if (data["waiting"] is not JArray entries) throw new ArgumentException("Invalid shop queue.");
                foreach (var entry in entries)
                {
                    if (entry is JObject queued && queued["purchases"] != null) throw new ArgumentException("A waiting customer cannot own purchases.");
                    var visit = ShopVisit.Read(entry, factory, shop);
                    if (VisitTradeStock.Find(visit)?.Entries.Count > 0)
                    {
                        visit.Dispose();
                        throw new ArgumentException("A queued visit cannot hold counter items.");
                    }
                    visit.Admitted = true;
                    queue.AddLast(visit);
                }
            }
        }
        catch (Exception error)
        {
            try { ClearWaiting(queue); }
            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
        var previous = waiting;
        waiting = queue;
        ClearWaiting(previous);
    }
}
