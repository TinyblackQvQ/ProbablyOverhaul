// TEMP-PARITY: REV13 security inspection dialogue and weekly cartel delivery rewards.
using System;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static partial class Rev13ReviewChecks
{
    private static ResourceId Id(string path) => ResourceId.Parse("ps::" + path);
    private static void Check(bool passed, string name)
    {
        if (!passed) throw new InvalidOperationException(name);
    }

    private static GameRun NewRun(ContentRegistration content, string scenario, string difficulty, bool skipIntro)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Check(setup.TrySelectScenario(Id("scenario/" + scenario)), scenario);
        setup.SelectDifficulty(Id("difficulty/" + difficulty));
        setup.TrySetSkipIntro(skipIntro);
        return GameRun.Create(setup.CreateRequest(), content);
    }

    internal static void Run(ContentRegistration content, ItemRuntimeContext runtime)
    {
        Rev13VisitorsAndTooltips.Run(content, runtime);
        Rev13BaseOpening.Check(content, runtime);
        CheckCatalogItems(content, runtime);
        CheckLou(content, runtime);
        CheckJacksonMachines(content, runtime);
        using (var run = NewRun(content, "apprentice", "normal", true))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            var card = content.ItemFactory.Create(Id("item/cmd_keycard"));
            var box = content.ItemFactory.Create(content.Items.Get(Id("item/eng_box")), crate =>
                Check(crate.Storage.TryPutItem(card, 0), "Put the restricted card inside before sealing the legal crate"));
            Check(box.Storage is ILockableStorage { IsLocked: true } && shop.Counter.PlaceInFirstSpace(box),
                "Inspect a locked crate containing the actual restricted item");
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            var inspector = new ShopVisit(Id("customer/securityInspector"));
            shop.Get<ShopVisitQueue>().Enqueue(inspector, next: true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext(), "Inspector arrived");
            for (int step = 0; step < 20 && shop.Get<DialogueSession>().IsActive; step++)
                if (shop.Get<DialogueSession>().Current.Choices.Count > 0) shop.Get<DialogueSession>().Choose(0);
                else shop.Get<DialogueSession>().Advance();
            Check((string)inspector.Data["result"] == "cleared" && card.Lifecycle == ItemLifecycle.Alive &&
                ReferenceEquals(box.Components.Contents.PhysicalChildren.Single(), card),
                "Inspector did not seize the concealed card or the legal crate");
        }

        using (var run = NewRun(content, "apprentice", "hard", true))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            // Isolate the difficulty tariff from day one's possible power outage on a skipped intro.
            run.Shop.GetMarket().Restore(null, run.Day, shop.Catalog);
            var power = shop.Catalog.Results.Get(BuiltInFlows.NightServices).Single(s => s.Id.Equals(Id("store_service/power")));
            var janitor = shop.Catalog.Results.Get(BuiltInFlows.NightServices).Single(s => s.Id.Equals(Id("store_service/janitorial")));
            Check(power.Cost.Value(shop) == 8 && janitor.Cost.Value(shop) == 6, "REV13 initial hard-mode fees");
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            CloseForDay(shop);
            Check(power.Cost.Value(shop) == 10 && janitor.Cost.Value(shop) == 3, "First closing statement uses recalculated rates");
        }

        CheckDumpingGround(content, runtime);
        CheckAlarmDuty(content, runtime);
        CheckOccasionalWholesale(content, runtime);
        CheckLiAndBailey(content, runtime);
        CheckOrdinaryVisitorShot(content, runtime);
        CheckCapturedVisitorShot(content, runtime);
        CheckShopSecurityOverrides(content, runtime);
        CheckMarketGuests(content, runtime);

        Chemical Chem(string name) => content.Chemicals.Get(Id("chemical/" + name));
        double RunCartelPurityDelivery(int extractPercent)
        {
            using var run = NewRun(content, "chemist", "normal", skipIntro: true);
            run.Player.Get<IPlayerWallet>().Add(10_000);
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            for (int d = 1; d < 8; d++)
            {
                shop.Get<ShopStorefront>().SetShutterOpen(true);
                CloseForDay(shop);
                shop.EndDay();
            }
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            for (int steps = 0; steps < 512 && shop.CurrentVisit?.Customer.Equals(Id("customer/cartelHandlerWeekly")) != true; steps++)
            {
                if (shop.CurrentVisit == null)
                {
                    if (!shop.Get<ShopVisitQueue>().TryCallNext()) break;
                }
                else if (!shop.TryDismissCustomer())
                {
                    var choices = shop.Get<DialogueSession>().Current?.Choices;
                    if (choices?.Count > 0) shop.Get<DialogueSession>().Choose(choices.Count - 1);
                    else shop.Get<DialogueSession>().Advance();
                }
            }
            for (int i = 0; i < 10; i++)
            {
                var dust = content.ItemFactory.Create(Id("item/dream_dust"));
                var product = dust.Get<IFinishedChemical>();
                int volume = checked((int)product.Composition.Volume);
                int active = volume * extractPercent / 100;
                product.SetBatch(new GameLiquid(content.Chemicals, components: new[]
                {
                    new ChemicalAmount(product.ActiveIngredient, active),
                    new ChemicalAmount(Chem("water"), volume - active)
                }));
                Check(shop.Counter.PlaceInFirstSpace(dust), "place cartel dream_dust " + i);
            }
            var rep = run.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Cartel);
            double before = rep.Amount;
            Check(shop.CurrentVisit?.Customer.Equals(Id("customer/cartelHandlerWeekly")) == true && shop.Get<DialogueSession>().IsActive,
                "welcome cartelHandlerWeekly");
            Check(shop.Get<DialogueSession>().Advance() && shop.Get<DialogueSession>().Advance() && shop.Get<DialogueSession>().Choose(0),
                "deliver 10 dream_dust to cartelHandlerWeekly");
            for (int step = 0; step < 100 && shop.Get<DialogueSession>().IsActive; step++)
                Check(shop.Get<DialogueSession>().Advance(), "Cartel accepted delivery and continued the assessment");
            Check(!shop.Get<DialogueSession>().IsActive, "Cartel assessment reached its end");
            return rep.Amount - before;
        }
        // PO retains the first ten points when the REV13 high-purity dialogue is reached.
        Check(RunCartelPurityDelivery(50) == 20 && RunCartelPurityDelivery(51) == 20 &&
            RunCartelPurityDelivery(54) == 21, "Weekly cartel standing retains the first ten points at the high-purity boundary");
    }

    private static void CheckOrdinaryVisitorShot(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content, "apprentice", "normal", true);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        run.Player.Get<ProbablyOverhaul.Story.StoryFlags>().Set(ProbablyOverhaul.Story.Content.ShopStoryContent.SidearmUnlocked, true);
        var visitor = new ShopVisit(Id("customer/pharmacist"));
        shop.Get<ShopVisitQueue>().Enqueue(visitor, next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visitor, "Ordinary pharmacist reached the counter");
        var security = shop.Get<CounterSecuritySession>();
        bool Act(CounterAction action) => security.TryAct(run.Player, visitor, action);
        Check(Act(CounterAction.Draw) && security.IsAiming && Act(CounterAction.Holster) && !security.IsAiming &&
            shop.CurrentVisit == null, "An ordinary visitor leaves when the player holsters");
        var flags = run.Player.Get<ProbablyOverhaul.Story.StoryFlags>();
        var presence = Id("story_flag/aug_presence").FullId;
        int beforeEscape = flags.Get(presence,15);
        visitor = new ShopVisit(Id("customer/aug_med"));
        shop.Get<ShopVisitQueue>().Enqueue(visitor,next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && Act(CounterAction.Draw) && Act(CounterAction.Holster) &&
            shop.CurrentVisit == null && flags.Get(presence,15) == beforeEscape + shop.Get<RunOpening>().Difficulty.AugEscapePresenceRise,
            "Holstering lets a live aug leave and applies its ordinary escape consequence once");
        visitor = new ShopVisit(Id("customer/pharmacist"));
        shop.Get<ShopVisitQueue>().Enqueue(visitor,next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visitor, "New ordinary visitor for the inspection");
        Check(Act(CounterAction.Draw) && Act(CounterAction.Shoot) && !security.IsAiming && !Act(CounterAction.Shoot),
            "Redrawing and shooting begins one officer inspection");
        foreach (var line in new[] { "arrival", "check", "pause", "pause", "no_aug", "innocent", "arrest", "sentence", "departure" })
        {
            var dialogue = shop.Get<DialogueSession>().Current;
            Check(dialogue?.Position == ProbablyOverhaul.Dialogue.DialogueSpeakerPosition.Security &&
                dialogue.Text.Key.EndsWith(":" + line, StringComparison.Ordinal), "Ordinary visitor inspection reached " + line);
            Check(shop.Get<DialogueSession>().Advance(), "Advanced the officer inspection at " + line);
        }
        Check(shop.CurrentVisit == null, "Finishing the ordinary visitor inspection clears the counter");
    }

    private static void CheckCapturedVisitorShot(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content, "apprentice", "normal", true);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        run.Player.Get<ProbablyOverhaul.Story.StoryFlags>().Set(ProbablyOverhaul.Story.Content.ShopStoryContent.SidearmUnlocked, true);
        var visitor = new ShopVisit(Id("customer/wanted6"));
        shop.Get<ShopVisitQueue>().Enqueue(visitor, next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && visitor == shop.CurrentVisit, "Li arrived");
        long before = run.Player.Get<IPlayerWallet>().Balance;
        int bounty = visitor.Get<IWantedCustomer>().Bounty;
        Check(shop.Get<CounterSecuritySession>().TryAct(run.Player, visitor, CounterAction.Draw) &&
            shop.Get<CounterSecuritySession>().TryAct(run.Player, visitor, CounterAction.Shoot) &&
            shop.Get<DialogueSession>().Current.Position == ProbablyOverhaul.Dialogue.DialogueSpeakerPosition.Security &&
            shop.Get<DialogueSession>().Current.Text.Key.EndsWith(":arrival", StringComparison.Ordinal) && !shop.Get<CounterSecuritySession>().IsAiming, "Officers arrived at the shot");
        for (int i = 0; i < 3; i++) Check(shop.Get<DialogueSession>().Advance(), "Reached the end of the officers' examination");
        Check(run.Player.Get<IPlayerWallet>().Balance == before && !shop.TryDismissCustomer(), "The pending capture cannot pay early or be dismissed");
        using var restored = GameRun.Restore(run.SaveData(), content);
        restored.Mount(runtime);
        var resumed = restored.Shop;
        resumed.Mount(runtime);
        Check(resumed.Get<DialogueSession>().Current.Text.Key.EndsWith(":pause", StringComparison.Ordinal), "Restored the officers' last pause");
        for (int i = 1; i <= 4; i++)
            Check(resumed.Get<DialogueSession>().Advance() && resumed.Get<DialogueSession>().Current.Text.Key.EndsWith(":shot_" + i, StringComparison.Ordinal),
                "Li's authored response follows the examination");
        Check(restored.Player.Get<IPlayerWallet>().Balance == before && resumed.Get<DialogueSession>().Advance() && resumed.CurrentVisit == null &&
            restored.Player.Get<IPlayerWallet>().Balance == before + bounty && !resumed.Get<DialogueSession>().Advance(), "Li's bounty settled once on the final response");
    }

    private sealed class OfficerDialogue : ICounterShotDialogue
    {
        public int Entered, CommonVerdicts;
        public IConversation OpenArrival(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string cursor) =>
            new Conversation("door", line => new DialogueLine("SEC", line, line == "door" ? "examine" : null) { Enter = () => Entered++ });
        public IConversation OpenShot(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string cursor)
        { CommonVerdicts++; return null; }
    }

    private sealed class RecordingRules : ICounterSecurityRules
    {
        public int Evaluations, Settlements;
        public CounterReportEvidence EvaluateEvidence(ShopSession shop, ShopVisit visit)
        { Evaluations++; return new CounterReportEvidence(true, 60, 2); }
        public void Settle(CounterInteraction interaction) => Settlements++;
    }

    private static void CheckShopSecurityOverrides(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content, "apprentice", "normal", true);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        run.Player.Get<ProbablyOverhaul.Story.StoryFlags>().Set(ProbablyOverhaul.Story.Content.ShopStoryContent.SidearmUnlocked, true);
        var officer = new OfficerDialogue();
        var storeRules = new RecordingRules();
        shop.Set<ICounterShotDialogue>(officer);
        shop.Set<ICounterSecurityRules>(storeRules);
        var customer = new ShopVisit(Id("customer/pharmacist"));
        shop.Get<ShopVisitQueue>().Enqueue(customer, next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == customer, "Called the ordinary counter customer");
        var action = new CounterInteraction(shop, customer, CounterAction.Report);
        Check(action.Evidence.Reward == 60 && action.Evidence.Illegal && storeRules.Evaluations == 1, "Store rule evaluates evidence once");
        Check(shop.Get<CounterSecuritySession>().TryAct(run.Player, customer, CounterAction.Draw) &&
            shop.Get<CounterSecuritySession>().TryAct(run.Player, customer, CounterAction.Shoot) &&
            shop.Get<DialogueSession>().Advance() && shop.Get<DialogueSession>().Current.Text.Key == "examine" && officer.Entered == 2,
            "Store officer conversation used its own line keys");

        using var restored = GameRun.Restore(run.SaveData(), content);
        var resumed = restored.Shop;
        resumed.Set<ICounterShotDialogue>(officer);
        resumed.Set<ICounterSecurityRules>(storeRules);
        restored.Mount(runtime);
        resumed.Mount(runtime);
        var localRules = new RecordingRules();
        var current = resumed.CurrentVisit;
        current.Set<ICounterSecurityRules>(localRules);
        Check(resumed.Get<DialogueSession>().Current.Text.Key == "examine" && officer.Entered == 2 &&
            new CounterInteraction(resumed, current, CounterAction.Report).Evidence.Illegal && localRules.Evaluations == 1,
            "Officer resumes the named line without replaying entry and the visitor can override store evidence");
        Check(resumed.Get<DialogueSession>().Advance() && resumed.CurrentVisit == null && officer.CommonVerdicts == 1 &&
            localRules.Settlements == 1 && storeRules.Settlements == 0, "Visitor rule settles once after the store verdict");
    }

    private static void CheckMarketGuests(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content, "apprentice", "normal", false);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        var shortage = shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).Single(d => d.Id.Equals(Id("market_event/medicalSuppliesShortage")));
        Check(run.Shop.GetMarket().Schedule(shortage, run.Day), "Scheduled medical shortage for the opening");
        bool sawBothOrigins = false;
        using var observe = shop.Events.GetEvent<GenerateShopCustomers>().Subscribe(queue =>
        {
            var visitors = queue.PendingVisits.ToArray();
            sawBothOrigins = visitors.Any(v => v.Customer.Equals(Id("customer/pharmacist")) && v.Attraction?.Equals(shortage.Id) == true) &&
                visitors.Any(v => v.Customer.Equals(Id("customer/medical_shortage_client")) && !v.Attraction.HasValue);
        });
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(sawBothOrigins, "Medical event recruits a pharmacist while price changes independently attract a buyer");

        using var pill = content.ItemFactory.Create(Id("item/caffeine_pill"));
        using var tool = content.ItemFactory.Create(Id("item/water_test_strip"));
        var product = pill.Get<IFinishedChemical>();
        int volume = checked((int)product.Composition.Volume);
        var water = content.Chemicals.Get(Id("chemical/water"));
        foreach (var name in new[] { "desperateAddict", "wornOutSpacer", "upperLevelHedonist" })
        {
            var visit = new ShopVisit(Id("customer/" + name));
            shop.Get<ShopVisitQueue>().Enqueue(visit);
            var trade = visit.Get<ITradeAbility>();
            foreach (int purity in new[] { 30, 45, 60 })
            {
                int active = volume * purity / 100;
                product.SetBatch(new GameLiquid(content.Chemicals, components: new[] {
                    new ChemicalAmount(product.ActiveIngredient, active), new ChemicalAmount(water, volume - active) }));
                Check(trade.Bid(run.Player, pill, null).HasValue == (purity >= (name == "desperateAddict" ? 45 : 60)),
                    name + " grades a finished non-substance pill at " + purity + "%");
            }
            Check(!trade.Bid(run.Player, tool, null).HasValue, name + " rejects an unrelated item");
        }

        using var player = Player.CreateNew(content);
        using var standalone = new ShopSession(player, content.ItemFactory);
        int tier = 0;
        foreach (int expected in new[] { 50, 40, 35 })
        {
            using var permit = content.ItemFactory.Create(Id("item/permit_gun_" + ++tier));
            Check(permit.Get<IDisplayVisitor>().Chance(standalone) == expected, "Standalone display uses the base rate for tier " + tier);
        }
    }

    private static void CheckOccasionalWholesale(ContentRegistration content, ItemRuntimeContext runtime)
    {
        foreach (var (visitor, discount) in new[] { ("peatMinorClient",25), ("conspiracyMinor",33), ("wanted6",50) })
        {
            using var run = NewRun(content, "apprentice", "normal", true);
            var shop = run.Shop;
            run.Mount(runtime); shop.Mount(runtime);
            run.Player.Get<IPlayerWallet>().SetBalance(10_000);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            var guest = new ShopVisit(Id("customer/" + visitor));
            shop.Get<ShopVisitQueue>().Enqueue(guest, next: true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == guest, visitor + " arrived");
            while (shop.Get<DialogueSession>().IsActive) Check(shop.Get<DialogueSession>().Advance(), visitor + " opens trading");
            var stock = VisitTradeStock.Items(shop.CurrentVisit).ToArray();
            long total = 0;
            foreach (var item in stock)
            {
                Check(shop.Get<ShopCounterTrade>().TryGetCustomerAsk(item, out var ask) && ask.HasValue, "Expected an offered item");
                total += ask.Value;
            }
            var quote = shop.Get<ShopCounterTrade>().QuoteWholesale();
            long expected = total - total * discount / 100;
            long before = run.Player.Get<IPlayerWallet>().Balance;
            Check(stock.Length > 0 && quote?.DiscountPercent == discount && quote.Price == expected &&
                shop.Get<ShopCounterTrade>().TryBuyWholesale(quote) && run.Player.Get<IPlayerWallet>().Balance == before - expected &&
                stock.All(item => !VisitTradeStock.Contains(shop.CurrentVisit, item)), visitor + " paid the discounted lot and conveyed every item");
            Console.WriteLine($"{visitor}: {stock.Length} items, total {total}, {discount}% discount, paid {before - run.Player.Get<IPlayerWallet>().Balance}.");
        }
    }

    private static void CheckDumpingGround(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content, "apprentice", "normal", true);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        CloseForDay(shop);
        run.SetDay(9);
        run.Shop.GetMarket().Restore(null, run.Day, shop.Catalog);
        var flags = run.Player.Get<ProbablyOverhaul.Story.StoryFlags>();
        flags.Set("character_calendar.serpico", 1);
        flags.Set("serpico.letterDelivered", true);
        flags.Set("serpico.foodKcal", 1750);
        int notices = 0;
        shop.Feedback += (_, _, _) => notices++;
        Check(shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dumping_ground")), "Travel to the dump during the food delivery window");
        IGameItem Make(string id) => content.ItemFactory.Create(Id("item/" + id));
        Check(shop.Get<ShopTravel>().DropOnOutingGround(Make("nuclear_waste")) && shop.Get<ShopTravel>().DropOnOutingGround(Make("industrial_fish_feed")),
            "Leave one waste barrel and inedible caloric feed on the ground");
        runtime.AdvanceFrame();
        Check(notices == 0, "Animal feed does not satisfy Serpico's request");

        var box = content.ItemFactory.Create(content.Items.Get(Id("item/eng_box")), crate =>
        {
            Check(crate.Storage.TryPutItem(Make("nuclear_waste"), 0), "Pack another barrel into the crate");
            Check(crate.Storage.TryPutItem(Make("li_eat_snackbar"), 3), "Pack a 250 kcal snack alongside it");
        });
        Check(box.Storage is ILockableStorage { IsLocked: true } && shop.Get<ShopTravel>().DropOnOutingGround(box), "Leave the sealed crate behind");
        runtime.AdvanceFrame();
        Check(notices == 1 && flags.Get<int>("serpico.foodKcal") == 1750, "Enough-food notice comes once before the delivery is credited");
        Check(shop.Get<ShopTravel>().DropOnOutingGround(Make("water_test_strip")), "Change the ground after receiving the notice");
        runtime.AdvanceFrame();
        Check(notices == 1 && shop.Get<ShopTravel>().TryReturnFromOutside(true), "Leave the dumping ground after the notice");
        Check(flags.Get<int>("georgio.nuclearWasteDumped") == 1 && flags.Get<int>("serpico.foodKcal") == 2000,
            "Georgio counts loose barrels and Serpico counts human food including sealed contents");
    }

    private static void CheckAlarmDuty(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content, "apprentice", "normal", true);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        run.Player.Get<IPlayerWallet>().Add(2_000);
        var insurance = Id("store_service/insurance");
        shop.Get<ShopServiceAccess>().IntroduceService(insurance);
        (IGameItem Alarm, IItemPower Battery) InstallAlarm()
        {
            var alarm = content.ItemFactory.Create(Id("item/security_alarm"));
            var battery = content.ItemFactory.Create(Id("item/energy_credit"));
            Check(shop.Storage.PlaceInFirstSpace(alarm), "Place the alarm in store inventory");
            Check(alarm.Storage.TryPutItem(battery, 0), "Insert the alarm battery");
            return (alarm, battery.Get<IItemPower>());
        }
        void FitTransmitter(IGameItem alarm)
        {
            var transmitter = content.ItemFactory.Create(Id("item/alarm_module_transmitter"));
            Check(alarm.Storage.TryPutItem(transmitter, alarm.Storage.FindInput(transmitter)), "Install the faction transmitter");
        }
        var first = InstallAlarm();
        var second = InstallAlarm();
        void PrepareNight()
        {
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            CloseForDay(shop);
        }
        int Charge() => first.Battery.Available + second.Battery.Available;

        PrepareNight();
        int initial = Charge();
        shop.EndDay();
        Check(Charge() == initial, "Ordinary alarms conserve power during burglary grace");

        FitTransmitter(first.Alarm);
        FitTransmitter(second.Alarm);
        var faction = run.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Security);
        foreach (bool protectedByCartel in new[] { false, true })
        {
            PrepareNight();
            run.Player.Get<PlayerProperties>().Set(ShopPlayerProperties.CartelAccess, protectedByCartel);
            if (protectedByCartel) shop.Get<ShopServiceAccess>().SetServiceUnlocked(insurance, false);
            int charge = Charge();
            int draw = first.Alarm.Get<IMachinePowerDraw>().PowerDraw;
            double before = faction.Amount;
            shop.EndDay();
            Check(draw > 0 && Charge() == charge - draw && faction.Amount == before + 1,
                "One transmitter draws its configured charge and sends one signal even when burglary cover is unnecessary");
            if (protectedByCartel)
            {
                var protection = content.Texts.Bind(Id("store_service/cartel_protection"), "protected").Value;
                Check(shop.Get<ShopNightServices>().NightReportLines().Count(line => line == protection) == 1,
                    "Cartel protection appears once in the overnight report");
            }
        }
    }

    private static void CloseForDay(ShopSession shop)
    {
        for (int step = 0; step < 512 && !shop.Get<ShopStorefront>().CanCloseShutter; step++)
        {
            if (shop.CurrentVisit == null) Check(shop.Get<ShopVisitQueue>().TryCallNext(), "Expected the pending visitor before closing");
            else if (!shop.TryDismissCustomer())
            {
                var choices = shop.Get<DialogueSession>().Current?.Choices;
                bool progressed = choices?.Count > 0 ? shop.Get<DialogueSession>().Choose(choices.Count - 1) : shop.Get<DialogueSession>().Advance();
                Check(progressed, "Closing visit must progress");
            }
        }
        shop.Get<ShopStorefront>().SetShutterOpen(false);
        Check(shop.Get<ShopStorefront>().ClosedForDay, "Shutter closed for the night");
    }
}
