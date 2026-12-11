using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static partial class BarterAndOutputDragRegressionChecks
{
    private static void CheckBarterSettlementFailures(ContentRegistration content)
    {
        using var run = CreateRun(content);
        var runtime = CreateRuntime();
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(ResourceId.Parse("ps::customer/normalFoodBarter")), next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext(), "call barter customer for settlement checks");
        AdvanceAll(shop);

        var visit = shop.CurrentVisit;
        var session = shop.ActiveTrade;
        var meat = ResourceId.Parse("ps::item/processed_meat");
        var scrap = ResourceId.Parse("ps::item/scrap_metal");
        int completions = 0;
        IGameItem reward = null;
        var barter = new CounterBarter(shop, visit, null, () => "Two payments",
            new[] { new CounterBarterBundle((s, items) => items.Add(reward = s.ItemFactory.Create(scrap))) },
            new Predicate<IGameItem>[] { item => item.Definition.Id.Equals(meat), item => item.Definition.Id.Equals(meat) },
            dismissOnComplete: false, onAccepted: (_, _) => completions++,
            stateKey: "test::component/two_payments").Attach();
        Check(barter.InstantiateOffer(), "offer synthetic two-payment barter");
        var payments = new[] { content.ItemFactory.Create(meat), content.ItemFactory.Create(meat) };
        foreach (var payment in payments)
        {
            payment.TransferOwnership(run.Player.OwnerId);
            shop.RestoreItem(payment, ShopArea.Counter);
        }
        int[] origins = payments.Select(item => shop.Counter.Position(item).OriginIndex).ToArray();
        Check(barter.CanAccept, "two matching payments on counter");

        var exportError = new InvalidOperationException("second payment export");
        void FailSecondExport()
        {
            if (payments.All(item => !shop.Counter.Contains(item))) throw exportError;
        }
        shop.Counter.LayoutChanged += FailSecondExport;
        try { barter.TryAccept(); throw new Exception("Second export failure was suppressed."); }
        catch (AggregateException e) when (e.Flatten().InnerExceptions.Contains(exportError)) { }
        finally { shop.Counter.LayoutChanged -= FailSecondExport; }
        Check(barter.Pending && completions == 0 && visit.Get<VisitTrading>().Purchases?.Sales.Count is null or 0 &&
            payments.All(item => run.Player.OwnerId.Equals(item.OwnerId)) && reward.OwnerId == null &&
            payments.Select(item => shop.Counter.Position(item).OriginIndex).SequenceEqual(origins) &&
            VisitTradeStock.Contains(shop.CurrentVisit, reward), "failure during export restores both exact positions and leaves the offer pending");

        var saleError = new InvalidOperationException("sale listener");
        var changedError = new InvalidOperationException("trade item listener");
        var finishError = new InvalidOperationException("deal listener");
        var notified = new List<IGameItem>();
        var changedItems = new List<IGameItem>();
        int changed = 0, accepted = 0;
        shop.Get<ShopCounterTrade>().SaleSettled += (_, _) => throw saleError;
        shop.Get<ShopCounterTrade>().SaleSettled += (buyer, receipt) =>
        {
            notified.Add(receipt.Item);
            Check(ReferenceEquals(buyer, visit) && !barter.Pending && visit.Get<VisitTrading>().Purchases.Sales.Count == 2 &&
                payments.All(item => visit.OwnerId.Equals(item.OwnerId)) && run.Player.OwnerId.Equals(reward.OwnerId) &&
                run.Player.HeldItems.Contains(reward) && !VisitTradeStock.Contains(shop.CurrentVisit, reward),
                "each receipt sees both payments, player reward and terminal barter state");
            Check(!barter.TryAccept() && !shop.Get<ShopCounterTrade>().TryAcceptCounterBarter() && !shop.TryDismissCustomer(),
                "receipt listeners cannot duplicate an acceptance or dismiss the original visitor mid-batch");
        };
        session.ItemChanged += (actor, item) =>
        {
            if (ReferenceEquals(actor, visit)) { changed++; throw changedError; }
        };
        session.ItemChanged += (actor, item) =>
        {
            if (ReferenceEquals(actor, visit)) changedItems.Add(item);
        };
        shop.Get<ShopCounterTrade>().DealAccepted += (_, _) => throw finishError;
        shop.Get<ShopCounterTrade>().DealAccepted += (customer, _) =>
        {
            accepted++;
            Check(ReferenceEquals(customer, visit) && shop.TryDismissCustomer(), "completed deal permits dismissal");
        };
        try { barter.TryAccept(); throw new Exception("Committed observer failures were suppressed."); }
        catch (AggregateException e)
        {
            var causes = e.Flatten().InnerExceptions;
            Check(causes.Count == 6 && causes.Count(error => error == saleError) == 2 &&
                causes.Count(error => error == changedError) == 3 && causes.Contains(finishError),
                "all observer errors retain their original causes");
        }
        Check(notified.Count == 2 && payments.All(notified.Contains) && changed == 3 && accepted == 1 &&
            changedItems.Count == 3 && payments.All(changedItems.Contains) && changedItems.Contains(reward) &&
            completions == 1 && !barter.Pending && shop.CurrentVisit == null && run.Player.HeldItems.Contains(reward),
            "every payment and reward reported once and original visitor finished after listener failures");
    }
}
