using ProbablyOverhaul.Dialogue;
// TEMP-PARITY: REV13 stock visitor dates, merchandise and English presentation.
using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

internal static class Rev13VisitorsAndTooltips
{
    private sealed class InfoCollector : IItemInfoWriter
    {
        public readonly List<ItemInfoEntry> Rows = new();
        public void Add(ItemInfoEntry entry) => Rows.Add(entry);
    }

    internal static void Run(ContentRegistration reg, ItemRuntimeContext runtime)
    {
        List<ItemInfoEntry> ReadEntries(IGameItem item, ItemInfoView view = ItemInfoView.Details)
        {
            var collector = new InfoCollector();
            ItemInformation.Write(item, view, collector);
            return collector.Rows;
        }

        // 1. MoistureFarm shared air desc, Blender content loss & action label, CurrentConverter connected draw, FishStock info
        using (var farm = reg.ItemFactory.Create(StockItem.Item("moisture_farm")))
        {
            if (string.IsNullOrEmpty(farm.Description) || !farm.Description.Contains("decreases the output", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("MoistureFarm description missing shared_air_desc: " + farm.Description);
        }

        using (var blender = reg.ItemFactory.Create(StockItem.Item("blender")))
        {
            var modAccess = blender.Get<IWorkstationAccess>();
            var loss0 = ReadEntries(blender);
            if (!loss0.Any(e => e.Text.Contains("35%")))
                throw new InvalidOperationException("Blender missing 35% content loss tooltip.");
            using var m1 = reg.ItemFactory.Create(StockItem.Item("chem_module"));
            if (!modAccess.TryPutItem(m1, 17))
                throw new InvalidOperationException("Failed to place chem_module into blender module slot 17.");
            if (!ReadEntries(blender).Any(e => e.Text.Contains("20%")))
                throw new InvalidOperationException("Blender did not update content loss to 20% after 1 module.");
            var actions = (IItemPanelCommands)blender.Get<IBlender>();
            if (string.IsNullOrEmpty(actions.Label(0)))
                throw new InvalidOperationException("Blender start action label missing.");
        }

        using (var converter = reg.ItemFactory.Create(StockItem.Item("current_converter")))
        using (var furnace = reg.ItemFactory.Create(StockItem.Item("furnace")))
        {
            var slot = furnace.Get<IWorkstationAccess>();
            if (!slot.TryPutItem(converter, 0))
                throw new InvalidOperationException("Failed to socket CurrentConverter into furnace.");
            if (!ReadEntries(converter).Any(e => e.Text.Contains("Connected") || e.Text.Contains("Electric Furnace")))
                throw new InvalidOperationException("CurrentConverter connected nightly cost tooltip missing.");
        }

        using (var roe = reg.ItemFactory.Create(StockItem.Item("tilapia_roe")))
        using (var fry = reg.ItemFactory.Create(StockItem.Item("tilapia_fry")))
        using (var fish = reg.ItemFactory.Create(StockItem.Item("electric_eel")))
        using (var sturgeon = reg.ItemFactory.Create(StockItem.Item("sturgeon")))
        {
            roe.Get<FishStock>().State.Fertilized = true;
            var roeEntries = ReadEntries(roe);
            if (!roeEntries.Any(e => e.Text.Contains("Fertilized")) ||
                roeEntries.Any(e => e.Text.Contains("Suffocating")) ||
                !roeEntries.Any(e => e.Text.Contains("Health:")))
                throw new InvalidOperationException("Roe FishStock tooltip verification failed.");

            var fryEntries = ReadEntries(fry);
            if (!fryEntries.Any(e => e.Text.Contains("Suffocating")) ||
                fryEntries.Any(e => e.Text.Contains("Raise only")))
                throw new InvalidOperationException("Fry FishStock tooltip verification failed (H6).");

            var eelStock = fish.Get<FishStock>();
            eelStock.State.Age = eelStock.Species.Days[2]; // Stage 2 juvenile eel outputs 1 kJ/night
            var eelEntries = ReadEntries(fish);
            if (!eelEntries.Any(e => e.Text.Contains("Age:")) ||
                !eelEntries.Any(e => e.Text.Contains("Power 1 kJ")) ||
                !eelEntries.Any(e => e.Text.Contains("Suffocating")))
                throw new InvalidOperationException("Juvenile electric_eel tooltip verification failed (H6).");

            var stStock = sturgeon.Get<FishStock>();
            stStock.State.Age = stStock.Species.Days[4]; // adult
            stStock.State.Health = stStock.Species.MaxHealth * 0.5f;
            var injuredSturgeon = ReadEntries(sturgeon);
            if (!injuredSturgeon.Any(e => e.Text.Contains("Recovering")) ||
                !injuredSturgeon.Any(e => e.Text.Contains("paused until healed")))
                throw new InvalidOperationException("Injured adult sturgeon tooltip missing Recovering/paused state (H6).");
            stStock.State.EggGrams = stStock.Species.Weights[4];
            var gravidSturgeon = ReadEntries(sturgeon);
            if (!gravidSturgeon.Any(e => e.Text.Contains("Gravid")) ||
                !gravidSturgeon.Any(e => e.Text.Contains("full")))
                throw new InvalidOperationException("Gravid sturgeon tooltip must show Gravid and EggsFull before paused (H6).");

            stStock.State.Dead = true;
            stStock.State.CarcassKcal = 120;
            var deadEntries = ReadEntries(sturgeon);
            if (!deadEntries.Any(e => e.Text.Contains("Dead")) ||
                !deadEntries.Any(e => e.Text.Contains("Age:")) ||
                !deadEntries.Any(e => e.Text.Contains("120")))
                throw new InvalidOperationException("Carcass FishStock tooltip verification failed.");
        }

        // 2. Water luxury refusal (dialogue_no_luxury), PortablePurifier failure feedback, Sentinel Scalper, Ret. Water Merchant, Foodie, CaseEnjoyer, Nellis, Hitman, PoisonBuyer
        var setup = new NewGameSetup(reg.NewGame, reg.Perks, false);
        if (!setup.TrySelectScenario(ResourceId.Parse("ps::scenario/water_merchant")))
            throw new InvalidOperationException("Failed to select water_merchant scenario.");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/hard"));
        if (!setup.TryTogglePerk(ResourceId.Parse("ps::perk/sentinel")))
            throw new InvalidOperationException("Failed to toggle sentinel perk.");
        using var run = GameRun.Create(setup.CreateRequest(), reg);
        var shop = run.Shop;
        run.Mount(runtime);
        shop.Mount(runtime);
        try
        {
            shop.Get<ShopStorefront>().SetShutterOpen(true);

            // Water luxury refusal: thirstySpacer vs waterStockpiler vs cluelessTouristBuyer
            using var luxuryWater = reg.ItemFactory.Create(StockItem.Item("bottled_water_premium"));
            if (!shop.Counter.PlaceInFirstSpace(luxuryWater))
                throw new InvalidOperationException("Place premium water failed.");

            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(OpeningSchedule.Customer("thirstySpacer")), next: true);
            shop.Get<ShopVisitQueue>().TryCallNext();
            while (shop.Get<DialogueSession>().IsActive) shop.Get<DialogueSession>().Advance();
            if (shop.Get<ShopCounterTrade>().TryQuoteTrade(luxuryWater, out _, out _, true))
                throw new InvalidOperationException("Lower-level water buyer must refuse luxury_item.");
            shop.ActiveTrade.UpdateItem(shop.Player, luxuryWater);
            if (!shop.Get<DialogueSession>().IsActive || shop.Get<DialogueSession>().Current.Text.Key != "dialogue_no_luxury" || !shop.Get<DialogueSession>().Current.AllowsTrade)
                throw new InvalidOperationException("Expected dialogue_no_luxury with AllowsTrade=true on counter luxury item.");
            shop.Get<DialogueSession>().Close();
            shop.TryDismissCustomer();

            foreach (var allowedWaterGuest in new[] { "waterStockpiler", "cluelessTouristBuyer" })
            {
                shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(OpeningSchedule.Customer(allowedWaterGuest)), next: true);
                shop.Get<ShopVisitQueue>().TryCallNext();
                while (shop.Get<DialogueSession>().IsActive) shop.Get<DialogueSession>().Advance();
                shop.ActiveTrade.UpdateItem(shop.Player, luxuryWater);
                if (shop.Get<DialogueSession>().IsActive && shop.Get<DialogueSession>().Current.Text.Key == "dialogue_no_luxury")
                    throw new InvalidOperationException(allowedWaterGuest + " should not trigger dialogue_no_luxury.");
                if (!shop.Get<ShopCounterTrade>().TryQuoteTrade(luxuryWater, out _, out _, true))
                    throw new InvalidOperationException(allowedWaterGuest + " must accept luxury water.");
                shop.TryDismissCustomer();
            }

            // poisonBuyer
            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(OpeningSchedule.Customer("poisonBuyer")), next: true);
            shop.Get<ShopVisitQueue>().TryCallNext();
            while (shop.Get<DialogueSession>().IsActive) shop.Get<DialogueSession>().Advance();
            using var poison = reg.ItemFactory.Create(StockItem.Item("zyanide_pill"));
            using var reagent = reg.ItemFactory.Create(StockItem.Item("common_chemical"));
            if (!shop.Counter.PlaceInFirstSpace(poison) || !shop.Counter.PlaceInFirstSpace(reagent) ||
                !shop.Get<ShopCounterTrade>().TryQuoteTrade(poison, out _, out _, true) || !shop.Get<ShopCounterTrade>().TryQuoteTrade(reagent, out _, out _, true) ||
                shop.Get<ShopCounterTrade>().TryQuoteTrade(luxuryWater, out _, out _, true))
                throw new InvalidOperationException("poisonBuyer interest checks failed.");
            shop.TryDismissCustomer();
            foreach (var p in shop.Counter.Placed.ToArray()) p.Item.Destroy();
            shop.Player.Get<IPlayerWallet>().Add(50000);

            void FinishDialogue()
            {
                for (int step = 0; step < 64 && shop.Get<DialogueSession>().IsActive; step++)
                {
                    if (shop.Get<DialogueSession>().Advance()) continue;
                    var current = shop.Get<DialogueSession>().Current;
                    if (current?.Choices.Count > 0)
                    {
                        bool picked = false;
                        for (int c = 0; c < current.Choices.Count; c++)
                            if (shop.Get<DialogueSession>().Choose(c)) { picked = true; break; }
                        if (!picked) { shop.Get<DialogueSession>().Close(); break; }
                    }
                    else { shop.Get<DialogueSession>().Close(); break; }
                }
            }

            // Helper to advance shop day cleanly
            void AdvanceToDay(int targetDay)
            {
                while (shop.Day < targetDay)
                {
                    shop.Player.Get<PlayerProperties>().Set(ShopPlayerProperties.DaysSinceInjection, 0);
                    int guard = 0;
                    while (shop.Get<ShopVisitQueue>().TryCallNext() && guard++ < 64)
                    {
                        FinishDialogue();
                        shop.TryDismissCustomer();
                    }
                    if (shop.CurrentVisit != null)
                    {
                        FinishDialogue();
                        if (shop.CurrentVisit != null && !shop.TryDismissCustomer())
                            throw new InvalidOperationException($"Customer {shop.CurrentVisit?.Customer.Id} could not be dismissed on day {shop.Day} (conv={shop.Get<DialogueSession>().IsActive}, allowsDismiss={shop.Get<DialogueSession>().AllowsDismiss}, hasMerchants={shop.Get<ShopTravel>().HasMerchantCounters}).");
                    }
                    shop.Get<ShopStorefront>().SetShutterOpen(false);
                    shop.SetConsoleDay(shop.Day + 1);
                    shop.Get<ShopStorefront>().SetShutterOpen(true);
                }
            }

            // Day 2: CaseEnjoyer trigger (requires >= 2 access_card / supply_crate)
            using var c1 = reg.ItemFactory.Create(StockItem.Item("sec_keycard"));
            using var c2 = reg.ItemFactory.Create(StockItem.Item("eng_keycard"));
            shop.Storage.PlaceInFirstSpace(c1);
            shop.Storage.PlaceInFirstSpace(c2);
            AdvanceToDay(2);
            bool sawCaseEnjoyer = false;
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "caseEnjoyer") sawCaseEnjoyer = true;
                FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawCaseEnjoyer) throw new InvalidOperationException("caseEnjoyer did not appear on Day 2 with 2 keycards.");

            // Day 3: retired_water_merchant (3 % 7 == 3, water_merchant start)
            AdvanceToDay(3);
            foreach (var clutter in shop.FrontCounter.Placed.ToArray()) clutter.Item.Destroy();
            bool sawRetiredWater = false;
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "retired_water_merchant")
                {
                    sawRetiredWater = true;
                    FinishDialogue();
                    if (!shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "water_purifier") ||
                        !shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "moisture_farm"))
                        throw new InvalidOperationException($"retired_water_merchant missing purifiers/moisture farm. Placed=[{string.Join(",", shop.FrontCounter.Placed.Select(p => p.Item.Definition.Id.Id))}] Pending={shop.FrontCounter.PendingCount}");
                }
                else FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawRetiredWater) throw new InvalidOperationException("retired_water_merchant did not appear on Day 3.");

            // Day 6: scalper (Sentinel + 6 % 7 == 6, Genuine large_purple_injector)
            AdvanceToDay(6);
            bool sawScalper = false;
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "scalper")
                {
                    sawScalper = true;
                    FinishDialogue();
                    var vaxPos = shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Id == "large_purple_injector");
                    var vax = vaxPos.Item;
                    bool moved = shop.TryMove(ShopArea.FrontCounter, vaxPos.OriginIndex % shop.FrontCounter.Width, vaxPos.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0);
                    bool quoted = shop.Get<ShopCounterTrade>().TryQuoteTrade(vax, out _, out long scalperPrice, true);
                    if (!moved || vax.Get<IImmunivax>().Condition != InjectorCondition.Genuine || !quoted || scalperPrice < 160 * 125 / 100)
                        throw new InvalidOperationException($"scalper check failed: moved={moved}, cond={vax.Get<IImmunivax>().Condition}, quoted={quoted}, price={scalperPrice}");
                }
                else FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawScalper) throw new InvalidOperationException("scalper did not appear on Day 6 for Sentinel.");

            // Day 9 (returnDay for caseEnjoyer = 2 + 7): caseEnjoyerReturning opening scene & glass_shard_shiv
            AdvanceToDay(9);
            foreach (var clutter in shop.FrontCounter.Placed.ToArray()) clutter.Item.Destroy();
            bool sawCaseReturn = false;
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "caseEnjoyerReturning")
                {
                    sawCaseReturn = true;
                    FinishDialogue();
                    shop.TryDismissCustomer(); // triggers CaseOpeningScene
                    FinishDialogue();
                    if (!shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "glass_shard_shiv") &&
                        !shop.Counter.Placed.Any(p => p.Item.Definition.Id.Id == "glass_shard_shiv"))
                        throw new InvalidOperationException("caseEnjoyerReturning did not leave glass_shard_shiv.");
                }
                else
                {
                    FinishDialogue();
                    shop.TryDismissCustomer();
                }
            }
            if (!sawCaseReturn) throw new InvalidOperationException("caseEnjoyerReturning did not appear on Day 9.");

            // Day 13 -> Day 15: foodieTourist -> foodieTouristReturning
            AdvanceToDay(13);
            bool sawFoodie = false;
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "foodieTourist") sawFoodie = true;
                FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawFoodie) throw new InvalidOperationException("foodieTourist did not appear on Day 13.");

            AdvanceToDay(15);
            bool sawFoodieReturn = false;
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "foodieTouristReturning") sawFoodieReturn = true;
                FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawFoodieReturn) throw new InvalidOperationException("foodieTouristReturning did not appear on Day 15.");

            // Nellis storyline is unreachable in REV13 (CheckStoryLineNellis never called) and must remain unscheduled.
            AdvanceToDay(21);
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "nellis1")
                    throw new InvalidOperationException("nellis1 should stay disabled for REV13 parity.");
                FinishDialogue();
                shop.TryDismissCustomer();
            }

            // UL_HITMAN is unreachable in REV13 (omitted from CreatePerks("FACTION_UPPER_LEVEL")) and must remain disabled.
            shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Upper).ChangeRaw(-200);
            AdvanceToDay(22);
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "morningULHitman")
                    throw new InvalidOperationException("morningULHitman should stay disabled for REV13 parity.");
                FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (shop.Get<RunOutcome>().Ending == "hitman")
                throw new InvalidOperationException("hitman ending should stay disabled for REV13 parity.");
        }
        finally
        {
            run.Unmount();
        }
        Console.WriteLine("REV13 visitor sequence and stock tooltip snapshots passed.");
    }

}
