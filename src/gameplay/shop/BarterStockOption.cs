using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>One independently editable choice in a visitor's stock. Each visit saves its rolls.</summary>
public sealed class BarterStockOption : FunctionDefinition
{
    public ResourceId Customer { get; }
    private int order, chance;
    public int Order { get => order; set { RequireEditable(); order = value; } }
    public int ChancePercent
    {
        get => chance;
        set
        {
            RequireEditable();
            if (value < 0 || value > 100) throw new ArgumentOutOfRangeException(nameof(value));
            chance = value;
        }
    }

    public HandlerSlot<Func<ShopSession, IReadOnlyList<ResourceId>>> ChooseItems { get; }
    /// <summary>Draw optional item configuration once when the visitor's choices are generated.</summary>
    public HandlerSlot<Func<ShopSession, JObject>> DrawState { get; }
    /// <summary>Applies the saved configuration to each real item when its offer is displayed.</summary>
    public HandlerSlot<Action<IGameItem, JObject>> ConfigureItem { get; }

    public BarterStockOption(ResourceId id, ResourceId customer, int order, int chancePercent,
        IEnumerable<ResourceId> items, Func<ShopSession, IReadOnlyList<ResourceId>> chooseItems = null,
        Func<ShopSession, JObject> drawState = null, Action<IGameItem, JObject> configureItem = null) : base(id)
    {
        if (id.Kind != "barter_stock" || customer.Kind != "customer")
            throw new ArgumentException("Expected a barter stock ID and a customer ID.");
        var fixedItems = Array.AsReadOnly((items ?? Array.Empty<ResourceId>()).ToArray());
        if (fixedItems.Any(i => i.Kind != "item") || (chooseItems == null && fixedItems.Count == 0))
            throw new ArgumentException("Supply item IDs or a stock selection handler.", nameof(items));
        Customer = customer;
        Order = order;
        ChancePercent = chancePercent;
        ChooseItems = DefineFunction(chooseItems ?? (_ => fixedItems), nameof(ChooseItems));
        DrawState = DefineFunction(drawState ?? (static _ => null), nameof(DrawState));
        ConfigureItem = DefineFunction(configureItem ?? (static (_, _) => { }), nameof(ConfigureItem));
    }
}

/// <summary>Published and indexed once per content load. Equal order retains registration order.</summary>
public sealed class BarterStockCatalog
{
    private readonly IReadOnlyDictionary<ResourceId, BarterStockOption> options;
    private readonly Dictionary<ResourceId, IReadOnlyList<BarterStockOption>> customers;
    internal BarterStockCatalog(IReadOnlyDictionary<ResourceId, BarterStockOption> options)
    {
        this.options = options;
        customers = options.Values.GroupBy(o => o.Customer).ToDictionary(group => group.Key,
            group => (IReadOnlyList<BarterStockOption>)Array.AsReadOnly(group.OrderBy(o => o.Order).ToArray()));
    }
    public IReadOnlyList<BarterStockOption> ForCustomer(ResourceId id) =>
        customers.TryGetValue(id, out var choices) ? choices : Array.Empty<BarterStockOption>();
    public BarterStockOption Get(ResourceId id) => options[id];
}
