using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

using var bus = new EventBus(error => throw error);
var content = new ContentRegistration(new ItemRegistry(), bus);
content.Load(new[] { new TradeTools() });
ActorSettlementChecks.Run(content.ItemFactory, TradeTools.Stock);
using var owner = Player.CreateNew(content);
using var shop = new ShopSession(owner, content.ItemFactory, content.Shop, counterWidth: 1, counterHeight: 1);
var visit = new ShopVisit(TradeTools.Merchant);
visit.Set(new PerfumeInfluence(2));
if (visit.TryApplyBargainAnalysis(9, static () => false) || !visit.TryApplyBargainAnalysis(0))
    throw new Exception("A failed payment must leave the analysis available; a successful zero bonus consumes it.");
shop.QueueCustomer(visit);
var snapshot = shop.SaveData();
using var other = Player.CreateNew(content);
using var restored = new ShopSession(other, content.ItemFactory, content.Shop, counterWidth: 1, counterHeight: 1);
restored.ReadData(snapshot);
var waiting = restored.SaveData()["waiting"]?[0]?["components"];
if ((int?)waiting?["probablystolen::component/perfume_influence"]?["strength"] != 2 ||
    (int?)waiting?["probablystolen::component/bargain_analysis"]?["bonus"] != 0)
    throw new Exception("Resaving before admission lost an optional visit component.");
restored.SetShutterOpen(true);
if (!restored.TryCallNextCustomer() || !restored.CurrentVisit.Get<ICustomerStock>().TryOffer(TradeTools.Stock,
        item => item.TransferOwnership(restored.CurrentVisit.OwnerId)))
    throw new Exception("The saved merchant could not offer its stock.");
var current = restored.CurrentVisit;
var goods = VisitTradeStock.Items(restored.CurrentVisit).Single();
if (current.GetBargainBonus() != 0 || current.TryApplyBargainAnalysis(8) ||
    current.Get<PerfumeInfluence>().Strength != 2 ||
    !restored.TryGetCustomerAsk(goods, out var price) || price != 75)
    throw new Exception("Reload lost a queued visit effect or applied the supplier discount twice.");
var trade = restored.ActiveTrade;
var ledger = current.Get<VisitTradeStock>();
var originalOffers = current.Get<ICustomerStock>();
using (var pending = content.ItemFactory.Create(TradeTools.Stock))
{
    bool refusedSnapshot = false;
    bool placed = ledger.TryReceive(pending, new CustomerStockTerms(17), () =>
    {
        try { restored.SaveData(); }
        catch (InvalidOperationException) { refusedSnapshot = true; }
    });
    if (placed || !refusedSnapshot || ledger.Entries.ContainsKey(pending) || pending.IsHeld())
        throw new Exception("A rejected placement must release the item and cannot publish an incomplete save.");
}
var consigned = content.ItemFactory.Create(TradeTools.Stock);
consigned.TransferOwnership(other.OwnerId);
consigned.CustomName = "consigned";
var alternate = new IndependentStock(restored, current);
Newtonsoft.Json.Linq.JObject live;
using (current.Override<ICustomerStock>(alternate))
{
    if (!ReferenceEquals(trade.Second, current) || !ReferenceEquals(trade.Second.Get<VisitTradeStock>(), ledger) ||
        originalOffers.TryOffer(consigned) || !current.Get<ICustomerStock>().TryOffer(consigned) ||
        !ReferenceEquals(restored.ActiveTrade, trade) || restored.MerchantStockPageCount != 2 ||
        ledger.Entries[goods].Basis != 100 || ledger.Entries[consigned].Basis != 37 ||
        !current.OwnerId.Equals(goods.OwnerId) || !other.OwnerId.Equals(consigned.OwnerId))
        throw new Exception("Changing the offering policy lost a trade party, an asking price or an item's title.");
    live = restored.SaveData();
}
if (!ReferenceEquals(current.Get<ICustomerStock>(), originalOffers) || ledger.Entries.Count != 2)
    throw new Exception("Removing the offering override must preserve both listings.");
var effects = live["visit"]?["components"];
if ((int?)effects?["probablystolen::component/bargain_analysis"]?["bonus"] != 0 ||
    (int?)effects?["probablystolen::component/perfume_influence"]?["strength"] != 2)
    throw new Exception("Active and queued visits must use the same snapshot fields.");

using (var reader = Player.CreateNew(content))
using (var reloaded = new ShopSession(reader, content.ItemFactory, content.Shop, counterWidth: 1, counterHeight: 1))
{
    reloaded.ReadData(live);
    var previous = reloaded.CurrentVisit.Get<ICustomerStock>();
    var savedVisit = reloaded.CurrentVisit;
    var listings = savedVisit.Get<VisitTradeStock>().Entries;
    var first = reloaded.FrontCounter.GetItem(0, 0);
    var second = listings.Keys.Single(item => item.CustomName == "consigned");
    if (previous is not FixtureStock || listings.Count != 2 || listings[first].Basis != 100 ||
        !listings[first].Market || listings[second].Basis != 37 || listings[second].Market ||
        !savedVisit.OwnerId.Equals(first.OwnerId) || !reader.OwnerId.Equals(second.OwnerId))
        throw new Exception("Saving with an active override must preserve both physical listings, prices and titles.");
    reloaded.Mount(new ItemRuntimeContext(bus));
    if (!ReferenceEquals(reloaded.ActiveTrade?.Second, savedVisit) || !reloaded.TryShowMerchantStockPage(2) || !ReferenceEquals(second, reloaded.FrontCounter.GetItem(0, 0)))
        throw new Exception("The restored second page must show the same instance as the visit ledger.");
    if (!reloaded.TryDismissCustomer() || !reloaded.TryWelcomeCustomer(TradeTools.Merchant))
        throw new Exception("Could not open the second occurrence of the same customer.");
    if (second.Lifecycle != ItemLifecycle.Alive || !reader.HeldItems.Contains(second) ||
        !reloaded.FrontCounter.Owns(second) || !reader.OwnerId.Equals(second.OwnerId))
        throw new Exception("Withdrawing an unsold consignment must return the player's same physical item.");
    var next = reloaded.CurrentVisit.Get<ICustomerStock>();
    using var staleOffer = content.ItemFactory.Create(TradeTools.Stock);
    if (next is not FixtureStock || ReferenceEquals(next, previous) || reloaded.CurrentVisit.Get<VisitTradeStock>().Entries.Count != 0 ||
        previous.TryOffer(staleOffer) || new IndependentStock(reloaded, savedVisit).TryOffer(staleOffer) || staleOffer.IsHeld())
        throw new Exception("A closed visit must not place goods on the next visit's counter.");
    staleOffer.CustomName = "unlisted";
    if (next.TryOffer(staleOffer) || reloaded.CurrentVisit.Get<VisitTradeStock>().Entries.Count != 0 || staleOffer.IsHeld())
        throw new Exception("The replacement stock's admission rule must apply to the actual offer.");
    reloaded.ActiveTrade.Close();
    staleOffer.CustomName = "closed";
    if (new IndependentStock(reloaded, reloaded.CurrentVisit).TryOffer(staleOffer) ||
        next.TryOffer(staleOffer) || staleOffer.IsHeld())
        throw new Exception("A closed trade cannot receive new offers while the visitor is still present.");
}
Console.WriteLine("Trade gameplay PASS pricing, queued visits, interchangeable offering policies, paged custody and title persistence.");

sealed class FixtureStock : CustomerStock
{
    public FixtureStock(ShopSession shop, ShopVisit visit) : base(shop, visit) { }
    protected override bool Offer(IGameItem item, long? fixedPrice, bool nearCenter, bool queueWhenFull) =>
        item.CustomName != "unlisted" && base.Offer(item, fixedPrice, nearCenter, queueWhenFull);
}

sealed class IndependentStock : ICustomerStock
{
    private readonly ShopSession shop;
    private readonly ShopVisit visit;

    public IndependentStock(ShopSession shop, ShopVisit visit) { this.shop = shop; this.visit = visit; }

    public bool TryOffer(IGameItem item, bool queueWhenFull = true) =>
        CounterStockPlacement.TryOffer(shop, visit, item, 37, queueWhenFull: queueWhenFull);

    // This policy only takes existing items on consignment.
    public bool TryOffer(ResourceId id, Action<IGameItem> prepare = null, bool nearCenter = false) => false;
    public bool TryOffer(ResourceId id, long price, Action<IGameItem> prepare = null, bool nearCenter = false) => false;
}

sealed class TradeTools : ContentMod
{
    internal static readonly ResourceId Stock = new("ps", "item", "trade_fixture");
    internal static readonly ResourceId Merchant = new("ps", "customer", "trade_fixture");
    public TradeTools() : base(ResourceId.VanillaSource) { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        PerfumeInfluence.Configure(plan);
        BargainAnalysisRules.Configure(plan);
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            w.ReplaceMain(w.Shop.CreateCustomerStock, (shop, visit) => new FixtureStock(shop, visit));
            w.Register(new CustomerDefinition(Merchant, "Fixture", _ => { }) { Trade = new CustomerTrade() });
        });
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Stock, ShapeGrid.SingleCell) { DefaultUnitValue = 100 }));
    }
}
