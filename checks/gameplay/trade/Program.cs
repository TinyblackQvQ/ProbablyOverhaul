using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

using var bus = new EventBus(error => throw error);
var content = new ContentRegistration(new ItemRegistry(), bus);
content.Load(new[] { new TradeTools() });
ActorSettlementChecks.Run(content.ItemFactory, TradeTools.Stock);
using (var holder = Player.CreateNew(content.Perks, new[] { TradeTools.Purse }))
{
    if (holder.Get<PlayerPerks>() is not RegisteredPlayerPerks)
        throw new Exception("The selected perk factory must install the collection used by this player.");
    holder.Get<IPlayerWallet>().SetBalance(37);
    using var loaded = Player.Restore(content, holder.SaveData());
    if (loaded.Get<IPlayerWallet>() is not TestWallet { Balance: 37 })
        throw new Exception("A wallet installed by a restored perk must receive the saved balance.");
}
using var owner = Player.CreateNew(content);
using (var seller = Player.CreateNew(content))
using (var offered = content.ItemFactory.Create(TradeTools.Stock))
{
    var charged = owner.Get<IPlayerWallet>();
    var paid = seller.Get<IPlayerWallet>();
    var replacement = new TestWallet(43);
    var session = new TradeSession(owner, seller, _ =>
    {
        seller.Set<IPlayerWallet>(replacement);
        owner.Set<IPlayerWallet>(replacement);
        return false;
    });
    if (session.TryTrade(owner, offered, 17) || charged.Balance != 600 || paid.Balance != 600 || replacement.Balance != 43)
        throw new Exception("A rejected sale must undo both payments on the accounts that made them.");
    session.Close();
    using (var copy = Player.Restore(content, owner.SaveData()))
        if (copy.Get<IPlayerWallet>().Balance != 43)
            throw new Exception("Saving an independently implemented permanent wallet must preserve its balance.");
    owner.Set<IPlayerWallet>(charged);
    using (owner.Override<IPlayerWallet>(replacement))
    using (var copy = Player.Restore(content, owner.SaveData()))
        if (copy.Get<IPlayerWallet>().Balance != charged.Balance)
            throw new Exception("A temporary wallet must not replace the durable balance in a snapshot.");
}
using var shop = new ShopSession(owner, content.ItemFactory, content.Shop, counterWidth: 1, counterHeight: 1);
var phoneWallet = owner.Get<IPlayerWallet>();
try { shop.Get<ShopPhoneServices>().TryUsePhoneService(TradeTools.Phone); throw new Exception("Expected the failed service."); }
catch (ApplicationException) { }
if (phoneWallet.Balance != 600 || owner.Get<IPlayerWallet>().Balance != 29 || shop.Get<ShopPhoneServices>().HasPhoneUpgrade(TradeTools.Phone))
    throw new Exception("A failed service must restore the charged account and release its one-time upgrade.");
owner.Set<IPlayerWallet>(phoneWallet);
var visit = new ShopVisit(TradeTools.Merchant);
visit.Set(new PerfumeInfluence(2));
if (visit.TryApplyBargainAnalysis(9, static () => false) || !visit.TryApplyBargainAnalysis(0))
    throw new Exception("A failed payment must leave the analysis available; a successful zero bonus consumes it.");
shop.Get<ShopVisitQueue>().Enqueue(visit);
try { shop.Override(new ShopVisitQueue(shop)); throw new Exception("Shadowed the durable queue."); }
catch (InvalidOperationException) { }
try { owner.Remove(owner.Get<PlayerPerks>()); throw new Exception("Removed attached perk state from its player."); }
catch (InvalidOperationException) { }
var priority = new ShopVisit(TradeTools.Merchant);
priority.Data["first"] = true;
shop.Get<ShopVisitQueue>().Enqueue(priority);
var queueSnapshot = shop.SaveData();
using (var queuePlayer = Player.CreateNew(content))
using (var queueShop = new ShopSession(queuePlayer, content.ItemFactory, content.Shop, counterWidth: 1, counterHeight: 1))
{
    queueShop.ReadData(queueSnapshot);
    queueShop.Get<ShopStorefront>().SetShutterOpen(true);
    var queue = queueShop.Get<ShopVisitQueue>();
    if (queue.Count != 2 || !queue.TryCallNext() || (bool?)queueShop.CurrentVisit.Data["first"] != true ||
        !queueShop.TryDismissCustomer() || !queue.TryCallNext() || queueShop.CurrentVisit.Data["first"] != null)
        throw new Exception("The queue must persist the registered ordering and admit each occurrence once.");
}
shop.Get<ShopStorefront>().SetShutterOpen(true);
if (!shop.Get<ShopVisitQueue>().TryCallNext() || !shop.TryDismissCustomer())
    throw new Exception("Could not release the priority visitor.");
var snapshot = shop.SaveData();
using var other = Player.CreateNew(content);
using var restored = new ShopSession(other, content.ItemFactory, content.Shop, counterWidth: 1, counterHeight: 1);
restored.ReadData(snapshot);
var waiting = restored.SaveData()["waiting"]?[0]?["components"];
if ((int?)waiting?["probablystolen::component/perfume_influence"]?["strength"] != 2 ||
    (int?)waiting?["probablystolen::component/bargain_analysis"]?["bonus"] != 0)
    throw new Exception("Resaving before admission lost an optional visit component.");
restored.Get<ShopStorefront>().SetShutterOpen(true);
if (!restored.Get<ShopVisitQueue>().TryCallNext() || !restored.CurrentVisit.Get<ICustomerStock>().TryOffer(TradeTools.Stock,
        item => item.TransferOwnership(restored.CurrentVisit.OwnerId)))
    throw new Exception("The saved merchant could not offer its stock.");
var current = restored.CurrentVisit;
var goods = VisitTradeStock.Items(restored.CurrentVisit).Single();
if (current.GetBargainBonus() != 0 || current.TryApplyBargainAnalysis(8) ||
    current.Get<PerfumeInfluence>().Strength != 2 ||
    !restored.Get<ShopCounterTrade>().TryGetCustomerAsk(goods, out var price) || price != 75)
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
        !ReferenceEquals(restored.ActiveTrade, trade) || restored.Get<ShopCounterTrade>().MerchantStockPageCount != 2 ||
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
    if (!ReferenceEquals(reloaded.ActiveTrade?.Second, savedVisit) || !reloaded.Get<ShopCounterTrade>().TryShowMerchantStockPage(2) || !ReferenceEquals(second, reloaded.FrontCounter.GetItem(0, 0)))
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

sealed class RegisteredPlayerPerks : PlayerPerks
{
    public RegisteredPlayerPerks(Player player, PerkRegistry catalog) : base(player, catalog) { }
}

sealed class TestWallet : IPlayerWallet
{
    public long Balance { get; private set; }
    public TestWallet(long balance) => Balance = balance;
    public void Add(long amount) => SetBalance(checked(Balance + amount));
    public void SetBalance(long amount) => Balance = amount;
}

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
    internal static readonly ResourceId Purse = new("ps", "perk", "wallet_test");
    internal static readonly ResourceId Phone = new("ps", "phone_service", "wallet_test");
    internal static readonly ResourceId Merchant = new("ps", "customer", "trade_fixture");
    public TradeTools() : base(ResourceId.VanillaSource) { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Perks, w =>
        {
            var catalog = w.Perks;
            w.ReplaceMain(catalog.CreatePlayerPerks, player => new RegisteredPlayerPerks(player, catalog));
            var purse = new PerkDefinition(Purse);
            w.Register(purse);
            w.ReplaceMain(purse.Attach, player => player.Set<IPlayerWallet>(new TestWallet(100)));
        });
        plan.OnRegister(BuiltInFlows.PlayerProperties, w => w.OnPlayerCreated(p =>
        {
            if (p.Get<IPlayerWallet>().Balance != 600) throw new Exception("Missing wallet during early player assembly.");
        }));
        plan.OnRegister(BuiltInFlows.Items, w => w.OnShopCreated(shop =>
        {
            if (shop.Get<ShopVisitQueue>().Count != 0) throw new Exception("Missing queue during early shop assembly.");
        }));
        plan.OnRegister(BuiltInFlows.PhoneServices, w => w.Register(new PhoneServiceDefinition(Phone, "Test", shop =>
        {
            shop.Player.Set<IPlayerWallet>(new TestWallet(29));
            throw new ApplicationException("Service failed after wallet replacement.");
        }, cost: 7, oneTime: true)));
        PerfumeInfluence.Configure(plan);
        BargainAnalysisRules.Configure(plan);
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            w.ReplaceMain(w.Shop.VisitQueuePosition,
                (visit, _, requested) => (bool?)visit.Data["first"] == true ? 0 : requested);
            w.ReplaceMain(w.Shop.CreateCustomerStock, (shop, visit) => new FixtureStock(shop, visit));
            w.Register(new CustomerDefinition(Merchant, "Fixture", _ => { }) { Trade = new CustomerTrade() });
        });
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Stock, ShapeGrid.SingleCell) { DefaultUnitValue = 100 }));
    }
}
