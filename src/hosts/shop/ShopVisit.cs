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
    private bool assembled;
    internal void Prepare(ShopSession shop, CustomerDefinition customer)
    {
        if (assembled) return;
        var assembly = new VisitAssembly(shop, this, customer, !Get<VisitTrading>().Initialized);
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
        SetScoped(new VisitTrading(customer));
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
        Get<VisitTrading>().Write(result, factory);
        return result;
    }
    internal static ShopVisit Read(JToken value, IItemFactory factory, ShopSession shop)
    {
        if (value is not JObject obj || obj["customer"]?.Type != JTokenType.String || obj["data"] is not JObject state)
            throw new ArgumentException("Invalid shop visit data.");
        var visit = new ShopVisit(ResourceId.Parse((string)obj["customer"]), state);
        try
        {
            visit.Get<VisitTrading>().Read(obj, factory);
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
            return visit;
        }
        catch
        {
            visit.Dispose();
            throw;
        }
    }
}

public partial class ShopSession
{
    public static readonly ResourceId StoreScene = ResourceId.Parse("ps::scene/store");
    public ShopVisit CurrentVisit { get; private set; }

    internal void StartVisit(ShopVisit visit, CustomerDefinition entry)
    {
        CurrentVisit = visit;
        try
        {
            visit.Admitted = true;
            visit.Prepare(this, entry);
            Get<ShopCounterTrade>().BeginTrade(visit);
            InvokeService(entry.Arrive.Value);
        }
        catch { Get<ShopCounterTrade>().CloseTrade(); Get<DialogueSession>().Close(); VisitTradeStock.Find(CurrentVisit)?.WithdrawAll(); CurrentVisit = null; throw; }
    }

    internal void NotifyArrival(ShopVisit visit)
    {
        shopEvents.Publish(new ShopCustomerArrived(visit));
        if (CurrentVisit == visit) OpenCustomerConversation();
    }
    internal void OpenCustomerConversation()
    {
        if (Catalog.ResumeVisit.Value(this)) return;
        if (!Get<DialogueSession>().IsActive && CurrentVisit?.TryGet<IConversation>(out var model) == true && !model.Finished)
            Get<DialogueSession>().Open(model);
        ResumeTradeDialogue();
    }

    public event Action<ShopSession> ResumingTradeDialogue;

    internal void ResumeTradeDialogue()
    {
        if (!Get<DialogueSession>().IsActive) ResumingTradeDialogue?.Invoke(this);
        if (!Get<DialogueSession>().IsActive && CurrentVisit?.TryGet<ICustomerSaleInspection>(out var inspection) == true) inspection.Resume(this,CurrentVisit);
        if (!Get<DialogueSession>().IsActive && CurrentVisit?.TryGet<IBargaining>(out var terms) == true && terms is IBargainDialogue bargain) bargain.Resume();
        if (!Get<DialogueSession>().IsActive && CurrentVisit?.TryGet<ITradeConversation>(out var replies) == true) replies.Resume(this);
    }

    private void WriteVisits(JObject data, IItemFactory factory)
    {
        if (CurrentVisit != null) data["visit"] = CurrentVisit.Save(factory);
        Get<ShopVisitQueue>().Write(data, factory);
    }

    private void ReadVisits(JObject data, IItemFactory factory)
    {
        Get<ShopVisitQueue>().Read(data, factory);
        var current = data["visit"] == null ? null : ShopVisit.Read(data["visit"], factory, this);
        if (current != null) current.Admitted = true;
        var previous = CurrentVisit;
        CurrentVisit = current;
        previous?.Dispose();
    }
}
