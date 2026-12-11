using ProbablyOverhaul.Dialogue;
using System;
using System.Linq;
using Orchard;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static class BarterExtensionChecks
{
    internal static void Run(EventBus bus)
    {
        CheckReplacement(bus, replaceGoods: false);
        CheckReplacement(bus, replaceGoods: true);
        Console.WriteLine("External barter offer and independently replaced goods passed.");
    }

    private static void RequireFrozen(Action change)
    {
        try { change(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("A published definition still accepts registration edits.");
    }

    private static void CheckReplacement(EventBus bus, bool replaceGoods)
    {
        var registration = new ContentRegistration(new ItemRegistry(), bus);
        var contributor = new BarterReplacement(replaceGoods);
        registration.Load(new ContentMod[] { new BaseGameContent(), contributor });
        var customer = registration.Shop.Customers.Single(c => c.Id.Equals(BarterReplacement.Visitor));
        RequireFrozen(() => customer.RandomWarrant = null);
        RequireFrozen(() => customer.Trade.AllowsBargainingFor = _ => false);
        RequireFrozen(() => registration.NewGame.Difficulties[0].PropertyBasePrice = 0);
        var role = registration.Results.Get(BuiltInFlows.MachineSectionTypes)[MachineSectionTypes.OutputId];
        using (var printer = registration.ItemFactory.Create(ResourceId.Parse("ps::item/bottle_printer")))
        {
            if (!printer.TryGetSectionLayout(out var layout) || !layout.TryGetSection(MachineSectionTypes.OutputId, out var output) ||
                !ReferenceEquals(output.Type, role) || !role.IsService || role.IsOutput)
                throw new Exception("The printer must use this registration's replacement output section.");
        }
        var setup = new NewGameSetup(registration.NewGame, registration.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        setup.TrySetSkipIntro(true);
        using var run = GameRun.Create(setup.CreateRequest(), registration);
        var shop = run.Shop;
        IGameItem addedBox = null;
        shop.AddStartingItem(IndependentBox.DefinitionId, ShopArea.Storage, box => addedBox = box);
        var runtime = new ItemRuntimeContext(bus);
        run.Mount(runtime);
        shop.Mount(runtime);
        using (var part = registration.ItemFactory.Create(BarterReplacement.Marker))
        {
            if (!addedBox.Storage.TryPutItem(part, 0) || !ReferenceEquals(part.Runtime, runtime) || !run.Player.HeldItems.Contains(part) ||
                shop.Get<ShopItemActions>().ResolveTarget(part)?.Root != addedBox || ((IItemSlotTransfer)shop.Counter).TryPutItem(part, 0))
                throw new Exception("The shop must locate the external box's real child and refuse a duplicate deposit.");
            if (!addedBox.Storage.TryExportItem(0, out var taken) || !ReferenceEquals(taken, part) || taken.Runtime != null ||
                !((IItemSlotTransfer)shop.Counter).TryPutItem(taken, 0))
                throw new Exception("The actual counter must accept the same item after withdrawal.");
        }
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(BarterReplacement.Visitor), next: true);
        if (!shop.Get<ShopVisitQueue>().TryCallNext()) throw new Exception("Barter customer did not arrive.");
        var active = shop.CurrentVisit.Get<ICounterBarter>();
        if (replaceGoods == (active is BarterReplacement.Offer))
            throw new Exception("Only the requested component should be replaced.");
        var unrelated = registration.ItemFactory.Create(BarterReplacement.Marker);
        if (!shop.Get<ShopCounterTrade>().PlaceCustomerProperty(unrelated) || shop.Get<ShopCounterTrade>().TryAcceptCounterBarter())
            throw new Exception("Ordinary custody was accepted as an unintroduced external offer.");
        for (int line = 0; shop.Get<DialogueSession>().IsActive; line++)
            if (line >= 8 || !shop.Get<DialogueSession>().Advance())
                throw new Exception("Could not complete barter introduction.");
        if (replaceGoods)
        {
            var goods = shop.CurrentVisit.Get<ICounterBarterGoods>();
            if (goods is not OrchardBarterGoods || goods.Items.Count != 2 || !goods.CanSettle ||
                !active.TryCycleOffer(1) || goods.Items.Count != 3 || !VisitTradeStock.Contains(shop.CurrentVisit, unrelated))
                throw new Exception("Built-in offer did not use the external holder to display and cycle the stock.");
            int draws = contributor.StockDraws;
            if (active.OfferCount != 3 || !active.TryCycleOffer(1) || goods.Items.Count != 1 ||
                goods.Items[0].CustomName != "external roll " + draws || !active.TryCycleOffer(-1))
                throw new Exception("Published stock choices and their saved configuration must reach real offers.");
            goods.Items[1].CustomName = "restored external stock";
            using var pending = GameRun.Restore(run.SaveData(), registration);
            using var restored = GameRun.Restore(pending.SaveData(), registration);
            if (contributor.StockDraws != draws) throw new Exception("Restoring the same visit rerolled barter stock.");
            var restoredRuntime = new ItemRuntimeContext(bus);
            restored.Mount(restoredRuntime);
            var restoredShop = restored.Shop;
            restoredShop.Mount(restoredRuntime);
            var restoredGoods = restoredShop.CurrentVisit.Get<ICounterBarterGoods>();
            var selected = restoredGoods.Items.ToArray();
            if (restoredGoods is not OrchardBarterGoods externalGoods || selected.Length != 3 ||
                selected[1].CustomName != "restored external stock" || !selected.All(restoredShop.FrontCounter.Contains))
                throw new Exception("Restored external holder must refer to the actual counter items.");
            var payment = registration.ItemFactory.Create(ResourceId.Parse("ps::item/processed_meat"));
            restoredShop.RestoreItem(payment, ShopArea.Counter);
            var restoredOffer = restoredShop.CurrentVisit.Get<ICounterBarter>();
            bool receiptSawCommit = false;
            restoredShop.Get<ShopCounterTrade>().SaleSettled += (_, _) => receiptSawCommit = restoredGoods.Settlement.Completed && !restoredOffer.Pending &&
                selected.All(restored.Player.HeldItems.Contains);
            bool? nested = null;
            externalGoods.BeforeRead = () => nested = restoredShop.Get<ShopCounterTrade>().TryAcceptCounterBarter();
            if (!restoredShop.Get<ShopCounterTrade>().TryAcceptCounterBarter(new[] { payment }) || nested != false ||
                !receiptSawCommit || !VisitTradeStock.Items(restoredShop.CurrentVisit).Any(item =>
                item.Definition.Id.Equals(BarterReplacement.Marker)))
                throw new Exception("Settlement did not use the external holder's exact items and completion state.");
            var originalHolder = (OrchardBarterGoods)goods;
            var reusable = originalHolder.Items[1];
            bool acquired = false;
            using var watch = run.Player.HeldItems.Observe(reusable, owned => acquired |= owned);
            var retained = originalHolder.TakeBack(reusable);
            if (!ReferenceEquals(retained, reusable) || retained.Lifecycle != ItemLifecycle.Alive ||
                retained.IsHeld() || VisitTradeStock.Contains(shop.CurrentVisit, retained) || shop.FrontCounter.Contains(retained) ||
                !originalHolder.TryShow(new[] { retained }) || !ReferenceEquals(originalHolder.Items.Single(), reusable) ||
                reusable.CustomName != "restored external stock" || !shop.FrontCounter.Contains(reusable) ||
                !VisitTradeStock.Contains(shop.CurrentVisit, reusable) || acquired)
                throw new Exception("An external holder must be able to withdraw and reoffer the same living instance without giving it to the player.");
            var departing = goods.Items.ToArray();
            int previousVersion = goods.Version;
            if (!shop.TryDismissCustomer() || goods.Version == previousVersion || goods.Items.Count != 0 ||
                departing.Any(item => item.Lifecycle != ItemLifecycle.Destroyed))
                throw new Exception("Actual visitor departure did not withdraw the pending external holder.");
            return;
        }
        var offer = (BarterReplacement.Offer)active;
        if (!offer.CanAccept || offer.Reward == null || !shop.FrontCounter.Contains(offer.Reward) ||
            !VisitTradeStock.Contains(shop.CurrentVisit, offer.Reward) || VisitTradeStock.Items(shop.CurrentVisit).Count() != 2)
            throw new Exception("The actual story introduction must call the external barter lifecycle exactly once.");
        int observed = 0;
        shop.Get<ShopCounterTrade>().DealAccepted += (_, _) =>
        {
            observed++;
            if (offer.Pending || !run.Player.HeldItems.Contains(offer.Reward) || !VisitTradeStock.Contains(shop.CurrentVisit, unrelated))
                throw new Exception("External offer completion and reward ownership must precede notifications.");
        };
        if (!offer.TryAccept() || observed != 1 || contributor.CollectCalls != 1 ||
            !shop.Storage.Contains(offer.Reward) || offer.TryAccept() || shop.Get<ShopCounterTrade>().TryAcceptCounterBarter())
            throw new Exception("The registered external offer must settle exactly its own goods, once.");
    }
}
