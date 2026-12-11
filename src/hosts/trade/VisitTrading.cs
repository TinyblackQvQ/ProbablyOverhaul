using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Funds, buying rules and purchased goods belonging to a single visit.</summary>
public sealed class VisitTrading : IComponent, IHostComponentLifetime
{
    private readonly ResourceId customer;
    internal VisitTrading(ResourceId customer) => this.customer = customer;
    private long? budget;
    public long? Budget
    {
        get => budget;
        set
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            budget = value;
            Initialized = true;
        }
    }
    public bool RequireVariety { get; set; }
    public bool RefusesContraband { get; set; }
    private readonly HashSet<ResourceId> boughtKinds = new();
    public bool HasBoughtKind(ResourceId id) => boughtKinds.Contains(id);
    internal bool RecordKind(ResourceId id) => boughtKinds.Add(id);
    internal void ForgetKind(ResourceId id) => boughtKinds.Remove(id);
    public CustomerPurchases Purchases { get; private set; }
    private bool filed;
    internal CustomerPurchases FilePurchases()
    {
        if (filed || Purchases?.Sales.Count is null or 0) return null;
        filed = true;
        return Purchases;
    }
    void IHostComponentLifetime.OnRemoved()
    {
        if (!filed) Purchases?.Release();
    }

    internal void Receive(IGameItem item, long paid, int day)
    {
        (Purchases ??= new CustomerPurchases(customer, day)).Receive(item, paid);
    }
    internal bool Initialized { get; private set; }
    internal void InitializeBudget(long? startingBudget, bool requireVariety)
    {
        Budget = startingBudget;
        RequireVariety = requireVariety;
    }
    internal void Write(JObject result, IItemFactory factory)
    {
        if (Initialized) result["budget"] = Budget.HasValue ? new JValue(Budget.Value) : JValue.CreateNull();
        if (Purchases?.Sales.Count > 0) result["purchases"] = Purchases.Save(factory);
        if (RequireVariety) result["variety"] = true;
        if (RefusesContraband) result["refuses_contraband"] = true;
        if (boughtKinds.Count != 0)
        {
            var kinds = new JArray();
            foreach (var id in boughtKinds) kinds.Add(id.FullId);
            result["boughtKinds"] = kinds;
        }
    }

    internal void Read(JObject obj, IItemFactory factory)
    {
        var budget = obj["budget"];
        if (budget != null && budget.Type != JTokenType.Null && (budget.Type != JTokenType.Integer || (long)budget < 0))
            throw new ArgumentException("Invalid customer budget.");
        Budget = (long?)budget;
        Initialized = budget != null;
        RefusesContraband = obj.Value<bool>("refuses_contraband");
        RequireVariety = obj.Value<bool>("variety");
        if (obj["boughtKinds"] != null)
        {
            if (obj["boughtKinds"] is not JArray ids) throw new ArgumentException("Invalid customer purchase history.");
            foreach (var id in ids) boughtKinds.Add(ResourceId.Parse((string)id));
        }
        if (obj["purchases"] != null) Purchases = CustomerPurchases.Read(obj["purchases"], factory, customer);
    }
}
