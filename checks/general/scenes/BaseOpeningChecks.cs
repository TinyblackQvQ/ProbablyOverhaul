using ProbablyOverhaul.Dialogue;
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

internal static class BaseOpeningChecks
{
    private sealed class FixedRoll : Random
    {
        private readonly Queue<double> values;
        internal FixedRoll(params double[] values) { this.values = new Queue<double>(values); }
        public override double NextDouble() => values.Dequeue();
        public override int Next(int maxValue) => 0;
    }

    private static ResourceId Id(string id) => ResourceId.Parse("ps::" + id);
    private static void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); }
    private static SlotPlacement Find(ShopGrid grid, string id) => grid.Placed.First(p => p.Item.Definition.Id.Equals(Id("item/" + id)));
    internal static void Run(EventBus bus)
    {
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var language = content.Texts;
        language.ForSource("ps").Register("en", new Dictionary<string, string> { ["item/water_jug:name"] = "Localized water jug" });
        ProbablyOverhaul.I18n.TextRef BindText(ResourceId id, string field, string key, string fallback)
        {
            var text = language.Bind(id, field);
            string value = fallback ?? "";
            language.ForSource(id.Source).Register("en", new[] { new KeyValuePair<string, string>(text.LocalKey, value) });
            return text;
        }
        using var lootCoverage = bus.Subscribe<MissingLootContent>(missing =>
            Console.WriteLine("Unbound in " + missing.Table + ": " + string.Join(", ", missing.Items)));
        var playerRules = new PlayerPropertyChecks();
        content.Load(new ContentMod[] { new BaseGameContent(openingText: BindText), playerRules, new ModuleReadoutChecks(), new OpeningTradeChecks() });
        PlayerPropertyChecks.Run(content);
        ModuleReadoutChecks.Verify(content);
        var runtime = new ItemRuntimeContext(bus);
        RunStatisticsChecks.Run(content, runtime);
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
        using (var tools = Start("water_merchant", true))
        {
            tools.Mount(runtime);
            var shop = tools.Shop;
            shop.Mount(runtime);
            var grid = tools.Player.Inventory;
            var jug = Find(grid, "water_jug").Item;
            var marker = Find(grid, "labeler").Item;
            var printer = marker.Get<IItemTargetTool>();
            var selection = LabelSelection.For(tools.Player);
            var scannerItem = content.ItemFactory.Create(Id("item/aquascan"));
            var device = (WaterScanner)scannerItem.Get<IItemInspectionTool>();
            var bottle = jug.Get<ILiquidContainer>();
            var comparison = content.ItemFactory.Create(Id("item/bottled_water"));
            Check(LiquidTransfer.Pour(jug, comparison) > 0, "fill a second vessel from the same stock");
            bottle.SetContents(comparison.Get<ILiquidContainer>().Contents);
            int actual = WaterStock.Purity(bottle.Contents);
            var stockLabel = jug.Get<IWaterQualityLabel>();
            Check(printer.TryUseOn(jug) && ItemWindows.Build(marker) is ItemHostedWindow, "target opens printer via the item's registered builder");
            var options = LabelPrinter.Labels(jug).Single(label => label.LabelId.Equals(Id("label/water_purity")));
            var otherLabel = LabelPrinter.Labels(comparison).Single(label => label.LabelId.Equals(options.LabelId));
            Check(options.TrySelect("basewater") && otherLabel.TrySelect("basewater"), "apply the same initial grade");
            long jugBefore = jug.UnitValue, comparisonBefore = comparison.UnitValue;
            Check(options.TrySelect("pure_water") && otherLabel.TrySelect("pure_water") && jug.UnitValue > jugBefore &&
                jug.UnitValue - jugBefore == comparison.UnitValue - comparisonBefore && WaterStock.Purity(bottle.Contents) == actual,
                "relabeling the same water adds the same premium in two differently priced vessels and preserves purity");
            comparison.Destroy();
            selection.Remember(jug);
            var custom = content.ItemFactory.Create(ResourceId.Parse("test::item/labeled"));
            Check(printer.TryUseOn(custom) && !selection.CanRepeat(custom), "unrelated third-party label cannot receive a water-grade selection");
            var finish = LabelPrinter.Labels(custom).Single();
            Check(finish.TrySelect("gloss"), "an independently registered component handles its own selections");
            selection.Remember(custom);
            var next = content.ItemFactory.Create(custom.Definition.Id);
            selection.Repeat(next);
            Check(LabelPrinter.Labels(next).Single().SelectedId == "gloss", "third-party choices repeat without a printer-side registration");
            custom.Destroy(); next.Destroy();
            selection.Remember(jug);
            var second = Find(grid,"large_bottled_water").Item;
            Check(selection.CanRepeat(second), "matching label component is eligible for repeat");
            int claim = stockLabel.DisplayPurity;
            selection.Repeat(second);
            Check(second.Get<IWaterQualityLabel>().DisplayPurity == claim, "repeat writes the shared label ID");
            Check(device.TryInspect(jug) && ItemWindows.Build(scannerItem) is ItemHostedWindow && stockLabel.DisplayPurity == claim &&
                jug.Get<IWaterScanRecord>().LastScan == actual, "scan records the reading without rewriting the claim");
            Check(device.Match(jug,shop) && stockLabel.DisplayPurity == actual && !device.Mismatched(jug), "match uses the actual owned sample");
            var saved = content.ItemFactory.Restore(content.ItemFactory.Save(jug));
            Check(saved.Get<IWaterScanRecord>().LastScan == actual && saved.Get<IWaterQualityLabel>().DisplayPurity == actual, "scan and label survive reload");
            saved.Get<IWaterQualityLabel>().SetLabel(9990,false);
            Check(!device.Match(saved,shop), "scanner only relabels owned goods");
            saved.Get<ILiquidContainer>().SetContents(new GameLiquid(bottle.Contents.Catalog));
            Check(saved.Get<IWaterScanRecord>().LastScan == null, "changing the sample invalidates its last scan");
            var ration = content.ItemFactory.Create(Id("item/water_ration"));
            Check(ration.Get<IItemTargetTool>().TryUseOn(saved) && saved.Get<ILiquidContainer>().Contents.Volume > 0 && ration.Lifecycle == ItemLifecycle.Destroyed, "sealed water stock empties into an owned vessel");
            saved.Destroy(); scannerItem.Destroy();
        }
        using (var tutorial = Start("water_merchant"))
        {
            var shop = tutorial.Shop; tutorial.Mount(runtime); shop.Mount(runtime);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(OpeningTradeChecks.Merchant), next:true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Equals(OpeningTradeChecks.Merchant),
                "the selected supplier meets the player");
            Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(Id("item/aquascan"), 13), "offer an inspection instrument");
            Talk(shop);
            SlotPlacement Browse(string name)
            {
                var id = Id("item/" + name);
                for (int page = 1; page <= shop.Get<ShopCounterTrade>().MerchantStockPageCount; page++)
                {
                    Check(shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(page), "open inventor stock page " + page);
                    foreach (var placed in shop.FrontCounter.Placed)
                        if (placed.Item.Definition.Id.Equals(id) && VisitTradeStock.Contains(shop.CurrentVisit, placed.Item)) return placed;
                }
                throw new InvalidOperationException("Missing merchant offer across all pages: " + name);
            }
            var offered = Browse("aquascan");
            var purse = tutorial.Player.Get<IPlayerWallet>().Balance;
            Check(shop.TryMove(ShopArea.FrontCounter, offered.OriginIndex % shop.FrontCounter.Width,
                offered.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0) &&
                shop.Get<ShopCounterTrade>().TryQuoteTrade(offered.Item, out var direction, out long price) && direction == TradeDirection.PlayerBuys &&
                shop.Get<ShopCounterTrade>().TryTradeAt(offered.Item, direction, price) && tutorial.Player.Get<IPlayerWallet>().Balance == purse-price &&
                shop.OwnedItems().Contains(offered.Item), "weigh and buy the same offered instrument");
            var consignment = content.ItemFactory.Create(Id("item/bottled_water"));
            WaterStock.Fill(consignment,3,claim:9990);
            Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(consignment), "merchant offers an incorrectly labelled bottle");
            var instrument = (WaterScanner)offered.Item.Get<IItemInspectionTool>();
            Check(instrument.TryInspect(consignment) && consignment.Get<IWaterQualityLabel>().DisplayPurity == 9990 &&
                !instrument.Match(consignment,shop) && instrument.Confront(consignment,shop) && shop.Get<DialogueSession>().IsActive &&
                consignment.Get<IWaterQualityLabel>().DisplayPurity == WaterStock.Purity(consignment.Get<ILiquidContainer>().Contents),
                "the purchased scanner reads merchant stock and exposes its claim through a confrontation");
        }
        using (var scanner = content.ItemFactory.Create(Id("item/metal_scanner")))
        {
            int upgrades = 0;
            while (true)
            {
                using var part = content.ItemFactory.Create(Id("item/common_electronic"));
                var result = scanner.Get<IItemDropTarget>().OnDropItem.Invoke(part, ItemDropPhase.Use);
                if (result != ItemDropResult.Accept)
                {
                    Check(part.Lifecycle == ItemLifecycle.Alive && upgrades > 0, "a capped scanner leaves the part with its owner");
                    break;
                }
                Check(part.Lifecycle == ItemLifecycle.Destroyed && ++upgrades < 128, "scanner consumes accepted upgrades and reaches its cap");
            }
            using var restoredScanner = content.ItemFactory.Restore(content.ItemFactory.Save(scanner));
            using var unused = content.ItemFactory.Create(Id("item/common_electronic"));
            Check(restoredScanner.Get<IScavengingScanner>().ExtraDropPercent == scanner.Get<IScavengingScanner>().ExtraDropPercent &&
                restoredScanner.UnitValue == scanner.UnitValue && restoredScanner.Get<IItemDropTarget>().OnDropItem.Invoke(unused, ItemDropPhase.Use) != ItemDropResult.Accept &&
                unused.Lifecycle == ItemLifecycle.Alive, "scanner capacity, value and refusal survive reload");
        }

        IGameItem created = null;
        var modPool = new WeightedItemLootTable(new ResourceId("example", "loot_table", "supplies"),
            (1, (factory, _) => throw new Exception("unselected spawn called")),
            (1, (factory, _) => created = factory.Create(Id("item/water_jug"))));
        var dropped = modPool.Roll(content.ItemFactory, new FixedRoll(.75));
        Check(ReferenceEquals(created, dropped), "recipient receives the same instance built by the selected callback");
        dropped.Destroy();
        using var normalDrop = content.ItemFactory.Create(Id("item/system_module_performance"));
        var externalDrop = WeightedItemLootTable.ContextItem(normalDrop.Definition,(instance,context) =>
        {
            var slots = instance.Get<IModuleAffixes>();
            Check(slots.TryAddAffix(Id("module_affix/premium")) && !slots.TryAddAffix(Id("module_affix/inferior")),"external drop can choose a compatible registered affix");
        })(new ItemLootContext(content.ItemFactory,new Random(3)));
        Check(externalDrop.Get<IModuleAffixes>().Count==1 && normalDrop.Get<IModuleAffixes>().Count==0,"affixes belong to the rolled instance");
        externalDrop.Destroy();
        Check(normalDrop.Get<IModuleAffixes>().TryAddAffix(Id("module_affix/learning_algorithm")), "install a learning effect on this module");
        using (var copy = content.ItemFactory.Restore(content.ItemFactory.Save(normalDrop)))
        {
            int before = normalDrop.Get<IMachineModule>().BaseStats.Performance;
            Check(copy.Get<IMachineModule>().BaseStats.Performance == before, "reload the installed effect");
            copy.Get<IModuleOnUse>().AfterMachineRun(default);
            Check(copy.Get<IMachineModule>().BaseStats.Performance > before && normalDrop.Get<IMachineModule>().BaseStats.Performance == before,
                "running the restored module advances only its own learning state");
        }
        using (var run = Start("apprentice", true))
        {
            var owner = run.Player;
            var days = owner.Get<PlayerProperties>().GetProperty(LotteryLuck.Days);
            int stored = days.BaseValue;
            days.SetModifier(run, 2);
            var potion = content.ItemFactory.Create(Id("item/liquid_luck"));
            run.Shop.RestoreItem(potion, ShopArea.Counter);
            Check(potion.Get<IPlayerItemUse>().TryUse(owner) && days.BaseValue > stored && days.Value == days.BaseValue + 2 &&
                run.Shop.Counter.Placed.Any(entry => entry.Item.Definition.Id.Equals(Id("item/mini_bottle"))),
                "A potion consumed from the counter returns its bottle and adds only to stored days.");
        }
        using (var dependence = Start("apprentice",true,"alcohol_addiction"))
        {
            dependence.Mount(runtime); dependence.Shop.Mount(runtime);
            var owner = dependence.Player;
            var bottle = content.ItemFactory.Create(Id("item/nudka"));
            dependence.Shop.RestoreItem(bottle, ShopArea.Counter);
            var effects = owner.Get<ITradePriceEffects>();
            Check(effects.PenaltyPercent > 0 && bottle.Get<IPlayerItemUse>().TryUse(owner) &&
                effects.PenaltyPercent == 0, "a drink relieves the holder's withdrawal");
            for (int elapsed = 0; elapsed < 100 && effects.PenaltyPercent == 0; elapsed++) owner.AdvanceDay();
            Check(effects.PenaltyPercent > 0, "withdrawal returns after the drink wears off");
            for (int elapsed = 0; elapsed < 100 && owner.Get<PlayerProperties>().Get(ShopPlayerProperties.AlcoholDependence); elapsed++)
                owner.AdvanceDay();
            Check(!owner.Get<PlayerProperties>().Get(ShopPlayerProperties.AlcoholDependence) && effects.PenaltyPercent == 0,
                "abstinence eventually ends dependence and its penalty");
        }
        using (var origin = Start("apprentice",true))
        {
            var sample = origin.SaveData();
            const int issueDay = 13;
            sample["day"] = issueDay;
            sample["shop"]["components"]["probablystolen::component/shop_market_day"]["day"] = issueDay - 1;
            sample["market"] = new JObject { ["entries"] = new JArray(new JObject {
                ["id"] = OpeningTradeChecks.Market.FullId, ["start"] = issueDay, ["end"] = issueDay }) };
            using var first = GameRun.Restore((JObject)sample.DeepClone(),content);
            using var second = GameRun.Restore((JObject)sample.DeepClone(),content,null,first.Calendar);
            var a = first.Shop; var b = second.Shop;
            var order = a.Get<ShopOrderBoard>().Orders.Single(o => o.Definition.Id.Equals(OpeningTradeChecks.Order));
            var other = b.Get<ShopOrderBoard>().Orders.Single(o => o.Definition.Id.Equals(OpeningTradeChecks.Order));
            Check(ReferenceEquals(first.Calendar,second.Calendar) && !ReferenceEquals(order, other), "shared market issues a separate order to each store");
            for (int i=0;i<order.Definition.Quantity;i++) a.AddStartingItem(OpeningTradeChecks.Stock);
            first.Mount(runtime); first.Shop.Mount(runtime);
            second.Mount(runtime); second.Shop.Mount(runtime);
            long before = first.Player.Get<IPlayerWallet>().Balance;
            Check(a.Get<ShopOrderBoard>().TryDeliverOrder(order) && first.Player.Get<IPlayerWallet>().Balance == before+order.Credits && !a.Get<ShopOrderBoard>().TryDeliverOrder(order) &&
                !b.Get<ShopOrderBoard>().Orders.Any(x=>x.Delivered) && a.Get<ShopOrderBoard>().DeliveryCount(order.Definition.Id) == 1,"independent fulfilment and single payout");
            using var reloaded = GameRun.Restore(first.SaveData(),content);
            Check(reloaded.Shop.Get<ShopOrderBoard>().Orders.Any(x=>x.Delivered) && reloaded.Shop.Get<ShopOrderBoard>().DeliveryCount(order.Definition.Id)==1,"order completion survives reload");
            reloaded.Shop.SetConsoleDay(checked((int)order.LastDay + 1));
            Check(!reloaded.Shop.Get<ShopOrderBoard>().Orders.Any(x => x.Definition.Id.Equals(order.Definition.Id) && x.Issued == issueDay) &&
                reloaded.Shop.Get<ShopOrderBoard>().DeliveryCount(order.Definition.Id) == 1, "expired listing preserves delivery history");
        }

        using (var merchantRun = Start("water_merchant",true))
        {
            merchantRun.Mount(runtime);
            var shop = merchantRun.Shop; shop.Mount(runtime);
            var jug = Find(shop.Storage,"water_jug");
            var purifier = Find(shop.Storage,"portable_water_purifier").Item.Get<IPortablePurifier>();
            var label = jug.Item.Get<IWaterQualityLabel>();
            int initialPurity = label.DisplayPurity;
            Check(purifier.TryUseOn(jug.Item) && label.DisplayPurity > initialPurity && !label.Exposed,
                "portable purifier updates the sales label on the starting six-litre rustwater jug");
            Check(shop.TryMove(ShopArea.Storage,jug.OriginIndex%shop.Storage.Width,jug.OriginIndex/shop.Storage.Width,ShopArea.DisplayCase,0,0),"display purified opening jug");
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(OpeningTradeChecks.Merchant), next:true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Equals(OpeningTradeChecks.Merchant), "call the tablet buyer");
            Check(shop.TryMove(ShopArea.DisplayCase,0,0,ShopArea.Counter,0,0),"weigh the displayed water");
            long funds = shop.Player.Get<IPlayerWallet>().Balance;
            var tablet = new ProbablyOverhaul.Unity.ShopTabletQuote(shop,shop.Get<ShopCounterTrade>().ShowingCustomerOffer());
            Check(!tablet.Merchant && tablet.Sales.Any(line=>line.Item==jug.Item) && tablet.Exchange(tablet.RequiresBudgetConfirmation) &&
                shop.Player.Get<IPlayerWallet>().Balance > funds && !shop.Counter.Contains(jug.Item),"sell purified opening jug using the displayed tablet quote and budget confirmation");
        }
        OpeningTradeChecks.CheckWholesale(content, runtime);
        using (var ordinary = Start("apprentice"))
        using (var arthritis = Start("apprentice", false, "degenerative_osteoarthritis"))
        {
            var dressing = content.Items.Get(Id("item/topical_bandage_item"));
            int startingCount = arthritis.Player.HeldItems.Count(dressing);
            Check(startingCount > ordinary.Player.HeldItems.Count(dressing), "arthritis grants additional topical bandages");
            using var resumed = GameRun.Restore(arthritis.SaveData(), content);
            Check(resumed.Player.HeldItems.Count(dressing) == startingCount, "restoring the persistent search restriction does not repeat opening supplies");
        }
        using (var visit = Start("apprentice",true))
        {
            visit.Mount(runtime); var shop = visit.Shop; shop.Mount(runtime);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            while (shop.Get<ShopVisitQueue>().TryCallNext()) { Talk(shop); shop.TryDismissCustomer(); }
            shop.Get<ShopStorefront>().SetShutterOpen(false);
            Check(shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dumping_ground")) && shop.Get<ShopTravel>().TryDoOutingActivity(),"registered dumping ground action reachable");
            Check((bool?)visit.Player.Get<PlayerOuting>().VisitData["test::scavenging/found"] == true,
                "an external tool-drop hook runs through the actual successful search");
            var scavenged = shop.Get<IShopRunStatistics>().Snapshot();
            Check(scavenged.ScavengeAttempts == 1 && scavenged.Visits(Id("outside_destination/dumping_ground")) == 1,
                "one successful search and one actual arrival update the outing ledger");
            var values = shop.Get<ShopTravel>().OutingGround.PhysicalChildren.Select(item => (long)decimal.Round(TradeValue.Of(item) *
                (1 + (shop.GetMarketPrices()?.PricePercent(item) ?? 0) / 100m))).ToArray();
            Check(values.Length > 0 && scavenged.ScavengedValue == values.Sum() && scavenged.BestFindValue == values.Max(),
                "record actual rolled items, their active market value and the most valuable find");
            var materialTools = new[] { "welder", "wire_cutter", "screwdriver", "screwdriver" }
                .Select(name => content.ItemFactory.Create(Id("item/" + name))).ToArray();
            int beforeGround = playerRules.GroundChecks;
            foreach (var tool in materialTools) Check(shop.Get<ShopTravel>().DropOnOutingGround(tool), "admit registered salvage tool");
            Check(playerRules.GroundChecks == beforeGround + materialTools.Length,
                "check admission once per drop even when earlier cells are occupied");
            using (var denied = content.ItemFactory.Create(Id("item/wire")))
            {
                denied.CustomName = "forbidden on ground";
                int beforeDenied = playerRules.GroundChecks;
                Check(!shop.Get<ShopTravel>().DropOnOutingGround(denied) && !((IItemSlotTransfer)shop.Get<ShopTravel>().OutingGround).TryPutItem(denied, 0) &&
                    playerRules.GroundChecks == beforeDenied + 2 && !denied.IsHeld(),
                    "direct grid import and ground drop both respect a denied admission");
            }
            var drops = new List<ResourceId>();
            ((ScavengingDestination)shop.Get<ShopTravel>().CurrentDestination).ToolDrops.Value(new SearchFind(shop, new FixedRoll(0d),
                id => { drops.Add(id); return true; }, () => { }));
            Check(drops.SequenceEqual(new[] { Id("item/nuts_metal"), Id("item/wire"), Id("item/scrap_metal") }),
                "tool drops use the registered order and roll once for either screwdriver");
            foreach (var tool in materialTools) tool.Destroy();
            var keep = content.ItemFactory.Create(Id("item/water_test_strip"));
            var leave = content.ItemFactory.Create(Id("item/water_test_strip"));
            var possession = new List<bool>();
            using var track = shop.Player.HeldItems.Observe(keep, possession.Add);
            Check(shop.Get<ShopTravel>().DropOnOutingGround(keep) && shop.Get<ShopTravel>().DropOnOutingGround(leave) && shop.Get<ShopTravel>().TryCollectGroundItem(keep),"carry actual ground item");
            Check(shop.Get<ShopTravel>().TryDropCarriedItem(keep) && shop.Get<ShopTravel>().OutingGround.Contains(keep) && shop.Get<ShopTravel>().TryCollectGroundItem(keep),
                "can put a held find back on the ground and pick up the same instance again");
            var pack = content.ItemFactory.Create(Id("item/fanny_pack"));
            Check(shop.Get<ShopTravel>().DropOnOutingGround(pack) && shop.Get<ShopTravel>().TryMoveOutingItem(pack,OutingPocket.Backpack),"equip a found backpack from the ground");
            Check(shop.Get<ShopTravel>().TryMoveOutingItem(keep,OutingPocket.RightHand) && shop.Player.Get<PlayerCarryInventory>()[CarrySlot.RightHand] == keep &&
                shop.Get<ShopTravel>().TryMoveOutingItem(keep,OutingPocket.BagContents,0,0) &&
                !shop.Get<ShopTravel>().TryMoveOutingItem(pack,OutingPocket.BagContents) && !shop.Get<ShopTravel>().TryMoveOutingItem(keep,OutingPocket.Ground,12,0) &&
                pack.Get<IItemGridStorage>().TryGetPlacement(keep,out _),"drag between both hands and the pack, reject invalid drops without losing custody");
            Check(shop.Get<ShopTravel>().TryMoveOutingItem(keep,OutingPocket.Ground,10,6) && shop.Get<ShopTravel>().OutingGround.GetItem(10,6)==keep &&
                shop.Get<ShopTravel>().TryMoveOutingItem(keep,OutingPocket.BagContents,0,0),"drag from pack to an exact ground cell and back");
            Check(possession.SequenceEqual(new[] { false, true, false, true, false, true }) && !shop.Player.HeldItems.Contains(leave),
                "outside title follows ground pickup and drop; moving between hands and backpack is silent");
            var destination = (ScavengingDestination)shop.Get<ShopTravel>().CurrentDestination;
            var rules = visit.Player.Get<ScavengingRisk>();
            var attempts = visit.Player.Get<PlayerProperties>().GetProperty(ScavengingRisk.Attempts);
            var arthritis = Id("perk/degenerative_osteoarthritis");
            Check(visit.Player.Get<PlayerPerks>().TryAdd(arthritis) && rules.AdjustLimit.Value(15, 5) == 3 &&
                rules.AdjustLimit.Value(22, 5) == 2, "mobility reduces the personal limit once per elapsed week");
            shop.Get<ScavengingConditions>().ExtraAttempts.SetModifier(runtime, 5);
            attempts.SetBase(2);
            Check(!destination.Preview.Value(shop).CanSearch && !shop.Get<ShopTravel>().TryDoOutingActivity(),
                "bonus attempts cannot bypass the perk's personal limit");
            Check(visit.Player.Get<PlayerPerks>().TryRemove(arthritis) && destination.Preview.Value(shop).CanSearch,
                "removing the perk withdraws its own search veto");
            attempts.SetBase(5);
            shop.Get<ScavengingConditions>().ExtraAttempts.RemoveModifier(runtime);
            decimal unlit = rules.RiskMultiplier.Value;
            var lamp = content.ItemFactory.Create(Id("item/flashlight"));
            var spareLamp = content.ItemFactory.Create(Id("item/flashlight"));
            Check(shop.Get<ShopTravel>().DropOnOutingGround(lamp) && shop.Get<ShopTravel>().DropOnOutingGround(spareLamp) && unlit > 0 &&
                rules.RiskMultiplier.Value == unlit / 2 && lamp.Components.Possession == null && spareLamp.Components.Possession == null && !visit.Player.HeldItems.Contains(lamp),
                "two ground flashlights halve risk once without becoming carried possessions");
            Check(shop.Get<ShopTravel>().TryMoveOutingItem(lamp, OutingPocket.LeftHand), "move a risk tool to the free hand");
            spareLamp.Destroy();
            Check(rules.RiskMultiplier.Value == unlit / 2, "removing one light leaves the other active");
            var lightRule = rules.BindRiskTool(Id("outing_tool/flashlight"), .25m);
            Check(rules.RiskMultiplier.Value == unlit / 8, "registering an additional rule observes an already present tool");
            lightRule.Dispose();
            lightRule.Dispose();
            spareLamp = content.ItemFactory.Create(Id("item/flashlight"));
            Check(shop.Get<ShopTravel>().DropOnOutingGround(spareLamp), "place a spare after removing one rule");
            spareLamp.Destroy();
            Check(rules.RiskMultiplier.Value == unlit / 2, "withdrawing one tool rule removes only its modifier");
            var outside = visit.SaveData();
            using var restored = GameRun.Restore(outside,content);
            restored.Mount(runtime); restored.Shop.Mount(runtime);
            Check(restored.Player.Get<ScavengingRisk>().RiskMultiplier.Value == unlit / 2,
                "restoring an equipped light rebuilds its risk contribution");
            var restoredBag = restored.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack];
            Check(restored.Player.HeldItems.Contains(restoredBag) && restored.Player.HeldItems.Contains(restoredBag.Get<IItemContents>().ContainedItems.First()) &&
                !restored.Player.HeldItems.Contains(keep), "restored carry rebuilds the correct player's index");
            Check(restored.Shop.Get<ShopTravel>().OutingGround.HasPlacedItems && !restored.Shop.Get<ShopTravel>().TryReturnFromOutside(),"saved outing retains items and requests confirmation");
            var abandonedGround = shop.Get<ShopTravel>().OutingGround;
            Check(shop.Get<ShopTravel>().TryReturnFromOutside(true) && abandonedGround.OutingTraveller == null && leave.Lifecycle != ItemLifecycle.Alive && keep.Lifecycle == ItemLifecycle.Alive && shop.Get<ShopTravel>().OutingGround == null && shop.Counter.Contains(pack) && pack.Get<IItemGridStorage>().TryGetPlacement(keep,out _),"leaving destroys the ground and preserves the carried instance");
            Check(rules.RiskMultiplier.Value == unlit, "returning an equipped light to the shop removes its search benefit");
            Check(possession.Count == 6 && shop.Player.HeldItems.Contains(keep), "unpacking in the shop preserves the existing title");
        }
        using (var dayQueue = Start("apprentice", true))
        {
            dayQueue.Mount(runtime);
            var shop = dayQueue.Shop;
            shop.Mount(runtime);
            int generations = 0;
            var guestId = ResourceId.Parse("test::customer/display_guest");
            using var subscription = shop.Events.GetEvent<GenerateShopCustomers>().Subscribe(day =>
            {
                generations++;
                day.Enqueue(new ShopVisit(guestId), next:true);
            });
            var display = shop.GetGrid(ShopArea.DisplayCase);
            var channels = shop.Get<DisplaySignals>();
            var blackLamp = content.ItemFactory.Create(Id("item/black_lamp"));
            using (var cert = content.ItemFactory.Create(Id("item/cert1")))
                Check(cert.TryGet<IAppraisalCertificate>(out _) && !blackLamp.TryGet<IAppraisalCertificate>(out _),
                    "only appraisal certificates expose IAppraisalCertificate");
            using (var fabric = content.ItemFactory.Create(Id("item/kotton_fabric")))
            {
                var wear = fabric.Get<IWaterFilterWear>();
                long newValue = fabric.UnitValue;
                wear.SetRemaining(500);
                long usedValue = fabric.UnitValue;
                wear.SetRemaining(0);
                Check(newValue > usedValue && usedValue > fabric.UnitValue, "filter wear progressively reduces resale value");
            }
            Check(LiquidLuckArtwork.ComputeRustwaterRgb(content.Chemicals) != 0,
                "liquid_luck rustwater tint derives a non-zero color from base chemicals");
            var otherSignal = content.ItemFactory.Create(ResourceId.Parse("test::item/signal"));
            var channel = blackLamp.Get<IDisplaySignal>().Signal;
            Check(display.Place(blackLamp, 0, 0) && display.Place(otherSignal, 4, 0) && channels.Count(channel) == 2,
                "distinct signal providers on the same channel share the display count");
            ((PlayerPropertyChecks.TestSignal)otherSignal.Get<IDisplaySignal>()).Select(Id("customer/thief"));
            Check(channels.Count(channel) == 1 && channels.Count(Id("customer/thief")) == 1, "signal changes invalidate the count in place");
            Check(display.Export(otherSignal) && display.Export(blackLamp) && channels.Count(channel) == 0 &&
                channels.Count(Id("customer/thief")) == 0, "removing the signal providers clears both channels");
            otherSignal.Destroy();
            blackLamp.Destroy();
            var visitors = new ProbablyOverhaul.Story.Content.ShowcaseVisitors(content.Categories);
            var food = content.ItemFactory.Create(Id("item/processed_meat"));
            Check(display.Place(food, 0, 0), "place real merchandise before opening");
            Check(visitors.LeadingCategory(shop,out _)?.Id.Id == "food" && generations == 0, "merchandise preview does not generate visits");
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            var waiting = (JArray)shop.SaveData()["waiting"];
            Check(waiting.Count > 1 && generations == 1, "opening creates one committed visit list");
            Check(display.Export(food), "remove display merchandise after opening");
            food.Destroy();
            visitors.LeadingCategory(shop,out _);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(generations == 1 && JToken.DeepEquals(waiting,shop.SaveData()["waiting"]), "display edits, queries and repeated opening preserve ordered visit instances");
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Equals(guestId) && shop.Get<ShopVisitQueue>().Count == waiting.Count - 1,
                "bell serves the admitted visitor even after their qualifying merchandise has been removed");
            Check(shop.TryDismissCustomer() && shop.Get<ShopVisitQueue>().TryCallNext() && shop.Get<ShopDialogueHistory>().Entries.Any(),
                "recorder receives the next visitor's greeting");
            using var copy = GameRun.Restore(dayQueue.SaveData(),content);
            copy.Mount(runtime); copy.Shop.Mount(runtime);
            Check(JToken.DeepEquals(shop.SaveData()["waiting"],copy.Shop.SaveData()["waiting"]) &&
                copy.Shop.Get<ShopDialogueHistory>().Entries.SequenceEqual(shop.Get<ShopDialogueHistory>().Entries), "mid-day restore retains the queue and does not replay recorded speech");
            var packet = content.ItemFactory.Create(Id("item/packet_red_cigarette"));
            try
            {
                packet.Get<ICigaretteMarkings>().SetMarks(1,0,0,0,true);
                string unmarkedName = packet.DisplayName;
                long unmarkedValue = packet.UnitValue;
                packet.Get<IAuthenticityLabel>().Relabel(false);
                Check(packet.UnitValue < unmarkedValue && packet.DisplayName != unmarkedName,
                    "exposing a counterfeit updates its display name and resale value");
            }
            finally { packet.Destroy(); }
        }
        using (var marked = Start("apprentice", true, "known_snitch", "narcotic_addiction", "sawyer_crew", "tapehead"))
        using (var limited = Start("apprentice", true, "maimed", "banned_commissary"))
        {
            var a = marked.Player;
            var b = limited.Player;
            var cleaner = content.Shop.Results.Get(BuiltInFlows.NightServices).Single(s => s.Id.Id == "janitorial");
            Check(cleaner.Available.Value(marked.Shop) && cleaner.Cost.Value(marked.Shop) == 0 &&
                cleaner.Cost.Value(limited.Shop) > 0, "membership grants free janitorial service to its holder");
            Check(a.Get<PlayerProperties>().Get(ShopPlayerProperties.CanScavenge) && !b.Get<PlayerProperties>().Get(ShopPlayerProperties.CanScavenge) &&
                a.Get<PlayerProperties>().Get(ShopPlayerProperties.CommissaryAccess) && !b.Get<PlayerProperties>().Get(ShopPlayerProperties.CommissaryAccess),
                "maimed and banned commissary apply only to the selected player");
            var faction = Id("faction/revolution");
            double reputation = a.Get<PlayerReputation>().ForFaction(faction).Amount;
            Check(!a.Get<PlayerProperties>().Get(ShopPlayerProperties.PostedFugitivesVisit) &&
                reputation < b.Get<PlayerReputation>().ForFaction(faction).Amount &&
                a.Get<PlayerReputation>().ForFaction(Id("faction/black_market")).Amount < b.Get<PlayerReputation>().ForFaction(Id("faction/black_market")).Amount,
                "known snitch lowers faction reputation and disables wanted visitors");
            var tapes = marked.Shop.GetGrid(ShopArea.CassetteStorage).Placed.Select(p => p.Item).ToArray();
            Check(tapes.Length > limited.Shop.GetGrid(ShopArea.CassetteStorage).Placed.Count() &&
                tapes.All(t => t.Get<IItemCondition>().Shabby) && a.Inventory.Placed.Any(p => p.Item.Definition.Id.Id == "pink_injector"),
                "the selected perks grant shabby tapes and an injector");
            int lastUse = a.Get<PlayerProperties>().Get(ShopPlayerProperties.DaysSinceNarcoticUse);
            a.AdvanceDay();
            int elapsed = a.Get<PlayerProperties>().Get(ShopPlayerProperties.DaysSinceNarcoticUse);
            using var loaded = GameRun.Restore(marked.SaveData(), content);
            Check(elapsed == lastUse + 1 && loaded.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.DaysSinceNarcoticUse) == elapsed &&
                loaded.Shop.GetGrid(ShopArea.CassetteStorage).Placed.Count() == tapes.Length &&
                loaded.Player.Get<PlayerReputation>().ForFaction(faction).Amount == reputation, "restore without replaying grants");
            var waste = content.ItemFactory.Create(Id("item/water_test_strip"));
            var exempt = content.ItemFactory.Create(Id("item/water_tablet"));
            var trash = marked.Shop.GetGrid(ShopArea.Trash);
            exempt.Categories.Set(content.Categories.Get(Id("category/hazardous_waste")), true);
            Check(trash.Place(waste, 0, 0) && trash.Place(exempt, 2, 0), "prepare ordinary and retained waste");
            cleaner.Resolve.Value(marked.Shop, true);
            Check(waste.Lifecycle == ItemLifecycle.Destroyed && trash.Contains(exempt) && marked.Shop.Get<ShopAttraction>().GarbageLevel == 0,
                "janitorial collection removes only eligible trash");
            Check(a.Get<PlayerPerks>().TryRemove(Id("perk/narcotic_addiction")) && b.Get<PlayerPerks>().TryRemove(Id("perk/maimed")), "detach selected perks");
            a.AdvanceDay();
            Check(a.Get<PlayerProperties>().Get(ShopPlayerProperties.DaysSinceNarcoticUse) == elapsed &&
                b.Get<PlayerProperties>().Get(ShopPlayerProperties.CanScavenge), "detach removes only the holder's effect and daily callback");
        }
        using (var debug = Start("water_merchant", true))
        {
            var shop = debug.Shop;
            debug.Mount(runtime); shop.Mount(runtime);
            var console = new ShopConsoleCommands(shop, runtime);
            var initialRate = runtime.Loop.TargetTicksPerSecond;
            console.Execute("/tick set 25", null);
            console.Execute("/tick pause", null);
            console.Execute("/tick step 2", null);
            Check(runtime.Loop.TargetTicksPerSecond == 25 && runtime.Loop.IsPaused, "console controls the runtime clock");
            console.Execute("/tick resume", null);
            try { console.Execute("/debug show stats", null); throw new Exception("Expected the absent display to be reported."); }
            catch (InvalidOperationException error) { Check(error.Message.Contains("statistics display"), "an independent shop runs without a debug display"); }
            var stats = new ProbablyOverhaul.Diagnostics.RuntimeStatsDisplay(runtime);
            runtime.Set(stats);
            console.Execute("/debug show stats FPS,TPS", null);
            console.Execute("/debug hide stats fps", null);
            Check(stats.Visible == ProbablyOverhaul.Diagnostics.RuntimeStat.TPS && !runtime.Loop.IsPaused, "select individual graph series");
            runtime.Loop.SetTickRate(initialRate);
            console.Execute("/give water_jug {\"this\":{\"UnitValue\":100},\"ILiquidContainer\":{\"IGameLiquid\":{\"components\":{\"ps::liquid/water\":\"100mL\"}}}}", null);
            var granted = shop.Storage.Placed.Select(p => p.Item).Single(i => i.Definition.Id.Equals(Id("item/water_jug")) && i.UnitValue == 100);
            Check(granted.Get<ILiquidContainer>().Contents.Volume == 100000 && console.Execute("/data", granted).Contains("100000"), "give and inspect nested liquid state");
            var box = shop.Storage.Placed.First(p => p.Item.Definition.Id.Id == "water_tablet_container").Item;
            var strips = shop.Storage.Placed.First(p => p.Item.Definition.Id.Id == "water_test_container").Item;
            var target = new ShopWindowTarget(ShopArea.Storage, granted);
            ShopWindowTarget Child(IGameItem holder, out IItemStorageAccess slots)
            {
                slots = holder.Get<IItemStorageAccess>();
                int slot = slots.NextExport();
                return new ShopWindowTarget(new ShopWindowTarget(ShopArea.Storage, holder), slots, slot, slots.GetSlot(slot).Item);
            }
            var dose = Child(box, out var doses);
            var chlorine = content.Chemicals.Get(Id("chemical/chlorine"));
            var sample = granted.Get<ILiquidContainer>();
            var originalChlorine = sample.Contents.GetAmount(chlorine);
            Check(shop.Get<ShopItemActions>().DropOn(dose, target) == ItemDropResult.Accept && !dose.IsPresent(shop) &&
                sample.Contents.GetAmount(chlorine) > originalChlorine, "drop a tablet straight from the box into a jug");
            var strip = Child(strips, out _);
            Check(shop.Get<ShopItemActions>().TryUseOn(strip, target) && strip.IsPresent(shop) && strip.Item.Get<IWaterTestStrip>().PurityBasisPoints == WaterStock.Purity(sample.Contents) &&
                ItemWindows.Build(strip.Item) is ItemDocumentWindow reading && reading.PageSet.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("ps::document/water_test_result")), "used strip stays in its slot and opens the measured result");
            int count = shop.Storage.Placed.Count();
            try { console.Execute("/give water_jug 2 {\"this\":{\"Missing\":5}}", null); throw new InvalidOperationException("Accepted missing field"); }
            catch (FormatException error) { Check(error.Message.Contains("Missing") && shop.Storage.Placed.Count() == count, "failed give identifies field and grants nothing"); }
            console.Execute("/setMoney 321", null);
            console.Execute("/createCalendarEvent 6 fixture", null);
            using (var copy = GameRun.Restore(debug.SaveData(), content))
                Check(copy.Player.Get<IPlayerWallet>().Balance == 321 && copy.Shop.Get<ShopCalendar>().CalendarNotes(6).Contains("fixture"), "command changes survive in-memory restore");
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            CloseBusiness(shop);
            using (var outing = GameRun.Restore(debug.SaveData(), content))
            {
                outing.Mount(runtime); outing.Shop.Mount(runtime);
                var dump = Id("outside_destination/dumping_ground");
                var carry = outing.Player.Get<PlayerCarryInventory>();
                var bag = content.ItemFactory.Create(Id("item/fanny_pack"));
                var tablet = content.ItemFactory.Create(Id("item/water_tablet"));
                var other = shop.Player.Get<PlayerCarryInventory>();
                var otherBag = content.ItemFactory.Create(Id("item/fanny_pack"));
                Check(((IItemOverflowDestination)shop.Counter).TryPlaceOverflow(otherBag), "second player's backpack is in their own inventory");
                Check(bag.Get<IItemStorageAccess>().TryPutItem(tablet, 0) && ((IItemOverflowDestination)outing.Shop.Counter).TryPlaceOverflow(bag), "pack a real item inside the selected bag");
                Check(outing.Shop.Get<ShopTravel>().GetTravelBackpacks().Contains(bag) && !outing.Shop.Get<ShopTravel>().GetTravelBackpacks().Contains(otherBag) &&
                    !outing.Shop.Get<ShopTravel>().TryTravelTo(dump, otherBag) && !outing.Shop.Get<ShopTravel>().IsOutside, "cannot travel with another player's bag");
                var original = outing.Shop.Counter.Position(bag);
                try
                {
                    outing.Shop.Get<ShopTravel>().TryTravelTo(ResourceId.Parse("test::outside_destination/failed_entry"), bag);
                    throw new InvalidOperationException("Destination callback did not execute");
                }
                catch (ApplicationException) { }
                Check(!outing.Shop.Get<ShopTravel>().IsOutside && outing.Shop.Get<ShopTravel>().CanOpenTransit && carry[CarrySlot.Backpack] == null &&
                    outing.Shop.Counter.Position(bag).OriginIndex == original.OriginIndex, "failed arrival restores the same bag to its original position and refunds the outing");
                var left = content.ItemFactory.Create(Id("item/water_test_strip"));
                var right = content.ItemFactory.Create(Id("item/water_tablet"));
                Check(carry.TryEquip(CarrySlot.LeftHand, left) && carry.TryEquip(CarrySlot.RightHand, right), "separate left and right hand positions");
                Check(outing.Shop.Get<ShopTravel>().TryTravelTo(dump, bag) && carry[CarrySlot.Backpack] == bag && !outing.Shop.Counter.Contains(bag) &&
                    other[CarrySlot.LeftHand] == null && other[CarrySlot.Backpack] == null && !shop.Get<ShopTravel>().IsOutside, "move the same bag and isolate both travellers");
                using var atDump = GameRun.Restore(outing.SaveData(), content);
                atDump.Mount(runtime); atDump.Shop.Mount(runtime);
                var visits = atDump.Shop.Get<IShopRunStatistics>().Snapshot();
                Check(visits.Visits(dump) == 1 && visits.VisitsByLocation.Count == 1 && shop.Get<IShopRunStatistics>().Snapshot().Visits(dump) == 0,
                    "count only successful departures and preserve each store's visits across an outside save");
                var restoredBag = atDump.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack];
                var restoredLeft = atDump.Player.Get<PlayerCarryInventory>()[CarrySlot.LeftHand];
                var restoredRight = atDump.Player.Get<PlayerCarryInventory>()[CarrySlot.RightHand];
                Check(restoredBag.Get<IItemContents>().ContainedItems.Single().Definition.Id.Equals(tablet.Definition.Id) &&
                    restoredLeft.Definition.Id.Equals(left.Definition.Id) && restoredRight.Definition.Id.Equals(right.Definition.Id),
                    "all three positions and nested contents survive restoring outside");
                Check(atDump.Shop.Get<ShopTravel>().TryReturnFromOutside() && !atDump.Shop.Get<ShopTravel>().CanOpenTransit && !atDump.Shop.Get<ShopTravel>().TryTravelTo(dump),
                    "return after loading outside spends this night's visit");
                Check(atDump.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack] == null && atDump.Shop.OwnedItems().Contains(restoredBag) &&
                    atDump.Shop.OwnedItems().Contains(restoredLeft) && atDump.Shop.OwnedItems().Contains(restoredRight), "return all three carried instances once");
                atDump.Shop.EndDay();
                Check(atDump.Shop.Get<IShopRunStatistics>().Snapshot().Visits(dump) == 1, "return and day advancement do not add another visit");
                Check(atDump.Shop.Get<ShopTravel>().WentOutLastNight, "apply the attendance modifier the next day");
            }
            debug.Player.Get<ProbablyOverhaul.Scavenging.IScavengingInjuries>().Injure(11);
            using var graft = content.ItemFactory.Create(Id("item/tilapia_skin_graft"));
            Check(graft.Get<ProbablyOverhaul.Gameplay.IPlayerItemUse>().CanUse(debug.Player), "a fish skin graft can dress an open wound");
            using var roe = content.ItemFactory.Create(Id("item/graft_tilapia_roe"));
            var treatment = roe.Get<ProbablyOverhaul.Gameplay.IPlayerItemUse>();
            var eggs = roe.Get<ProbablyOverhaul.Agriculture.FishStock>().State;
            eggs.Fertilized = true;
            Check(!treatment.CanUse(debug.Player) && !treatment.TryUse(debug.Player), "fertilized graft roe remains intact");
            eggs.Fertilized = false;
            Check(treatment.TryUse(debug.Player) && debug.Player.Get<PlayerProperties>().GetOrDefault(ProbablyOverhaul.Scavenging.ScavengingInjuries.Condition).Severity == 8,
                "unfertilized graft roe treats this player");
            var wound = debug.Player.Get<PlayerProperties>().GetProperty(ProbablyOverhaul.Scavenging.ScavengingInjuries.Condition);
            wound.SetModifier(roe, default);
            shop.EndDay();
            Check(wound.Value.Severity == 0 && wound.BaseValue.Severity == 4, "a temporary override leaves underlying overnight recovery active");
            wound.RemoveModifier(roe);
            Check(debug.Player.Get<PlayerProperties>().GetOrDefault(ProbablyOverhaul.Scavenging.ScavengingInjuries.Condition).Severity == 4 &&
                shop.Get<ShopNightServices>().NightReportLines().Contains(shop.Texts.Bind(Id("night_report/wounds"), "mobility_regained").Value),
                "the registered injury provider heals once and issues the matching night report");
            debug.Shop.GetMarket().Restore(null,debug.Day,shop.Catalog);
            Check(!shop.Get<ShopStorefront>().IsShutterOpen && shop.Get<ShopVisitQueue>().Count == 0, "night settlement leaves the next morning's queue ungenerated");
        }
        JObject snapshot;

        using (var bills = Start("apprentice"))
        {
            bills.Mount(runtime); bills.Shop.Mount(runtime);
            var shop = bills.Shop;
            var calendar = shop.GetMarket();
            void SetMarket(bool blackout) => calendar.Restore(new JObject
            {
                ["entries"] = blackout ? new JArray(new JObject
                {
                    ["id"] = "ps::market_event/stationWideBlackout", ["start"] = shop.Day, ["end"] = shop.Day
                }) : new JArray()
            }, shop.Day, shop.Catalog);
            long PowerQuote() => shop.Get<ShopNightServices>().QuoteNightServices(true, out _)
                .Single(line => line.Service.Id.Equals(Id("store_service/power"))).Cost;
            SetMarket(false);
            var regularPrice = PowerQuote();
            Check(!calendar.GridPowerInterrupted && regularPrice > 0, "available grid power has a positive bill");
            SetMarket(true);
            var blackoutPrice = PowerQuote();
            Check(calendar.GridPowerInterrupted && blackoutPrice == 0, "a blackout removes the grid charge");
        }

        void CloseBusiness(ShopSession shop)
        {
            for (int i = 0; !shop.Get<ShopStorefront>().CanCloseShutter; i++)
            {
                Check(i < 128, "required visits must allow closing in finitely many steps");
                if (shop.CurrentVisit == null) Check(shop.Get<ShopVisitQueue>().TryCallNext(), "a required visitor prevents closing");
                else if (!shop.TryDismissCustomer()) Talk(shop);
            }
            shop.Get<ShopStorefront>().SetShutterOpen(false);
        }

        using (var rentRun = Start("apprentice", true))
        {
            rentRun.Mount(runtime); rentRun.Shop.Mount(runtime);
            rentRun.Shop.SetConsoleDay(rentRun.Shop.GetLease().DueDay);
            Check(!rentRun.Shop.CanEndDay && rentRun.Shop.GetLease().AmountDue > 0, "an outstanding rent payment blocks the next day");
            rentRun.Shop.Get<ShopStorefront>().SetShutterOpen(true);
            FindLandlord(rentRun.Shop);
            snapshot = rentRun.SaveData();
        }
        void FindLandlord(ShopSession shop)
        {
            while (shop.Get<ShopVisitQueue>().TryCallNext())
            {
                if (shop.CurrentVisit.Customer.Id == "landlord") return;
                if (!shop.TryDismissCustomer()) Talk(shop);
            }
            throw new InvalidOperationException("Landlord not in the due day's queue.");
        }
        using (var paid = GameRun.Restore(snapshot, content))
        {
            paid.Mount(runtime); paid.Shop.Mount(runtime);
            var lease = paid.Shop.GetLease();
            long due = lease.AmountDue;
            int collectionDay = paid.Day;
            paid.Player.Get<IPlayerWallet>().Add(due);
            long initialCredits = paid.Player.Get<IPlayerWallet>().Balance;
            Check(paid.Shop.Get<DialogueSession>().Choose(0) && paid.Player.Get<IPlayerWallet>().Balance == initialCredits - due && lease.DueDay > collectionDay, "pay rent from the restored dialogue");
            Talk(paid.Shop); paid.Shop.Get<ShopStorefront>().SetShutterOpen(false); paid.Shop.EndDay();
            Check(paid.Day == collectionDay + 1 && lease.Arrears == 0 && lease.WeeklyRent >= due, "following rent period");
        }
        using (var missed = GameRun.Restore(snapshot, content))
        {
            missed.Mount(runtime); missed.Shop.Mount(runtime);
            long initialCredits = missed.Player.Get<IPlayerWallet>().Balance, due = missed.Shop.GetLease().AmountDue;
            Check(missed.Shop.Get<DialogueSession>().Choose(1) && missed.Shop.GetLease().Arrears == due && missed.Player.Get<IPlayerWallet>().Balance == initialCredits, "first deferral uses landlord grace");
            Talk(missed.Shop);
            missed.Shop.SetConsoleDay(missed.Shop.GetLease().DueDay);
            missed.Shop.Get<ShopStorefront>().SetShutterOpen(true);
            FindLandlord(missed.Shop);
            Check(missed.Shop.Get<DialogueSession>().Choose(1), "decline second rent");
            Talk(missed.Shop);
            using var closed = GameRun.Restore(missed.SaveData(), content);
            Check(closed.Get<RunOutcome>().Ending == "rent" && !missed.Shop.CanEndDay && !missed.Shop.Get<ShopVisitQueue>().TryCallNext(), "eviction survives restore and ends business");
        }

        int remainingStrips, remainingPurifierCharge, installedUpgrades, remainingPrintCharge;
        var benchSetup = new NewGameSetup(content.NewGame, content.Perks, false);
        Check(benchSetup.TrySelectScenario(OpeningTradeChecks.WaterBench), "select the controlled water inventory");
        benchSetup.SelectDifficulty(Id("difficulty/normal"));
        using (var run = GameRun.Create(benchSetup.CreateRequest(), content))
        {
            var shop = run.Shop;
            var grid = run.Player.Inventory;
            var jug = Find(grid, "water_jug");
            Check(jug.Item.DisplayName == "Localized water jug", "opening jug resolves the game's item name for its tooltip");
            var sample = jug.Item.Get<ILiquidContainer>().Contents;
            var water = content.Chemicals.Get(Id("chemical/water"));
            var initialPurity = sample.GetAmount(water) * 10000L / sample.Volume;
            var kit = Find(grid, "water_test_container");
            var tablets = Find(grid, "water_tablet_container").Item.Get<IItemContents>();
            Check(kit.Item.Get<IItemStorageAccess>().FindInput(tablets.ContainedItems.First()) < 0, "strip case refuses a tablet");
            var stripPanel = kit.Item.Get<IItemInventoryPanel>();
            run.Mount(runtime); shop.Mount(runtime);
            var chosenStrip = kit.Item.Get<IItemContents>().ContainedItems.Last();
            int kitRevision = stripPanel.Revision;
            Check(stripPanel.TryGetPlacement(chosenStrip, out var stripPlace) &&
                shop.Get<ShopItemActions>().TryEject(ShopArea.Storage, kit.OriginIndex % grid.Width, kit.OriginIndex / grid.Width, stripPlace.MainIndex,
                    ShopArea.Storage, 7 * grid.Width) && grid.GetItem(0,7) == chosenStrip && kitRevision != stripPanel.Revision,
                "drag a specific strip from the kit to an exact cell");
            var storage = new InventorySurface(shop, ShopArea.Storage);
            var inner = new InventorySurface(shop, new ShopWindowTarget(ShopArea.Storage, kit.Item), stripPanel, kit.Item.Get<IItemStorageAccess>(), 0);
            var neighbor = inner.At(0,0);
            var selectedStrip = new HashSet<IGameItem> { neighbor };
            int vacant = stripPlace.OriginIndex;
            Check(shop.TryPlaceSelection(inner, inner, selectedStrip, default, vacant, 0) &&
                inner.At(vacant,0) == neighbor && inner.At(vacant,1) == neighbor && inner.At(0,0) == null,
                "move a strip from one column to another inside the actual test kit");
            Check(!shop.TryPlaceSelection(inner, inner, selectedStrip, default, 1-vacant, 0) && inner.At(vacant,0) == neighbor,
                "an occupied destination preserves the original two-cell strip");
            Check(shop.TryPlaceSelection(inner, inner, selectedStrip, default, -vacant,0), "restore the first column");
            var loose = new HashSet<IGameItem> { chosenStrip };
            Check(shop.TryPlaceSelection(storage,inner,loose,default,vacant,-7) &&
                shop.TryPlaceSelection(inner, storage, loose, default,-vacant,7), "placed strip round-trips between counter and specific kit slot");
            bool Drop(SlotPlacement from, SlotPlacement to) => shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, from.OriginIndex % grid.Width, from.OriginIndex / grid.Width,
                ShopArea.Storage, to.OriginIndex % grid.Width, to.OriginIndex / grid.Width);
            var strip = Find(grid, "water_test_strip");
            Check(Drop(strip, jug) && strip.Item.Get<IWaterTestStrip>().PurityBasisPoints == initialPurity && !Drop(strip, jug), "one reading per physical strip");
            var tool = Find(grid, "portable_water_purifier");
            var purifying = tool.Item.Get<IPortablePurifier>();
            int initialCharge = purifying.Remaining;
            Check(Drop(tool, jug) && purifying.Remaining < initialCharge && !Drop(tool, jug) &&
                WaterStock.Purity(jug.Item.Get<ILiquidContainer>().Contents) > initialPurity,
                "purifying the sample spends charge, increases purity and refuses repeat treatment");
            var pitcher = Find(grid, "water_pitcher");
            var fullBottle = grid.Placed.Single(p => p.Item.Definition.Id.Id == "large_bottled_water" && p.Item.Get<ILiquidContainer>().Contents.Volume > 0);
            var sources = new HashSet<IGameItem> { jug.Item, fullBottle.Item };
            long pitcherCapacity = pitcher.Item.Get<ILiquidCapacity>().Microlitres;
            long beforePour = sources.Sum(i => i.Get<ILiquidContainer>().Contents.Volume);
            Check(shop.DropSelection(ShopArea.Storage, sources, ShopArea.Storage, pitcher.MainIndex) == 2 &&
                pitcher.Item.Get<ILiquidContainer>().Contents.Volume == pitcherCapacity && fullBottle.Item.Get<ILiquidContainer>().Contents.Volume == 0 &&
                sources.Sum(i => i.Get<ILiquidContainer>().Contents.Volume) == beforePour - pitcherCapacity &&
                sources.All(grid.Contains), "two bottles pour in grid order until the pitcher fills, retaining the bottles and surplus");
            Check(shop.DropSelection(ShopArea.Storage, sources, ShopArea.Storage, pitcher.MainIndex) == 0 &&
                shop.DropSelection(ShopArea.Storage, sources, ShopArea.Storage, jug.MainIndex) == 0, "full and selected targets leave the group alone");
            var printer = Find(grid, "bottle_printer");
            int x = printer.OriginIndex % grid.Width, y = printer.OriginIndex / grid.Width;
            var cell = printer.Item.Get<IItemMachine>().GetSlot(0).Item.Get<IItemPower>();
            var panel = printer.Item.Get<IItemInventoryPanel>();
            var machine = printer.Item.Get<IItemMachine>();
            int firstOutput = panel.Region(1).Start;
            var equipped = machine.GetSlot(0).Item;
            var spare = content.ItemFactory.Create(equipped.Definition.Id);

            var receiver = printer.Item.Get<IItemPutReceiver>();
            var destination = new InventorySurface(shop, new ShopWindowTarget(ShopArea.Storage, printer.Item),
                panel, receiver, 0);
            var request = new SlotPutRequest(spare, 0);
            var spareShape = spare.Get<IItemShape>();
            spareShape.Rotation = 1;
            int bottom = grid.Height - 1;
            int edge = Enumerable.Range(0,grid.Width-1).First(col => grid.CanPlace(spare,col,bottom));
            Check(grid.Place(spare, edge, bottom) && !shop.PreviewExchange(storage, destination, spare, 0).Accepted &&
                !shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, edge, bottom, ShopArea.Storage, x, y, 0) &&
                ReferenceEquals(grid.GetItem(edge,bottom), spare) && ReferenceEquals(machine.GetSlot(0).Item, equipped),
                "reject an exchange whose upright old battery cannot fit the last row");
            Check(grid.Export(spare), "retrieve the rejected spare");
            spareShape.Rotation = 0;
            Check(grid.Place(spare, 12, 8), "prepare an independent battery in player storage");
            Check(ReferenceEquals(receiver.PreviewPut(request).ReturnedItem, equipped) &&
                shop.PreviewExchange(storage, destination, spare, 0).Accepted && grid.Contains(spare) &&
                ReferenceEquals(machine.GetSlot(0).Item, equipped), "preview preserves both batteries and their owners");
            var trays = (BottleTrays)receiver;
            trays.Busy = true;
            Check(!shop.TryPlaceSelection(storage, destination, new HashSet<IGameItem> { spare }, default, 0, 0) &&
                grid.Contains(spare) && ReferenceEquals(machine.GetSlot(0).Item, equipped), "commit rechecks locked socket");
            trays.Busy = false;
            Check(shop.TryPlaceSelection(storage, destination, new HashSet<IGameItem> { spare }, default, 0, 0) &&
                ReferenceEquals(grid.GetItem(12, 8), equipped) && ReferenceEquals(machine.GetSlot(0).Item, spare),
                "drag exchanges actual instances");
            Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 12, 8, ShopArea.Storage, x, y, 0) &&
                ReferenceEquals(grid.GetItem(12,8), spare) && ReferenceEquals(machine.GetSlot(0).Item, equipped),
                "explicit drop exchanges them back");
            Check(grid.Export(spare), "remove test spare");
            spare.Destroy();
            int beforePrint = panel.Revision;
            int charge = cell.Available;
            Check(shop.Get<ShopItemActions>().TryExecuteCommand(ShopArea.Storage, x, y, 0) && cell.Available < charge && panel.Revision != beforePrint,
                "printing through the panel charges the equipped cell and refreshes the tray");
            var output = machine.GetSlot(firstOutput).Item;
            Check(output?.Definition.Id.Id == "small_bottled_water" &&
                shop.Get<ShopItemActions>().TryEject(ShopArea.Storage, x, y, firstOutput, ShopArea.Storage, 7 * grid.Width + 3) &&
                grid.GetItem(3,7) == output && machine.GetSlot(firstOutput).Item == null,
                "the visible printed bottle can be taken from its exact output cell");
            var recipes = content.Results.Get(BuiltInFlows.BottlePrinterRecipes)
                .OrderBy(r => r.RequiredUpgrades).ThenBy(r => r.SortOrder).ThenBy(r => r.Id.FullId, StringComparer.Ordinal).ToArray();
            var firmware = printer.Item.Get<IBottlePrinter>();
            int next = Array.FindIndex(recipes, recipe => recipe.RequiredUpgrades > firmware.Upgrades);
            Check(next >= 0 && !shop.Get<ShopItemActions>().TryExecuteCommand(ShopArea.Storage, x, y, next), "the locked recipe cannot run");
            while (firmware.Upgrades < recipes[next].RequiredUpgrades)
            {
                int level = firmware.Upgrades;
                var part = content.ItemFactory.Create(Id("item/common_electronic"));
                Check(grid.Place(part, 12, 8) && Drop(grid.Position(part), printer) && firmware.Upgrades > level,
                    "each accepted upgrade advances the printer");
            }
            charge = cell.Available;
            Check(shop.Get<ShopItemActions>().TryExecuteCommand(ShopArea.Storage, x, y, next) && charge - cell.Available == recipes[next].PowerCost,
                "reaching the selected recipe's threshold allows printing at the registered cost");
            remainingStrips = kit.Item.Get<IItemContents>().ContainedItems.Count();
            remainingPurifierCharge = purifying.Remaining;
            installedUpgrades = firmware.Upgrades;
            remainingPrintCharge = cell.Available;
            snapshot = run.SaveData();
        }
        using (var restored = GameRun.Restore(snapshot, content))
        {
            var grid = restored.Player.Inventory;
            Check(Find(grid, "water_test_container").Item.Get<IItemContents>().ContainedItems.Count() == remainingStrips &&
                Find(grid, "water_test_strip").Item.Get<IWaterTestStrip>().PurityBasisPoints.HasValue &&
                Find(grid, "portable_water_purifier").Item.Get<IPortablePurifier>().Remaining == remainingPurifierCharge &&
                Find(grid, "bottle_printer").Item.Get<IBottlePrinter>().Upgrades == installedUpgrades &&
                Find(grid, "bottle_printer").Item.Get<IItemMachine>().GetSlot(0).Item.Get<IItemPower>().Available == remainingPrintCharge, "used equipment survives restore");
        }
        using (var inspection = Start("water_merchant"))
        {
            var shop = inspection.Shop;
            var grid = inspection.Player.Inventory;
            inspection.Mount(runtime); shop.Mount(runtime);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(OpeningTradeChecks.Merchant),next:true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Equals(OpeningTradeChecks.Merchant), "call the inspection supplier");
            var water = content.Chemicals.Get(Id("chemical/water"));
            Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(Id("item/bottled_water"), 5, it => it.Get<ILiquidContainer>().SetAmount(water, 100000)), "supplier presents a bottle");
            var kit = Find(grid, "water_test_container");
            Check(shop.Get<ShopItemActions>().TryEject(ShopArea.Storage, kit.OriginIndex % grid.Width, kit.OriginIndex / grid.Width), "take a strip for inspection");
            var strip = Find(grid, "water_test_strip");
            var bottle = Find(shop.FrontCounter, "bottled_water");
            bool Apply(SlotPlacement tool) => shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, tool.OriginIndex % grid.Width, tool.OriginIndex / grid.Width,
                ShopArea.FrontCounter, bottle.OriginIndex % shop.FrontCounter.Width, bottle.OriginIndex / shop.FrontCounter.Width);
            Check(Apply(strip) && strip.Item.Get<IWaterTestStrip>().PurityBasisPoints == 10000 &&
                !Apply(Find(grid, "portable_water_purifier")) && VisitTradeStock.Contains(shop.CurrentVisit, bottle.Item), "inspect consigned stock and preserve ownership");
        }
        using (var run = Start("apprentice"))
        {
            var shop = run.Shop;
            var grid = run.Player.Inventory;
            var bay = Find(grid, "storage_bay");
            var storageSlots = bay.Item.Get<IItemStorageAccess>();
            using var printer = content.ItemFactory.Create(Id("item/bottle_printer"));
            using (var satchel = content.ItemFactory.Create(Id("item/satchel")))
            using (var extraBay = content.ItemFactory.Create(Id("item/storage_bay")))
            using (var smuggler = content.ItemFactory.Create(Id("item/smuggler_bay")))
            using (var cage = content.ItemFactory.Create(Id("item/animal_cage")))
            using (var hyperBay = content.ItemFactory.Create(Id("item/hypertech_bay")))
            using (var toolbox = content.ItemFactory.Create(Id("item/toolbox")))
            using (var trap = content.ItemFactory.Create(Id("item/mouse_trap")))
            using (var chemBay = content.ItemFactory.Create(Id("item/storage_bay_chem")))
            using (var purifier = content.ItemFactory.Create(Id("item/water_purifier")))
            {
                Check(storageSlots.FindInput(printer) < 0 && storageSlots.FindInput(satchel) < 0 && storageSlots.FindInput(extraBay) < 0,
                    "storage_bay rejects machines, backpacks, and other storage bays");
                Check(storageSlots.FindInput(toolbox) >= 0 && storageSlots.FindInput(trap) >= 0,
                    "storage_bay accepts nestable devices matching upstream");
                var satchelSlots = satchel.Get<IItemStorageAccess>();
                Check(satchelSlots.FindInput(extraBay) < 0 && satchelSlots.FindInput(printer) < 0 && satchelSlots.FindInput(toolbox) >= 0,
                    "backpacks reject storage bays and machines while allowing nestable devices");
                var smugglerSlots = smuggler.Get<IItemStorageAccess>();
                Check(smugglerSlots.FindInput(extraBay) < 0 && smugglerSlots.FindInput(satchel) < 0 && smugglerSlots.FindInput(cage) < 0,
                    "smuggler_bay rejects storage bays, backpacks, and animal cages");
                var hyperSlots = hyperBay.Get<IItemStorageAccess>();
                Check(hyperSlots.FindInput(printer) >= 0 && hyperSlots.FindInput(satchel) < 0 && hyperSlots.FindInput(extraBay) < 0,
                    "hypertech_bay accepts machines while rejecting backpacks and other storage bays");
                Check(chemBay.Get<IItemStorageAccess>().FindInput(purifier) < 0,
                    "specialized storage bays enforce base container nesting rules");
            }
            using var machineBay = content.ItemFactory.Create(Id("item/machine_bay"));
            Check(grid.PlaceInFirstSpace(machineBay), "place machine_bay in shop storage");
            var machinePlacement = grid.Position(machineBay);
            var outer = new ShopWindowTarget(ShopArea.Storage, machineBay);
            var baySlots = machineBay.Get<IItemStorageAccess>();
            int slot = baySlots.FindInput(printer);
            Check(slot >= 0 && baySlots.TryPutItem(printer, slot), "place printer inside the machine bay");
            var target = new ShopWindowTarget(outer, baySlots, slot, printer);
            var controls = ((ItemInventoryWindow)ItemWindows.Build(printer)).Commands;
            run.Mount(runtime); shop.Mount(runtime);
            const ShopArea area = ShopArea.Storage;
            int x = machinePlacement.MainIndex % grid.Width, y = machinePlacement.MainIndex / grid.Width;
            using var cell = content.ItemFactory.Create(Id("item/energy_credit"));
            Check(grid.Place(cell, 12, 8), "place cell for the nested printer");
            Check(shop.Get<ShopItemActions>().DropOn(new ShopWindowTarget(area, cell), target, 0) == ItemDropResult.Accept, "insert cell through the nested window");
            Check(shop.Get<ShopItemActions>().TryExecutePanelCommand(target, controls, 0), "execute the nested printer's command");
            var printed = printer.Get<IItemMachine>().GetSlot(1).Item;
            Check(printed?.Definition.Id.Id == "small_bottled_water" && shop.Get<ShopItemActions>().TryEject(area, x, y, 1, ShopArea.Counter, null, target) &&
                shop.GetGrid(ShopArea.Counter).Contains(printed), "take the actual child printer's output to the counter");
            Check(shop.Get<ShopItemActions>().DropOn(outer, target, 0) == ItemDropResult.Reject, "a window cannot receive its own ancestor");
            Check(baySlots.TryExportItem(slot, out var removed) && removed == printer &&
                !shop.Get<ShopItemActions>().CanOpenWindow(target) && !shop.Get<ShopItemActions>().TryExecutePanelCommand(target, controls, 0),
                "removing a nested item revokes the old window's access");
        }
        using (var jug = content.ItemFactory.Create(Id("item/water_jug")))
        {
            var container = jug.Get<ILiquidContainer>();
            var waterChem = container.Contents.Catalog.Get(Id("chemical/water"));
            void FillMl(int ml)
            {
                var next = new GameLiquid(container.Contents.Catalog);
                next.SetAmount(waterChem, ml * 1000);
                container.SetContents(next);
            }
            FillMl(1000);
            var rows = new ProbablyOverhaul.Unity.ShopItemInfoRows();
            Check(rows.Read(jug, ItemInfoView.Details, force: true, includeItemText: true, unscaledTime: 1.0f) &&
                rows.FormatText().Contains("1000mL", StringComparison.Ordinal), "initial liquid tooltip displays 1000mL");
            FillMl(2000);
            Check(rows.Read(jug, ItemInfoView.Details, includeItemText: true, unscaledTime: 1.02f) &&
                rows.FormatText().Contains("2000mL", StringComparison.Ordinal), "first liquid change after bind updates immediately");
            FillMl(3000);
            Check(!rows.Read(jug, ItemInfoView.Details, includeItemText: true, unscaledTime: 1.05f),
                "rapid consecutive InformationVersion updates are paced within the 0.1s tooltip window");
            Check(rows.Read(jug, ItemInfoView.Details, includeItemText: true, unscaledTime: 1.13f) &&
                rows.FormatText().Contains("3000mL", StringComparison.Ordinal), "settled liquid volume renders once the pacing interval elapses");
        }
        Console.WriteLine("Shop opening and inventory contracts passed.");
    }
}
