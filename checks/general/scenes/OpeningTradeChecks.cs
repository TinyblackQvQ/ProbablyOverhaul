using ProbablyOverhaul.Players;
using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

internal sealed class OpeningTradeChecks : ContentMod
{
    internal static readonly ResourceId WaterBench = new("opening_checks", "scenario", "water_bench");
    internal static readonly ResourceId Merchant = new("opening_checks", "customer", "merchant");
    internal static readonly ResourceId Stock = new("opening_checks", "item", "stock");
    internal static readonly ResourceId Order = new("opening_checks", "shop_order", "delivery");
    internal static readonly ResourceId Market = new("opening_checks", "market_event", "delivery");
    internal OpeningTradeChecks() : base("opening_checks", "ps") { }
    private static void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.StartingScenarios,w => w.Register(new StartingScenarioDefinition(WaterBench, initializeNew: run =>
        {
            void Give(string key, Action<IGameItem> prepare = null) => run.Shop.AddStartingItem(StockItem.Item(key), prepare:prepare);
            void Fill(IGameItem item, int water, int mineral)
            {
                var bottle = item.Get<ProbablyOverhaul.Chemistry.ILiquidContainer>();
                var liquid = new ProbablyOverhaul.Chemistry.GameLiquid(bottle.Contents.Catalog);
                liquid.SetAmount(liquid.Catalog.Get(ResourceId.Parse("ps::chemical/water")), water);
                liquid.SetAmount(liquid.Catalog.Get(ResourceId.Parse("ps::chemical/mineral")), mineral);
                Check(bottle.SetContents(liquid), "fill the test vessel");
            }
            Give("water_test_container", box => StockItem.Fill(run.Shop.ItemFactory, box.Get<IItemStorageAccess>(), "water_test_strip", 4));
            Give("water_tablet_container", box => StockItem.Fill(run.Shop.ItemFactory, box.Get<IItemStorageAccess>(), "water_tablet", 2));
            Give("large_bottled_water", bottle => Fill(bottle, 1300000, 50000));
            Give("water_jug", jug => Fill(jug, 3900000, 250000));
            Give("water_pitcher");
            Give("portable_water_purifier", tool => tool.Get<IPortablePurifier>().SetRemaining(85));
            Give("bottle_printer", printer => StockItem.Fill(run.Shop.ItemFactory,
                printer.Get<ProbablyOverhaul.Machines.IWorkstationAccess>(), "energy_credit", 1));
        }) { IncludeStandardDossier = false, IncludeStandardSupplies = false }));
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Stock, ShapeGrid.SingleCell)));
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            var merchant = CustomerDefinition.Invited(Merchant, "Merchant", _ => {});
            merchant.Trade = new CustomerTrade((_,_) => 31, _ => 500);
            merchant.Extend(visit => visit.Set<IWholesaleOffer>(new WholesaleOffer(20)));
            w.Register(merchant);
        });
        plan.OnRegister(BuiltInFlows.ShopOrders, w =>
            w.Register(new ShopOrderDefinition(Order, ResourceId.Parse("ps::faction/revolution"), w.Texts.Bind(Order,"title"), null,
                3, 4, 47, 0, item => item.Definition.Id.Equals(Stock))));
        plan.OnRegister(BuiltInFlows.MarketEvents, w =>
            w.Register(new MarketEventDefinition(Market, w.Texts.Bind(Market,"title"), null, 1, 1)
                { DrawRandomly = false, OfferedOrders = new[] { Order } }));
    }
    internal static void CheckWholesale(ContentRegistration content, ItemRuntimeContext runtime)
    {
        var setup = new NewGameSetup(content.NewGame,content.Perks,false);
        Check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice")), "select shop");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var original = GameRun.Create(setup.CreateRequest(),content);
        original.Mount(runtime); original.Shop.Mount(runtime);
        var shop = original.Shop;
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(Merchant),next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Equals(Merchant), "call the configured supplier");
        var history = shop.Get<IShopRunStatistics>().Snapshot();
        Check(history.CustomersServed == 1, "record the one actual arrival");
        int[] prices = { 11, 19, 23 };
        foreach (int price in prices) Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(Stock,price), "offer the test lot");
        var snapshot = original.SaveData();

        using (var restored = GameRun.Restore(snapshot,content))
        {
            restored.Mount(runtime); restored.Shop.Mount(runtime);
            var market = restored.Shop;
            var stock = market.FrontCounter.Placed.Where(p => VisitTradeStock.Contains(market.CurrentVisit, p.Item)).ToArray();
            var quote = market.Get<ShopCounterTrade>().QuoteWholesale();
            Check(quote.Count == prices.Length && stock.Length == quote.Count, "restore all consigned goods");
            long funds = quote.Price - 1;
            restored.Player.Get<IPlayerWallet>().SetBalance(funds);
            int purchases = 0;
            using var listener = restored.Player.Get<ITradeAbility>().Purchased.Subscribe(_ => purchases++);
            Check(!market.Get<ShopCounterTrade>().TryBuyWholesale(quote) && restored.Player.Get<IPlayerWallet>().Balance == funds && purchases == 0 &&
                stock.All(p => VisitTradeStock.Contains(market.CurrentVisit, p.Item)), "unaffordable lot preserves funds and title");
            var unit = stock.First();
            Check(market.TryMove(ShopArea.FrontCounter, unit.OriginIndex % market.FrontCounter.Width,
                unit.OriginIndex / market.FrontCounter.Width, ShopArea.Counter, 0, 0) && market.Get<ShopCounterTrade>().TryTrade(unit.Item), "purchase one consigned unit");
            long after = restored.Player.Get<IPlayerWallet>().Balance;
            var book = market.Get<IShopRunStatistics>();
            Check(book.Snapshot().CustomersServed == 1 && book.Snapshot().StockSpent == funds - after,
                "restored visit and rejected lot do not add a visit or phantom expense");

            Check(!market.Get<ShopCounterTrade>().TryBuyWholesale(quote) && market.Get<ShopCounterTrade>().QuoteWholesale().Count == prices.Length - 1 &&
                restored.Player.Get<IPlayerWallet>().Balance == after && purchases == 1, "selling one unit invalidates the old lot quote without a second charge");
        }
        var entire = shop.Get<ShopCounterTrade>().QuoteWholesale();
        var items = VisitTradeStock.Items(shop.CurrentVisit).ToArray();
        original.Player.Get<IPlayerWallet>().SetBalance(entire.Price);
        Check(shop.Get<ShopCounterTrade>().TryBuyWholesale(entire) && !shop.Get<ShopCounterTrade>().TryBuyWholesale(entire) && original.Player.Get<IPlayerWallet>().Balance == 0 &&
            items.All(original.Player.HeldItems.Contains), "one exact-balance payment transfers every original item once");
        Check(shop.Get<IShopRunStatistics>().Snapshot().StockSpent == entire.Price, "record the settled total of a multi-line cash purchase");

    }
}
