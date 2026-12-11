using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
// TEMP-PARITY: StoreClientListWanted, StoreClientData and the normal trading tablet.
using System;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;

internal static partial class Rev13ReviewChecks
{
    private static void CheckLiAndBailey(ContentRegistration content, ItemRuntimeContext runtime)
    {
        void Mount(GameRun run)
        {
            run.Mount(runtime);
            run.Shop.Mount(runtime);
        }
        void InjectFirstVisit(ShopSession shop, string id)
        {
            var first = new ShopVisit(Id("customer/" + id));
            shop.Get<ShopVisitQueue>().Enqueue(first, next: true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == first, id + " initial encounter");
        }
        void Say(ShopSession shop, string line)
        {
            Check(shop.Get<DialogueSession>().Current?.Text.Key.EndsWith(":" + line, StringComparison.Ordinal) == true, "Expected line " + line);
            Check(shop.Get<DialogueSession>().Advance(), "Advance " + line);
        }
        void Dismiss(ShopSession shop)
        {
            for (int i = 0; shop.CurrentVisit != null && i < 60; i++)
                if (!shop.TryDismissCustomer())
                {
                    var choices = shop.Get<DialogueSession>().Current?.Choices;
                    Check(choices?.Count > 0 ? shop.Get<DialogueSession>().Choose(choices.Count - 1) : shop.Get<DialogueSession>().Advance(), "Conclude visit");
                }
            Check(shop.CurrentVisit == null, "Returned to idle counter");
        }
        void OpenOn(GameRun run, int day, string target, bool expected = true)
        {
            var shop = run.Shop;
            CloseForDay(shop);
            shop.EndDay();
            run.SetDay(day);
            if (shop.GetLease().Due(day)) Check(shop.GetLease().TryPay(run.Player, day), "Settle rent before checking visitors");
            var customer = Id("customer/" + target);
            int count = 0;
            using var observation = shop.Events.GetEvent<GenerateShopCustomers>().Subscribe(q => count = q.PendingVisits.Count(v => v.Customer.Equals(customer)));
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(count == (expected ? 1 : 0), target + " scheduled occurrences on day " + day + " = " + count);
            if (!expected) return;
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Equals(customer)) return;
                Dismiss(shop);
            }
            throw new InvalidOperationException("Could not call " + target);
        }
        void Donate(ShopSession shop, params string[] supplies)
        {
            foreach (string id in supplies)
                Check(shop.Counter.PlaceInFirstSpace(content.ItemFactory.Create(Id("item/" + id))), "Place donation " + id);
            var quote = new ShopTabletQuote(shop, false);
            long credits = shop.Player.Get<IPlayerWallet>().Balance;
            int evidence = shop.Get<ShopInvestigation>().Evidence;
            Check(quote.Donation && quote.DonationCredit > 0 && quote.Total == 0 && quote.Sales.Count == supplies.Length, "Only eligible boxes contribute to the donation");
            Check(quote.Exchange(false) && shop.Player.Get<IPlayerWallet>().Balance == credits && shop.Get<ShopInvestigation>().Evidence == evidence, "Complete donation without payment or sale evidence");
        }
        void CheckGifts(ShopSession shop)
        {
            var gifts = shop.FrontCounter.Placed.Select(p => p.Item).ToArray();
            var note = gifts.Single(i => i.Definition.Id.Equals(Id("item/handnote")));
            var document = note.Get<ReadableDocument>();
            var (body, signature) = document.ReadText(note);
            Check(note.UnitValue == 400 && !VisitTradeStock.Contains(shop.CurrentVisit, note) && body.Split('\n').Length == 11 &&
                !string.IsNullOrEmpty(signature) && !string.IsNullOrEmpty(document.ReadTitle(note)) && document.ReadTitle(note) != note.CustomName,
                "The owned formula note has its own heading, five sections, appendix and signature");
            var injectors = gifts.Where(i => i.Definition.Id.Equals(Id("item/pink_alt_injector"))).ToArray();
            Check(injectors.Length == 2 && injectors.All(i => !VisitTradeStock.Contains(shop.CurrentVisit, i) && i.Get<IFinishedChemical>() is var p &&
                p.Composition.Volume == 4000 && p.Composition.GetAmount(p.ActiveIngredient) is >= 3960 and < 4000), "Two owned high-purity rewards");
        }

        using var run = NewRun(content, "apprentice", "normal", true);
        Mount(run);
        var shop = run.Shop;
        run.Player.Get<IPlayerWallet>().SetBalance(10_000);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        InjectFirstVisit(shop, "wanted6");
        Check(!shop.TryDismissCustomer(), "First farewell interrupts dismissal");
        Say(shop, "thanks");
        OpenOn(run, 3, "wanted6_supply", false);
        OpenOn(run, 4, "wanted6_supply");
        Check(!shop.TryDismissCustomer(), "Leaving without supplies opens the retry dialogue");
        Say(shop, "none");
        OpenOn(run, 11, "wanted6_supply");
        foreach (int n in new[] { 1, 3, 4, 2, 5, 6 }) Say(shop, "line_" + n);

        using var partial = GameRun.Restore(run.SaveData(), content);
        Mount(partial);
        Donate(partial.Shop, "restricted_chemical");
        Dismiss(partial.Shop);
        OpenOn(partial, 20, "wanted6_finale", false);
        OpenOn(partial, 21, "wanted6_finale");

        Check(shop.Counter.PlaceInFirstSpace(content.ItemFactory.Create(Id("item/water_test_strip"))), "Place an unrelated item beside the supplies");
        Donate(shop, "common_chemical", "restricted_chemical", "restricted_chemical");
        Say(shop, "enough");
        using var saved = GameRun.Restore(run.SaveData(), content);
        Mount(saved);
        Say(saved.Shop, "leave");
        OpenOn(saved, 13, "wanted6_finale");
        foreach (int n in new[] { 1, 2, 3 }) Say(saved.Shop, "line_" + n);
        CheckGifts(saved.Shop);
        using var lastLine = GameRun.Restore(saved.SaveData(), content);
        Mount(lastLine);
        CheckGifts(lastLine.Shop);
        Say(lastLine.Shop, "line_4");
        Check(lastLine.Shop.CurrentVisit == null, "Final line dismisses Li");
        CheckGifts(lastLine.Shop);

        using var bailey = NewRun(content, "apprentice", "normal", true);
        bailey.SetDay(51);
        Mount(bailey);
        var market = bailey.Shop;
        bailey.Player.Get<IPlayerWallet>().SetBalance(10_000);
        Check(market.GetLease().TryPay(bailey.Player, 51), "Settle rent before Bailey arrives");
        market.Get<ShopStorefront>().SetShutterOpen(true);
        InjectFirstVisit(market, "wanted1");
        Dismiss(market);
        OpenOn(bailey, 64, "wanted1_return", false);
        OpenOn(bailey, 65, "wanted1_return");
        foreach (int n in new[] { 1, 2, 3 }) Say(market, "line_" + n);
        var stock = VisitTradeStock.Items(market.CurrentVisit).ToArray();
        int Count(string key) => stock.Count(i => i.Definition.Id.Equals(Id("item/" + key)));
        Check(stock.Single(i => i.Definition.Id.Equals(Id("item/glock_receiver"))).Get<IEquipmentGrade>().Grade == EquipmentGrade.Fair &&
            Count("stun_baton") == 1 && Count("sec_keycard") == 1 && Count("sec_box") + Count("evidence_box") == 1 &&
            Count("stun_gun") == 1 && Count("heavy_pistol_ammo") is >= 3 and <= 6 &&
            market.Get<ShopCounterTrade>().QuoteWholesale()?.DiscountPercent == 33, "Day 65 Bailey stock and wholesale terms");
        Check(market.Get<CounterSecuritySession>().TryAct(bailey.Player, market.CurrentVisit, CounterAction.Report), "Report returning Bailey");
        for (int n = 0; market.CurrentVisit != null && n < 100; n++) Check(market.Get<DialogueSession>().Advance(), "Complete Bailey arrest");
        Check(market.CurrentVisit == null, "Arrest settled");
        OpenOn(bailey, 79, "wanted1_return", false);
        Console.WriteLine("Li donation, retry, finale, snapshot gifts and Bailey fortnightly stock/capture passed.");
    }
}
