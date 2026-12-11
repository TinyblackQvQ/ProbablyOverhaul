using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

internal static class RunStatisticsChecks
{
    private static ResourceId Id(string path) => ResourceId.Parse("ps::" + path);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run(ContentRegistration content, ItemRuntimeContext runtime)
    {
        var setup = new NewGameSetup(content.NewGame,content.Perks,false);
        setup.TrySelectScenario(Id("scenario/apprentice"));
        setup.SelectDifficulty(Id("difficulty/normal"));
        setup.TrySetSkipIntro(true);
        using var run = GameRun.Create(setup.CreateRequest(),content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        var stats = shop.Get<IShopRunStatistics>();
        var crime = new ResourceId("audit","crime","counterfeit");
        var security = shop.Get<ShopInvestigation>();
        var player = run.Player;
        security.Record(player,crime,65);
        long recorded = security.Outstanding;
        security.ReduceCrime(100,0);
        Check(recorded > 0 && security.Outstanding == 0 && stats.Snapshot().CrimeTotals[crime] == recorded,
            "clearing the outstanding investigation erased its historical total");

        var lease = shop.GetLease();
        if (lease == null) shop.Get<ShopTenancy>().StartLease(lease = new ShopLease(21, 7, 1));
        player.Get<IPlayerWallet>().SetBalance(50000);
        int due = lease.DueDay;
        long rent = lease.AmountDue;
        Check(!lease.TryPay(player, due - 1) && lease.TryPay(player,due) && !lease.TryPay(player,due), "settle exactly one period");
        var rentBook = stats.Snapshot();
        Check(rentBook.RentPaid == rent && rentBook.RentWeeksPaid == 1 && rentBook.ClosestCallDay == due &&
            rentBook.ClosestCallCredits == player.Get<IPlayerWallet>().Balance && !rentBook.ClosestCallMortgage, "record rent and post-payment balance");
        Check(lease.Defer(lease.DueDay) && stats.Snapshot().RentWeeksMissed == 1, "record a missed payment");

        var stashItem = content.ItemFactory.Create(OpeningTradeChecks.Stock);
        ((IItemValueOverride)stashItem).CustomUnitValue = 123;
        long worthWithoutItem = stats.EstimateNetWorth(shop);
        Check(shop.GetGrid(ShopArea.DisplayCase).Place(stashItem, 0, 0), "put a valuable owned item in the display case");
        long displayWorth = stats.EstimateNetWorth(shop);
        shop.Get<ShopStorefront>().SetPosterRaised(true);
        Check(shop.TryMove(ShopArea.DisplayCase, 0, 0, ShopArea.HiddenStash, 0, 0), "move the same item behind the poster");
        shop.Get<ShopStorefront>().SetPosterRaised(false);
        long stashWorth = stats.EstimateNetWorth(shop);
        Check(displayWorth > worthWithoutItem && stashWorth == displayWorth,
            $"Moving an owned item behind the closed poster must preserve estimated worth (display={displayWorth}, stash={stashWorth}).");

        shop.Get<ShopStorefront>().SetShutterOpen(true);
        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(OpeningTradeChecks.Merchant), next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext(), "welcome the controlled buyer");
        IGameItem item = null;
        long originalWorth = stats.EstimateNetWorth(shop);
        Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(OpeningTradeChecks.Stock, 7, entry =>
        {
            ((IItemValueOverride)entry).CustomUnitValue = 19;
            item = entry;
        }), "offer stock for a real receipt");
        Check(stats.EstimateNetWorth(shop) == originalWorth, "consigned goods cannot increase the player's estimated worth");
        var placement = shop.FrontCounter.Placed.First(p => ReferenceEquals(p.Item,item));
        int x = shop.Counter.Width;
        shop.Counter.Expand(x + 1, shop.Counter.Height);
        Check(shop.TryMove(ShopArea.FrontCounter, placement.OriginIndex % shop.FrontCounter.Width, placement.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter,x,0),
            "weigh the supplied unit");
        Check(shop.Get<ShopCounterTrade>().TryQuoteTrade(item, out var buy, out long cost) && buy == TradeDirection.PlayerBuys && shop.Get<ShopCounterTrade>().TryTradeAt(item,buy,cost),
            "complete the purchase");
        decimal localRate = shop.GetMarketPrices()?.PricePercent(item) ?? 0;
        long ownedValue = (long)decimal.Round(19 * (1 + localRate / 100));
        Check(stats.EstimateNetWorth(shop) == originalWorth - cost + ownedValue,
            "estimate owned stock using the current market after title and cash transfer");
        if (!shop.Counter.Contains(item))
        {
            Check(shop.Storage.TryGetPlacement(item,out var storage) &&
                shop.TryMove(ShopArea.Storage,storage.OriginIndex % shop.Storage.Width, storage.OriginIndex / shop.Storage.Width,ShopArea.Counter,x,0),
                "weigh the same purchased unit for resale");
        }
        Check(shop.Get<ShopCounterTrade>().TryQuoteTrade(item,out var sell,out long offer) && sell == TradeDirection.PlayerSells && offer > cost &&
            !shop.Get<ShopCounterTrade>().TryTradeAt(item,sell,offer-1) && shop.Get<ShopCounterTrade>().TryTradeAt(item,sell,offer), "complete one profitable sale");
        var sales = stats.Snapshot();
        Check(sales.CustomersServed == 1 && sales.GeorgioVisits == 0 && sales.GeorgioBoughtFrom == 0 && sales.StockSpent == cost && sales.TotalSales == offer && sales.ItemsSold == 1 &&
            sales.SalesToday == offer && sales.BestFlipBought == cost && sales.BestFlipSold == offer &&
            sales.BiggestSaleValue == offer && !string.IsNullOrEmpty(sales.BiggestSaleClient), "record the matched purchase, sale and customer");
        var ending = Id("ending/arrest");
        shop.Get<RunOutcome>().FinishRun(ending);
        long cash = player.Get<IPlayerWallet>().Balance;
        var ended = stats.Snapshot();
        Check(ended.SalesToday == offer && ended.BestDaySales == offer && ended.NetWorthByDay.SequenceEqual(new[]{stats.EstimateNetWorth(shop)}) &&
            ended.CreditsByDay.SequenceEqual(new[]{cash}), "ending samples the final day without resetting sales");
        shop.Get<RunOutcome>().FinishRun(ending);
        var saved = run.SaveData();
        using var restored = GameRun.Restore(JObject.Parse(saved.ToString()), content);
        var persisted = restored.Shop.Get<IShopRunStatistics>().Snapshot();
        Check(persisted.CreditsByDay.SequenceEqual(ended.CreditsByDay) && persisted.BestFlipSold == offer &&
            persisted.BiggestSaleClient == sales.BiggestSaleClient && persisted.CrimeTotals[crime] == recorded &&
            persisted.PlayedSeconds >= ended.PlayedSeconds, "restore the complete operating snapshot before mounting");
        Check(!restored.Shop.Get<ShopStorefront>().IsPosterRaised &&
            restored.Shop.GetGrid(ShopArea.HiddenStash).GetItem(0, 0)?.Definition.Id.Equals(OpeningTradeChecks.Stock) == true &&
            restored.Shop.Get<IShopRunStatistics>().EstimateNetWorth(restored.Shop) == stats.EstimateNetWorth(shop),
            "restore the hidden item's contribution to the ending's net worth");
        restored.Mount(runtime);
        restored.Shop.Mount(runtime);
        Check(restored.Shop.Get<IShopRunStatistics>().Snapshot().CustomersServed == 1, "restoring an active visit must not count a second arrival");
        var old = (JObject)saved.DeepClone();
        var sections = (JObject)old["shop"]["components"];
        sections.Remove(((IHostStateComponent)stats).StateId.FullId);
        using var legacy = GameRun.Restore(old,content);
        Check(legacy.Shop.Get<IShopRunStatistics>().Snapshot().CreditsByDay.Count == 0, "old saves begin with an empty history");

        var restoredStats = (IHostStateComponent)restored.Shop.Get<IShopRunStatistics>();
        var corrupt = restoredStats.SaveState(content.ItemFactory);
        corrupt["CreditsByDay"] = new JArray();
        try
        {
            restoredStats.RestoreState(corrupt, content.ItemFactory);
            throw new InvalidOperationException("Accepted mismatching daily series");
        }
        catch (ArgumentException) { }
        Check(restored.Shop.Get<IShopRunStatistics>().Snapshot().CreditsByDay.SequenceEqual(ended.CreditsByDay),
            "invalid restore changed the active operating history");
        var replacement = new ShopRunStatistics(restored.Shop);
        restored.Shop.Set<IShopRunStatistics>(replacement);
        var replacementLease = restored.Shop.GetLease();
        Check(replacementLease.TakeMortgage(restored.Player, due, 2000, .25m, 0, 1) &&
            replacementLease.TryPay(restored.Player,replacementLease.DueDay), "complete a real mortgage");
        var mortgage = replacement.Snapshot();
        Check(mortgage.MortgageWeeksPaid == 1 && mortgage.MortgagePaid == 2000 && mortgage.StoreBoughtWithMortgage &&
            mortgage.StoreBoughtDay == due+7 && mortgage.ClosestCallMortgage && !stats.Snapshot().StoreBoughtWithMortgage,
            "settlements update the currently installed contract and keep simultaneous runs independent");
        Check(restored.Shop.Get<RunOutcome>().TryResume(restored.Get<RunOutcome>().Ending), "leave the completed test ending");
        restored.Shop.Get<RunOutcome>().FinishRun(ResourceId.Parse("sample::ending/buyout"));
        Check(!restored.Shop.ResumeAfterPurchase() && restored.Shop.Get<RunOutcome>().TryResume(restored.Get<RunOutcome>().Ending),
            "a different contributor can name an ending buyout without granting continued play");
        restored.Shop.Get<RunOutcome>().FinishRun(Id("ending/buyout"));
        Check(restored.Shop.ResumeAfterPurchase() && restored.Get<RunOutcome>().Ending == null,
            "resuming an owned store accepts the canonical ID from the public ending operation");
        if (shop.CurrentVisit != null) shop.TryDismissCustomer();
        var evening = run.SaveData();
        evening.Remove("ending");
        evening["shop"]["shutterOpen"] = false;
        evening["shop"]["closedForDay"] = true;
        using var next = GameRun.Restore(evening,content);
        next.Mount(runtime); next.Shop.Mount(runtime);
        var book = next.Shop.Get<IShopRunStatistics>();
        long before = next.Player.Get<IPlayerWallet>().Balance;
        var services = next.Shop.Get<ShopNightServices>().QuoteNightServices(false, out _);
        long power = services.Where(line => line.Paid && line.Service.ExpenseCategory == BusinessStatEvent.Power).Sum(line => line.Cost);
        next.Shop.EndDay();
        var night = book.Snapshot();
        Check(next.Day == run.Day + 1 && night.SalesToday == 0 && night.CreditsByDay.SequenceEqual(new[]{before}) &&
            night.BestDay == run.Day && night.PowerSpent == power, "night settlement replaces the same day sample before any charges and resets today's sales");
        using var independent = GameRun.Create(setup.CreateRequest(),content);
        independent.Mount(runtime);
        independent.Shop.Mount(runtime);
        var counter = independent.Shop;
        counter.Get<ShopStorefront>().SetShutterOpen(true);
        var visitor = new ShopVisit(OpeningTradeChecks.Merchant);
        var terms = new CustomerBusinessStatistics(countSales: false, onArrival: (ledger,day) => ledger.Record(BusinessStatEvent.GeorgioVisit,day));
        visitor.Set<ICustomerBusinessStatistics>(terms);
        counter.Get<ShopVisitQueue>().Enqueue(visitor,next:true);
        Check(counter.Get<ShopVisitQueue>().TryCallNext(), "admit independently configured customer");
        var goods = content.ItemFactory.Create(OpeningTradeChecks.Stock);
        Check(((IItemOverflowDestination)counter.Counter).TryPlaceOverflow(goods) && counter.Get<ShopCounterTrade>().TryTrade(goods), "sell to independent visitor");
        var special = counter.Get<IShopRunStatistics>().Snapshot();
        Check(special.CustomersServed == 1 && special.GeorgioVisits == 1 && special.ItemsSold == 0,
            "the actual visit's rules determine special accounting independently of customer ID");
        Console.WriteLine("RUN STATISTICS PASS cash trades, rent, investigations, final and nightly sampling, full/legacy saves.");
    }
}
