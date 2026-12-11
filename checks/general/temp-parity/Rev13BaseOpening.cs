using ProbablyOverhaul.Dialogue;
// TEMP-PARITY: REV13. Exact first-week visits, scripted handouts and opening stock.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Trading;

internal static class Rev13BaseOpening
{
    private static ResourceId Id(string id) => ResourceId.Parse("ps::" + id);
    private static void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); }
    private static SlotPlacement Find(ShopGrid grid, string id) => grid.Placed.First(p => p.Item.Definition.Id.Equals(Id("item/" + id)));
    internal static void Check(ContentRegistration content, ItemRuntimeContext runtime)
    {
        GameRun Start(string scenario, bool skip = false, params string[] perks)
        {
            var setup = new NewGameSetup(content.NewGame, content.Perks, false);
            Check(setup.TrySelectScenario(Id("scenario/" + scenario)), "published opening");
            setup.SelectDifficulty(Id("difficulty/normal"));
            setup.TrySetSkipIntro(skip);
            foreach (string perk in perks) Check(setup.TryTogglePerk(Id("perk/" + perk)), "select perk " + perk);
            return GameRun.Create(setup.CreateRequest(), content);
        }
        void Talk(ShopSession shop)
        {
            for (int i = 0; i < 20 && shop.Get<DialogueSession>().IsActive; i++)
                Check(shop.Get<DialogueSession>().Advance(), "advance conversation");
            Check(!shop.Get<DialogueSession>().IsActive, "conversation finished");
        }
        void Call(ShopSession shop, string id) => Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Equals(Id("customer/" + id)), "call " + id);
        JObject snapshot;
        using (var run = Start("apprentice"))
        {
            var shop = run.Shop;
            var inventory = run.Player.Inventory;
            var bay = Find(inventory, "storage_bay");
            Check(run.Player.Get<IPlayerWallet>().Balance == 550 && inventory.Placed.Count() == 8 && bay.Item.UnitValue == 75 && bay.Item.Get<IItemCondition>().Shabby, "apprentice stock and condition");
            Check(shop.GetGrid(ShopArea.Dossier).Placed.Single().Item.Definition.Id.Id == "mentor_contract" &&
                shop.GetGrid(ShopArea.CassetteStorage).Placed.Select(p => p.Item.Get<IMusicCassette>().Track.Id).SequenceEqual(new[] { "track3d", "track4d", "track5d", "track6d" }), "separate starting fixtures");
            run.Mount(runtime); shop.Mount(runtime);
            var meat = Find(inventory, "processed_meat");
            int width = inventory.Width;
            Check(meat.Item.Get<IItemCalories>().Calories == 800 &&
                shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, meat.OriginIndex % width, meat.OriginIndex / width, ShopArea.Storage, bay.OriginIndex % width, bay.OriginIndex / width) &&
                shop.Get<ShopItemActions>().TryEject(ShopArea.Storage, bay.OriginIndex % width, bay.OriginIndex / width), "use the storage bay");
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            Call(shop, "mentor");
            Check(shop.CurrentVisit.Get<ICustomerPortrait>().Art.Id.Id == "portraits/mentor", "mentor's counter portrait");
            Talk(shop);
            var papers = shop.FrontCounter.Placed.Where(p => p.Item.Definition.Id.Id == "tutorial_page").Select(p => p.Item).ToHashSet();
            Check(papers.Count == 2 && shop.DropSelection(ShopArea.FrontCounter, papers, ShopArea.Dossier) == 2 &&
                papers.All(shop.GetGrid(ShopArea.Dossier).Contains), "drag both real mentor notes onto the archive fixture");
            Call(shop, "food_scav_story"); Talk(shop);
            Check(shop.Get<ShopCounterTrade>().QuoteWholesale() == null && shop.Get<ShopCounterTrade>().QuoteWeighedPurchase() == null, "first supplier has no off-scale wholesale discount");
            var cat = Find(shop.FrontCounter, "cat_bar");
            var goods = new HashSet<IGameItem> { cat.Item };
            Check(!shop.Get<ShopTravel>().CanOpenTransit && shop.DropSelection(ShopArea.FrontCounter, goods, ShopArea.Trash) == 0,
                "open shop blocks travel and unpaid stock cannot be discarded");
            Check(shop.FrontCounter.Placed.Count(p => VisitTradeStock.Contains(shop.CurrentVisit, p.Item)) == 5 &&
                shop.TryMove(ShopArea.FrontCounter, cat.OriginIndex % shop.FrontCounter.Width, cat.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0) &&
                shop.Get<ShopCounterTrade>().TryBuyWeighed(shop.Get<ShopCounterTrade>().QuoteWeighedPurchase()) && run.Player.Get<IPlayerWallet>().Balance == 535 && !VisitTradeStock.Contains(shop.CurrentVisit, cat.Item), "first supplier's actual stock and purchase");
            Check(shop.DropSelection(ShopArea.Counter, goods, ShopArea.Trash) == 1 &&
                shop.GetGrid(ShopArea.Trash).Contains(cat.Item), "the same goods can enter the trash after payment");
            Check(shop.TryMove(ShopArea.Trash, 0, 0, ShopArea.Counter, 0, 0), "recover the purchase before closing");
            Check(shop.TryDismissCustomer(), "dismiss supplier");
            Call(shop, "spacerFoodStory"); Talk(shop);
            meat = Find(inventory, "processed_meat");
            Check(shop.TryMove(ShopArea.Storage, meat.OriginIndex % width, meat.OriginIndex / width, ShopArea.Counter, 3, 0) &&
                shop.Get<ShopCounterTrade>().TryTrade(meat.Item) && run.Player.Get<IPlayerWallet>().Balance == 564, "sell starting meat to first buyer");
            Check(shop.TryDismissCustomer(), "first food buyer leaves");
            Call(shop, "spacerFoodStory2"); Talk(shop); shop.TryDismissCustomer();
            Call(shop, "wanted_intro");
            for (int i = 0; i < 4; i++) shop.Get<DialogueSession>().Advance();
            Check(!shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "wanted_paper"), "notice waits for line five");
            shop.Get<DialogueSession>().Advance();
            Check(!VisitTradeStock.Contains(shop.CurrentVisit, Find(shop.FrontCounter, "wanted_paper").Item), "Lun gives the player the notice");
            Talk(shop);
            shop.Get<ShopStorefront>().SetShutterOpen(false);
            Check(shop.Get<ShopStorefront>().ClosedForDay && !shop.Get<ShopStorefront>().IsShutterOpen && !shop.Get<ShopTravel>().CanOpenTransit &&
                !run.Player.Get<StoryFlags>().Get<bool>("tutorial.afterhoursIntroduced"), "closing allows sleep before the mentor unlocks transit");
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(!shop.Get<ShopStorefront>().IsShutterOpen, "cannot reopen after closing");
            shop.EndDay(); snapshot = run.SaveData();
        }
        using (var restored = GameRun.Restore(snapshot, content))
            Check(restored.Day == 2 && restored.Player.Get<IPlayerWallet>().Balance == 559 && restored.Player.Inventory.Placed.Count(p => p.Item.Definition.Id.Id == "processed_meat") == 1 &&
                restored.Shop.Counter.GetItem(0, 0).Definition.Id.Id == "cat_bar", "overnight save retains wallet, purchase and remaining stock");
        string junkerFace;
        using (var secondDay = GameRun.Restore(snapshot, content))
        {
            secondDay.Mount(runtime); var shop = secondDay.Shop; shop.Mount(runtime);
            shop.Get<ShopStorefront>().SetShutterOpen(false);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            var notebook = Find(shop.FrontCounter, "tutorial_book").Item;
            var page = shop.FrontCounter.Placed.Single(p => p.Item.TryGet<HandwrittenNote>(out var note) &&
                note.Heading == content.Texts.Bind(ResourceId.Parse("ps::mentor_note/wholesale"),"title").Value);
            var cover = notebook.Get<IItemSpriteVariant>();
            Check(cover.Art.Id.Id.EndsWith("/tutorial_book", StringComparison.Ordinal) && page.Item.Get<ReadableDocument>().PageSet.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("ps::document/note")) &&
                shop.Get<ShopItemActions>().TryDropOn(ShopArea.FrontCounter, page.MainIndex % shop.FrontCounter.Width, page.MainIndex / shop.FrontCounter.Width,
                    ShopArea.FrontCounter, shop.FrontCounter.Position(notebook).MainIndex % shop.FrontCounter.Width,
                    shop.FrontCounter.Position(notebook).MainIndex / shop.FrontCounter.Width) &&
                cover.Art.Id.Id.EndsWith("/tutorial_book_full", StringComparison.Ordinal), "opening the shop on day two gives the handbook and its readable wholesale page");
            shop.Get<ShopStorefront>().SetShutterOpen(false); shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(shop.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Equals(notebook.Definition.Id)) == 1, "handbook delivered once");
            shop.ReturnCounterStock(); shop.ReturnCounterStock();
            Call(shop, "junker2");
            junkerFace = shop.CurrentVisit.Get<ICustomerPortrait>().Art.Id.Id;
            shop.Get<DialogueSession>().Advance(); shop.Get<DialogueSession>().Advance();
            Check(shop.Get<ShopCounterTrade>().QuoteWholesale() == null && !shop.FrontCounter.Placed.Any(p => VisitTradeStock.Contains(shop.CurrentVisit, p.Item)), "no offer before the junker's third line");
            shop.Get<DialogueSession>().Advance();
            snapshot = secondDay.SaveData();
        }
        using (var shortWallet = GameRun.Restore(snapshot, content))
        {
            shortWallet.Mount(runtime);
            var shop = shortWallet.Shop;
            shop.Mount(runtime);
            Check(shop.CurrentVisit.Get<ICustomerPortrait>().Art.Id.Id == junkerFace, "restored visitor keeps the same face");
            var quote = shop.Get<ShopCounterTrade>().QuoteWholesale();
            shortWallet.Player.Get<IPlayerWallet>().SetBalance(quote.Price - 1);
            int purchases = 0;
            using var listener = shortWallet.Player.Get<ITradeAbility>().Purchased.Subscribe(_ => purchases++);
            Check(!shop.Get<ShopCounterTrade>().TryBuyWholesale(quote) && shortWallet.Player.Get<IPlayerWallet>().Balance == 63 && purchases == 0 &&
                shop.FrontCounter.Placed.Count(p => VisitTradeStock.Contains(shop.CurrentVisit, p.Item)) == 6, "unaffordable lot leaves all six titles and funds intact");
            var wire = Find(shop.FrontCounter, "wire");
            Check(shop.TryMove(ShopArea.FrontCounter, wire.OriginIndex % shop.FrontCounter.Width, wire.OriginIndex / shop.FrontCounter.Width,
                ShopArea.Counter, 0, 0) && shop.Get<ShopCounterTrade>().TryTrade(wire.Item), "vendor also sells an individual wire");
            long remainder = shortWallet.Player.Get<IPlayerWallet>().Balance;
            Check(!shop.Get<ShopCounterTrade>().TryBuyWholesale(quote) && shop.Get<ShopCounterTrade>().QuoteWholesale().Count == 5 && shortWallet.Player.Get<IPlayerWallet>().Balance == remainder &&
                purchases == 1, "a unit sale invalidates the previous lot without charging again");
        }
        using (var week = GameRun.Restore(snapshot, content))
        {
            week.Mount(runtime); var shop = week.Shop; shop.Mount(runtime); var grid = week.Player.Inventory;
            var quoted = shop.Get<ShopCounterTrade>().QuoteWholesale();
            Check(quoted?.Count == 6 && quoted.Price == 64 && shop.Get<ShopCounterTrade>().TryBuyWholesale(quoted) && !shop.Get<ShopCounterTrade>().TryBuyWholesale(quoted) &&
                week.Player.Get<IPlayerWallet>().Balance == 495, "restored wholesale offer charges once for all six items");
            Check(shop.TryDismissCustomer(), "junker departs"); shop.ReturnCounterStock(); shop.ReturnCounterStock();
            Call(shop, "lowerRepairman"); Talk(shop);
            var wire = Find(grid, "wire");
            Check(shop.Get<ShopCounterTrade>().CustomerBudget is >= 100 and <= 125 &&
                shop.TryMove(ShopArea.Storage, wire.OriginIndex % grid.Width, wire.OriginIndex / grid.Width, ShopArea.Counter, 0, 0) &&
                shop.Get<ShopCounterTrade>().TryTrade(wire.Item) && week.Player.Get<IPlayerWallet>().Balance == 513, "repairman buys the wire just acquired");
            shop.TryDismissCustomer(); Call(shop, "food_scav_story2"); Talk(shop);
            var cans = shop.Get<ShopCounterTrade>().QuoteWholesale();
            Check(cans?.Count == 6 && cans.Price == 128 && shop.Get<ShopCounterTrade>().TryBuyWholesale(cans), "six cans at the rounded lot price");
            shop.TryDismissCustomer(); shop.ReturnCounterStock(); shop.ReturnCounterStock();
            Call(shop, "mentorAfterhours"); Talk(shop);
            Check(week.Player.Get<StoryFlags>().Get<bool>("tutorial.afterhoursIntroduced") &&
                !VisitTradeStock.Contains(shop.CurrentVisit, Find(shop.FrontCounter, "fanny_pack").Item), "afterhours lesson and player-owned gifts");
            foreach (var (id, width, height) in new[] { ("fanny_pack",3,3), ("satchel",6,3), ("kids_backpack",5,5),
                ("kids_backpack_large",5,6), ("backpack_small",6,6), ("backpack_medium",6,9), ("backpack_medium_military",6,9),
                ("backpack_large",8,9), ("backpack_large_military",7,11) })
            {
                using var bag = content.ItemFactory.Create(Id("item/" + id));
                var panel = (ItemInventoryWindow)ItemWindows.Build(bag);
                var slots = panel.Layout.Region(0);
                Check(slots.Width == width && slots.Height == height && panel.Layout.Revision == ((IItemGridStorage)bag.Get<IItemStorageAccess>()).Revision,
                    id + " opens the live storage grid");
            }
            using (var wanted = content.ItemFactory.Create(Id("item/wanted_paper")))
                Check(ItemWindows.Build(wanted) is ItemHostedWindow && wanted.Get<IWantedBulletin>().Read(shop).Count == 9, "open the dedicated wanted paper");
            shop.ReturnCounterStock(); shop.ReturnCounterStock();
            shop.Get<ShopStorefront>().SetShutterOpen(false); shop.EndDay(); shop.Get<ShopStorefront>().SetShutterOpen(true); Call(shop, "mentor_visual_inspection"); Talk(shop);
            Check(week.Player.Get<StoryFlags>().Get<bool>("tutorial.visualInspectionIntroduced"), "inspection lesson");
            shop.ReturnCounterStock(); shop.ReturnCounterStock();
            Call(shop, "story_cigarette_vendor"); Talk(shop);
            var pack = Find(shop.FrontCounter, "packet_red_cigarette");
            var lens = Find(grid, "magnifier");
            Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, lens.OriginIndex % grid.Width, lens.OriginIndex / grid.Width, ShopArea.FrontCounter,
                pack.OriginIndex % shop.FrontCounter.Width, pack.OriginIndex / shop.FrontCounter.Width) && VisitTradeStock.Contains(shop.CurrentVisit, pack.Item) &&
                pack.Item.Get<IVisualEvidence>().Inspect().Text.Contains("Logo: variant 2"), "inspect the story fake before purchasing");
            shop.TryDismissCustomer(); Call(shop, "spacerFoodI"); Talk(shop);
            Check(shop.Get<ShopCounterTrade>().CustomerBudget is >= 80 and <= 105, "food buyer budget"); shop.TryDismissCustomer();
            Call(shop, "scavGeneral"); Talk(shop);
            Check(shop.Get<ShopCounterTrade>().QuoteWholesale() is { Count: > 0, DiscountPercent: >= 15 and <= 25 }, "scavenger has an offer");
            shop.TryDismissCustomer(); Call(shop, "wanted3"); Talk(shop);
            Check(shop.CurrentVisit.Get<IWantedCustomer>().Bounty == 100 && shop.Get<ShopCounterTrade>().CustomerBudget is >= 125 and <= 150, "wanted customer has its own identity and bid");
            shop.TryDismissCustomer();
            int rentPayments = 0;
            while (week.Day <= 7)
            {
                int day = week.Day, visitorCount = 0;
                while (shop.Get<ShopVisitQueue>().TryCallNext())
                {
                    Check(++visitorCount <= 100, $"First-week visitor queue did not drain on day {day}.");
                    if (shop.CurrentVisit.Customer.Id == "landlord")
                    {
                        long beforeRent = week.Player.Get<IPlayerWallet>().Balance, rent = shop.GetLease().AmountDue;
                        Check(day == 7 && shop.Get<DialogueSession>().Choose(0), $"Pay first rent on day 7; observed day {day}.");
                        long debit = beforeRent - week.Player.Get<IPlayerWallet>().Balance;
                        Check(debit == rent, $"First-week rent debit: expected {rent}, observed {debit}.");
                        rentPayments++;
                    }
                    Talk(shop);
                    if (shop.CurrentVisit != null) Check(shop.TryDismissCustomer(), "visitor can leave");
                }
                shop.Get<ShopStorefront>().SetShutterOpen(false);
                shop.EndDay();
                Check(week.Day == day + 1, $"Expected day {day + 1} after settling day {day}; observed {week.Day}.");
                if (week.Day <= 7) shop.Get<ShopStorefront>().SetShutterOpen(true);
            }
            Check(rentPayments == 1, $"Expected one first-week rent payment; observed {rentPayments}.");
            Check(week.Day == 8, $"Expected day 8; observed {week.Day}.");
            Check(shop.GetLease().Arrears == 0, $"Expected cleared rent arrears; observed {shop.GetLease().Arrears}.");
            Check(shop.GetLease().DueDay == 14, $"Expected rent due day 14; observed {shop.GetLease().DueDay}.");
        }
        using (var skipped = Start("apprentice", true))
        {
            Check(skipped.Player.Inventory.Placed.Count(p => p.Item.TryGet<IShopSign>(out _)) == 2, "skip grants both signs");
            var book = Find(skipped.Shop.GetGrid(ShopArea.Dossier), "tutorial_book").Item;
            Check(book.Get<IItemContents>().ContainedItems.Count(p => p.Get<ReadableDocument>().PageSet.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("ps::document/note"))) == 15 &&
                book.Get<IItemSpriteVariant>().Art.Id.Id.EndsWith("/tutorial_book_full", StringComparison.Ordinal), "skipping the introduction files the completed handbook");
        }
        Console.WriteLine("REV13 first-week customer, trade, handbook and rent sequence passed.");
    }
}
