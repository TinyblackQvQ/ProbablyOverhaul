using ProbablyOverhaul.Players;
using ProbablyOverhaul.Components;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class ShopOrderDefinition : FunctionDefinition
{
    private TextRef requester;
    private TextRef requestedGoods;
    private IReadOnlyDictionary<ResourceId, TextRef> requesters;
    public ResourceId Faction { get; }
    public TextRef Title { get; }
    public TextRef Description { get; }
    public int Quantity { get; }
    public int Duration { get; }
    public long Credits { get; }
    public HandlerSlot<Func<ShopSession,long>> QuoteCredits { get; }
    public double Reputation { get; }
    public HandlerSlot<Func<IGameItem, bool>> Accepts { get; }
    public TextRef RequestedGoods { get => requestedGoods; set { RequireEditable(); requestedGoods = value; } }
    public TextRef Requester { get => requester; set { RequireEditable(); requester = value; } }
    /// <summary>Optional named senders, keyed by stable identifiers within this definition.</summary>
    public IReadOnlyDictionary<ResourceId, TextRef> Requesters
    {
        get => requesters;
        set
        {
            RequireEditable();
            requesters = value == null ? null :
                new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId, TextRef>(new Dictionary<ResourceId, TextRef>(value));
        }
    }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }

    public ShopOrderDefinition(ResourceId id, ResourceId faction, TextRef title,
        TextRef description, int quantity, int duration, long credits, double reputation, Func<IGameItem, bool> accepts,
        Func<ShopSession, bool> available = null, Func<ShopSession, long> quoteCredits = null) : base(id)
    {
        if (id.Kind != "shop_order" || faction.Kind != "faction")
            throw new ArgumentException("Invalid order or faction ID.");
        if (quantity < 1 || duration < 1 || credits < 0 || !double.IsFinite(reputation)) throw new ArgumentOutOfRangeException();
        Faction = faction;
        Title = title ?? throw new ArgumentNullException(nameof(title)); Description = description;
        Quantity = quantity; Duration = duration; Credits = credits; Reputation = reputation;
        Accepts = DefineFunction(accepts ?? throw new ArgumentNullException(nameof(accepts)), nameof(Accepts));
        Available = DefineFunction<Func<ShopSession, bool>>(available ?? (static _ => true), nameof(Available));
        QuoteCredits = DefineFunction<Func<ShopSession, long>>(quoteCredits ?? (_ => Credits), nameof(QuoteCredits));
    }
}

public sealed class ShopOrder
{
    public ShopOrderDefinition Definition { get; }
    public int Issued { get; }
    public long Credits { get; }
    public long LastDay => (long)Issued + Definition.Duration - 1;
    public bool Delivered { get; internal set; }
    public ResourceId? SenderId { get; }
    public TextRef Requester { get; }
    internal ShopOrder(ShopOrderDefinition definition, int issued, ResourceId? senderId,long credits, TextRef savedRequester = null)
    {
        Definition = definition;
        Issued = issued;
        Credits = credits >= 0 ? credits : throw new ArgumentOutOfRangeException(nameof(credits));
        SenderId = senderId;
        Requester = senderId.HasValue && definition.Requesters?.TryGetValue(senderId.Value, out var requester) == true
            ? requester : savedRequester ?? definition.Requester;
    }
}

public readonly struct ShopOrderDayStarted
{
    public int Day { get; }
    internal ShopOrderDayStarted(int day) => Day = day;
}

public sealed class ShopOrderBoard : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "order_board");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    public IWritableBaseProperty<bool> AcceptingRequests { get; } = new ModifiableProperty<bool>(false, static (a,b) => a || b);
    private readonly ShopSession ownerShop;
    internal ShopOrderBoard(ShopSession shop) => ownerShop = shop;
    internal static FlowOrdering DefineFlow(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.ShopOrders, writer => writer.OnShopCreated(static shop => shop.Set(new ShopOrderBoard(shop))));
        plan.OnRegister(BuiltInFlows.ShopOrders, writer => writer.OnShopCreated(shop =>
            shop.Events.Subscribe<OpenedMarketDay>(day => shop.Get<ShopOrderBoard>().ReceiveMarketOrders(day.Events))));
        return plan.DefineDefinitions(BuiltInFlows.ShopOrders);
    }


    private readonly List<ShopOrder> orders = new();
    internal bool UnreadOrders { get; private set; }
    internal event Action OrdersChanged;
    internal void ReadOrderBoard()
    {
        if (!UnreadOrders) return;
        UnreadOrders = false;
        OrdersChanged?.Invoke();
    }
    private readonly Dictionary<ResourceId,int> deliveries = new();
    public int DeliveryCount(ResourceId order) => deliveries.TryGetValue(order,out var count) ? count : 0;
    private IReadOnlyList<ShopOrder> orderView;
    public IReadOnlyList<ShopOrder> Orders => orderView ??= orders.AsReadOnly();

    public IEventSource<ShopOrderDayStarted> OrderDayStarted => ownerShop.Events.GetEvent<ShopOrderDayStarted>();

    public bool TryIssueOrder(ResourceId id, ResourceId? senderId = null)
    {
        ownerShop.RequireAccess();
        if (!ownerShop.Catalog.Results.Get(BuiltInFlows.ShopOrders).TryGet(id,out var definition) || !definition.Available.Value(ownerShop) ||
            senderId != null && definition.Requesters?.ContainsKey(senderId.Value) != true ||
            orders.Exists(order => order.Definition.Id.Equals(id) && (order.Issued == ownerShop.Day || !order.Delivered && order.LastDay >= ownerShop.Day))) return false;
        orders.Add(new ShopOrder(definition,ownerShop.Day,senderId,definition.QuoteCredits.Value(ownerShop)));
        UnreadOrders = true;
        OrdersChanged?.Invoke();
        return true;
    }

    public void ReceiveMarketOrders(WorldMarketCalendar market) =>
        ReceiveMarketOrders((IMarketEventCalendar)(market ?? throw new ArgumentNullException(nameof(market))));

    public void ReceiveMarketOrders(IMarketEventCalendar market)
    {
        ownerShop.RequireAccess();
        if (orders.RemoveAll(order => order.LastDay < ownerShop.Day) > 0)
        {
            UnreadOrders &= orders.Exists(order => !order.Delivered);
            OrdersChanged?.Invoke();
        }
        foreach (var entry in market?.Entries ?? Array.Empty<MarketOccurrence>())
            if (entry.Start == ownerShop.Day)
                foreach (var id in entry.Definition.OfferedOrders) TryIssueOrder(id);
        ownerShop.Events.Publish(new ShopOrderDayStarted(ownerShop.Day));
    }

    private List<IGameItem> Delivery(ShopOrder order)
    {
        if (order == null || !orders.Contains(order) || order.Delivered || ownerShop.Day < order.Issued || ownerShop.Day > order.LastDay) return null;
        var goods = ownerShop.OwnedItems(accessibleOnly: true);
        var selected = new List<IGameItem>();
        for (int i = goods.Count - 1; i >= 0; i--)
        {
            var item = goods[i];
            if (item.Storage is ILockableStorage { IsLocked: true } || !order.Definition.Accepts.Value(item)) continue;
            selected.Add(item);
            if (selected.Count == order.Definition.Quantity) return selected;
        }
        return null;
    }

    public bool CanDeliverOrder(ShopOrder order) => Delivery(order) != null;
    public bool TryDeliverOrder(ShopOrder order)
    {
        ownerShop.RequireServiceAccess();
        if (!ownerShop.Player.IsMounted) return false;
        var goods = Delivery(order);
        if (goods == null || ownerShop.Player.Get<IPlayerWallet>().Balance > long.MaxValue - order.Credits) return false;
        var standing = ownerShop.Player.Get<PlayerReputation>().ForFaction(order.Definition.Faction);
        int completed = checked(DeliveryCount(order.Definition.Id)+1);
        ownerShop.InvokeService(_ =>
        {
            order.Delivered = true;
            deliveries[order.Definition.Id] = completed;
            List<Exception> errors = null;
            foreach (var item in goods)
                try { item.Destroy(); } catch (Exception e) { (errors ??= new()).Add(e); }
            ownerShop.Player.Get<IPlayerWallet>().Add(order.Credits);
            standing.Change(order.Definition.Reputation);
            if (!orders.Exists(candidate => !candidate.Delivered)) UnreadOrders = false;
            OrdersChanged?.Invoke();
            if (errors != null) throw new AggregateException("Order delivered with item cleanup errors.",errors);
        });
        return true;
    }

    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = new JObject();
        var rows = new JArray();
        foreach (var order in orders)
        {
            var row = new JObject { ["id"] = order.Definition.Id.FullId, ["day"] = order.Issued, ["credits"] = order.Credits, ["delivered"] = order.Delivered };
            if (order.SenderId is { } sender)
            {
                row["sender"] = sender.FullId;
                row["senderLabel"] = order.Requester?.Value;
            }
            rows.Add(row);
        }
        var counts = new JObject();
        foreach (var pair in deliveries) counts[pair.Key.FullId] = pair.Value;
        data["orderDeliveries"] = counts;
        data["unreadOrders"] = UnreadOrders;
        data["orders"] = rows;
        return data;
    }
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        orders.Clear(); deliveries.Clear(); UnreadOrders = data.Value<bool>("unreadOrders");
        if (data["orderDeliveries"] is JObject counts)
            foreach (var prop in counts.Properties()) deliveries[ResourceId.Parse(prop.Name)] = prop.Value.Value<int>();
        if (data["orders"] is not JArray rows) return;
        foreach (var row in rows)
            if (ownerShop.Catalog.Results.Get(BuiltInFlows.ShopOrders).TryGet(ResourceId.Parse(row.Value<string>("id")),out var definition))
            {
                ResourceId? sender = row.Value<string>("sender") is string key ? ResourceId.Parse(key) : null;
                TextRef savedRequester = null;
                if (sender is { } oldId && definition.Requesters?.ContainsKey(oldId) != true)
                    savedRequester = ownerShop.Texts.ForSource(oldId.Source).Bind(oldId, "name", row.Value<string>("senderLabel") ?? oldId.Id);
                orders.Add(new ShopOrder(definition,row.Value<int>("day"),sender,(long)row["credits"],savedRequester) { Delivered = row.Value<bool>("delivered") });
            }
    }
}

internal static class MarketOrders
{
    internal static readonly ResourceId Access = new("ps","network_upgrade","marketplace_requests");
    internal static void Register(RegistrationPlan plan)
    {
        RevolutionOrders.Register(plan);
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, writer => writer.Register(new NetworkUpgradeDefinition(Access,
            writer.Texts.Bind(Access, "title"), 250, whileHeld: binding => binding.Contribute(binding.Shop.Get<ShopOrderBoard>().AcceptingRequests, true))));
        plan.OnRegister(BuiltInFlows.ShopOrders, writer =>
        {
            void Add(string id, string faction, string item, int units, int duration, int credits, int reputation)
            {
                var wanted = new ResourceId("ps","item",item);
                var resource = new ResourceId("ps", "shop_order", id);
                writer.Register(new ShopOrderDefinition(resource,
                    new ResourceId("ps","faction",faction),
                    writer.Texts.Bind(resource, "title"), writer.Texts.Bind(resource, "description"),
                    units,duration,credits,reputation, candidate => candidate.Definition.Id.Equals(wanted), available: shop => shop.Get<ShopOrderBoard>().AcceptingRequests.Value)
                    {
                      RequestedGoods = writer.Texts.Bind(wanted, "name"),
                      Requester = writer.Texts.Bind(resource, "requester") });
            }
            Add("ll_soup_kitchen","lower_level","processed_meat",5,4,187,8);
            Add("medshortage_ll","lower_level","common_medical",3,3,60,8);
            Add("medshortage_ul","upper_level","common_medical",3,3,100,3);
            Add("medshortage_bm","black_market","common_medical",3,3,360,3);
            Add("ll_construction","lower_level","scrap_metal",5,3,75,6);
            Add("bm_construction","black_market","scrap_metal",5,3,100,3);
        });
    }
}
