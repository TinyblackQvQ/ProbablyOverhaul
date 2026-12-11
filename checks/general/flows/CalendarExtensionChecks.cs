using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Orchard;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story.Content;

internal static class CalendarExtensionChecks
{
    private static ResourceId Id(string path) => ResourceId.Parse("orchard_calendar::" + path);
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    internal static void Run(EventBus bus)
    {
        var route = Id("outside_destination/yard");
        var edition = Id("market_event/bulletin");
        var job = Id("shop_order/harvest");
        var customer = Id("customer/customer");
        var sample = Id("item/sample");
        var details = new List<(DialogueText, int)>();
        MarketEventDefinition bulletin = null;
        OutingEventDefinition closure = null;
        var registration = new ContentRegistration(new ItemRegistry(), bus);
        bool justPrices = false;
        var addon = new Mod("orchard_calendar", plan =>
        {
            plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(sample, ShapeGrid.SingleCell) { DefaultUnitValue = 100 }));
            plan.OnRegister(BuiltInFlows.Customers, w =>
            {
                var seller = new CustomerDefinition(customer, "Customer", _ => { }) { Trade = new CustomerTrade() };
                CustomerReception.Configure(seller);
                w.Register(seller);
            });
            plan.OnRegister(BuiltInFlows.ShopOrders, w => w.Register(new ShopOrderDefinition(job, ResourceId.Parse("ps::faction/revolution"),
                w.Texts.ForSource("orchard_calendar").Bind(job, "owner", "Grower"), null, 1, 1, 1, 0, _ => true)));
            plan.OnRegister(BuiltInFlows.MarketEvents, w =>
            {
                bulletin = new MarketEventDefinition(edition, w.Texts.ForSource("orchard_calendar").Bind(edition, "title", "Harvest bulletin"),
                    w.Texts.ForSource("orchard_calendar").Bind(edition, "body", "Field report"), 1, 1) { OfferedOrders = new[] { job } };
                w.Register(bulletin);
            });
            plan.OnRegister(BuiltInFlows.OutsideDestinations, w => w.Register(new OutsideDestinationDefinition(route, "Yard", _ => { })));
            plan.OnRegister(BuiltInFlows.OutingEvents, w =>
            {
                var id = Id("outing_event/closed");
                closure = new OutingEventDefinition(id, route, w.Texts.ForSource("orchard_calendar").Bind(id, "title", "Closed")) { ClosesDestination = true, Details = details };
                w.Register(closure);
            });
            plan.OnPostRegister(BuiltInFlows.StartingScenarios, w => w.SetWorldCalendar(() =>
                justPrices ? new PriceCalendar() : new CommunityCalendar(bulletin, closure)));
        }, null, "ps");
        registration.Load(new ContentMod[] { new BaseGameContent(), addon });
        details.Add((closure.Title, 1));
        Check(closure.Details.Count == 0, "Published route details still use caller-owned storage.");
        try { closure.ClosesDestination = false; throw new Exception("Published closure accepted an edit."); }
        catch (InvalidOperationException) { }

        var setup = new NewGameSetup(registration.NewGame, registration.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        setup.TrySetSkipIntro(true);
        var request = setup.CreateRequest();
        var runtime = new ItemRuntimeContext(bus);
        using var run = GameRun.Create(request, registration);
        var shop = run.Shop;
        run.Mount(runtime);
        shop.Mount(runtime);
        var calendar = (CommunityCalendar)run.Calendar;
        Check(shop.Get<ShopOrderBoard>().Orders.Count(order => order.Definition.Id.Equals(job)) == 1 &&
            shop.Get<ShopCalendar>().CalendarNotes(run.Day).Contains(bulletin.Title.Value), "External bulletin did not reach shop orders and calendar.");
        var args = new[] { "from the add-on" };
        var notice = new MarketOccurrence(bulletin, run.Day, arguments: args);
        args[0] = "changed";
        Check(notice.Arguments.Single() == "from the add-on", "An event retained mutable caller-owned arguments.");
        using (var other = GameRun.Create(request, registration, null, calendar))
        {
            var localOrder = other.Shop.Get<ShopOrderBoard>().Orders.Single(order => order.Definition.Id.Equals(job));
            Check(!ReferenceEquals(localOrder, shop.Get<ShopOrderBoard>().Orders.Single(order => order.Definition.Id.Equals(job))) &&
                calendar.Entries.Count == 1, "Another store advanced the world twice or reused an issued order.");
        }
        var destination = shop.Catalog.OutsideDestinations.Single(d => d.Id.Equals(route));
        Check(shop.Catalog.EnterDestination.Value(shop, destination), "Fresh route must be open.");
        shop.GetOutingEvents().StartOutingEvent(closure, 2);
        Check(!shop.Catalog.EnterDestination.Value(shop, destination), "External closure did not block this destination.");
        shop.Player.Get<PlayerProperties>().Set(ShopPlayerProperties.NewspaperDelivery, true);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(shop.OwnedItems().Any(item => item.TryGet<NewspaperEdition>(out var paper) &&
            paper.Articles.Contains((bulletin.Title.Value, bulletin.Description.Value))), "Newspaper did not print the provider's current bulletin.");

        var visit = new ShopVisit(customer);
        shop.Get<ShopVisitQueue>().Enqueue(visit, next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visit, "Could not call the test merchant.");
        Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(sample), "The merchant did not offer the test item.");
        var offered = VisitTradeStock.Items(shop.CurrentVisit).Single(item => item.Definition.Id.Equals(sample));
        using var unlisted = registration.ItemFactory.Create(sample);
        visit.Set<IAppraisalClient>(new CommunityAppraiser());
        var appraisal = shop.Get<ShopAppraisal>();
        Check(appraisal.TryPreviewEstimate(offered, 31, out var quote) && quote.TotalPayout == 13 &&
            appraisal.TrySubmitEstimate(offered, 31) && !appraisal.TryPreviewEstimate(unlisted, 31, out _),
            "Appraisal preview, submission and custody must use the current client.");
        Check(shop.Get<ShopCounterTrade>().TryGetCustomerAsk(offered, out var startingAsk), "Missing initial counter price.");
        calendar.Rate = 37;
        Check(shop.Get<ShopCounterTrade>().TryGetCustomerAsk(offered, out var increased) && increased == startingAsk + 37, "Counter quote ignored world prices.");
        calendar.Rate = -12;
        Check(shop.Get<ShopCounterTrade>().TryGetCustomerAsk(offered, out var decreased) && decreased == startingAsk - 12, "Counter cached a previous world price.");
        shop.TryDismissCustomer();
        var save = run.SaveData();
        using var restored = GameRun.Restore(save, registration);
        Check(restored.Shop.GetMarketPrices().PricePercent(unlisted) == -12 &&
            restored.Shop.GetOutingEvents().RemainingOutingDays(closure.Id) == 2 &&
            restored.Shop.GetMarketEvents().IsActive(edition) &&
            restored.Shop.Get<ShopOrderBoard>().Orders.Count(order => order.Definition.Id.Equals(job)) == 1,
            "Restoring an independent world lost its state or delivered today's order twice.");
        var beforeInstallation = run.SaveData();
        Check(beforeInstallation.Remove(calendar.SnapshotKey), "Expected this save to contain calendar state.");
        using (var installed = GameRun.Restore(beforeInstallation, registration))
        {
            var fresh = (CommunityCalendar)installed.Calendar;
            Check(fresh.Day == run.Day && fresh.Rate == 0 && !fresh.IsActive(edition) &&
                fresh.RemainingOutingDays(closure.Id) == 0 && installed.Shop.Catalog.EnterDestination.Value(installed.Shop, destination),
                "Installing a calendar on an existing shop must start with its own defaults on the saved date.");
        }
        justPrices = true;
        using var partial = GameRun.Create(request, registration);
        var prices = (PriceCalendar)partial.Calendar;
        prices.Rate = 19;
        Check(partial.Shop.GetMarketEvents() == null && partial.Shop.GetOutingEvents() == null &&
            partial.Shop.Catalog.SupplierMarketAdjustment.Value(new SupplierQuote(partial.Shop, unlisted, null)) == 19 &&
            partial.Shop.Get<ShopMarketDay>().Day == partial.Day, "A prices-only world must retain both its quotes and shop-day processing.");
        Console.WriteLine("External prices, news, orders, route closure, appraisal preview and world restore passed.");
    }
}
