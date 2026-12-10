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
        private readonly Random tail;
        internal FixedRoll(int seed,double group,double entry) : this(group,entry) { tail = new Random(seed); }
        public override double NextDouble() => values.Count > 0 ? values.Dequeue() : tail.NextDouble();
        public override int Next(int maxValue) => tail?.Next(maxValue) ?? 0;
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
        content.Load(new ContentMod[] { new BaseGameContent(openingText: BindText), playerRules, new ModuleReadoutChecks() });
        PlayerPropertyChecks.Run(content);
        ModuleReadoutChecks.Verify(content);
        var runtime = new ItemRuntimeContext(bus);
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
            for (int i = 0; i < 20 && shop.Conversation.IsActive; i++)
                Check(shop.Conversation.Advance(), "advance conversation");
            Check(!shop.Conversation.IsActive, "conversation finished");
        }
        void Call(ShopSession shop, string id) => Check(shop.TryCallNextCustomer() && shop.CurrentVisit.Customer.Equals(Id("customer/" + id)), "call " + id);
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
            Check(Find(grid, "sign_water").Item.Get<IShopSign>() != null && !shop.OwnedItems().Any(i => i.Definition.Id.Equals(Id("item/aquascan"))),
                "skipping the introduction gives the water sign and red label printer");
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
            selection.Repeat(second);
            Check(second.Get<IWaterQualityLabel>().DisplayPurity == 9990, "repeat writes the shared label ID");
            Check(device.TryInspect(jug) && ItemWindows.Build(scannerItem) is ItemHostedWindow && stockLabel.DisplayPurity == 9990 &&
                jug.Get<IWaterScanRecord>().LastScan == actual, "scan records the reading without rewriting the claim");
            Check(device.Match(jug,shop) && stockLabel.DisplayPurity == actual && !device.Mismatched(jug), "match uses the actual owned sample");
            var saved = content.ItemFactory.Restore(content.ItemFactory.Save(jug));
            Check(saved.Get<IWaterScanRecord>().LastScan == actual && saved.Get<IWaterQualityLabel>().DisplayPurity == actual, "scan and label survive reload");
            saved.Get<IWaterQualityLabel>().SetLabel(9990,false);
            Check(!device.Match(saved,shop), "scanner only relabels owned goods");
            saved.Get<ILiquidContainer>().SetContents(new GameLiquid(bottle.Contents.Catalog));
            Check(saved.Get<IWaterScanRecord>().LastScan == null, "changing the sample invalidates its last scan");
            var ration = content.ItemFactory.Create(Id("item/water_ration"));
            Check(ration.Get<IItemTargetTool>().TryUseOn(saved) && saved.Get<ILiquidContainer>().Contents.Volume == 750000, "sealed water stock empties into an owned vessel");
            saved.Destroy(); scannerItem.Destroy();
            shop.SetConsoleDay(12);
            shop.SetShutterOpen(true);
            Check(shop.SaveData()["waiting"].Any(v => (string)v["customer"] == Id("customer/inventor").FullId),
                "regular inventor visits after skipping tutorial");
        }
        using (var tutorial = Start("water_merchant"))
        {
            var shop = tutorial.Shop; tutorial.Mount(runtime); shop.Mount(runtime);
            bool Has(string id) => shop.OwnedItems().Any(i => i.Definition.Id.Equals(Id("item/"+id)));
            Check(!Has("labeler") && !Has("sign_water"), "intro starts before either mentor gift");
            shop.SetConsoleDay(4); shop.SetShutterOpen(true);
            Check(Has("labeler") && !Has("sign_water"), "day-four shutter delivers the red printer");
            shop.SetConsoleDay(5);
            using var mentorFirst = shop.GeneratingCustomers.Subscribe(day => day.Enqueue(new ShopVisit(Id("customer/mentor_display_case")), next:true));
            shop.SetShutterOpen(true); Call(shop,"mentor_display_case");
            Check(shop.Conversation.Advance() && shop.Conversation.Advance() && !Has("sign_water") &&
                shop.Conversation.Advance() && Has("sign_water"), "the water sign is delivered at the end of line three");
            Talk(shop); mentorFirst.Dispose();
            shop.SetConsoleDay(8);
            using var inventorFirst = shop.GeneratingCustomers.Subscribe(day => day.Enqueue(new ShopVisit(Id("customer/inventor")), next:true));
            shop.SetShutterOpen(true); Call(shop,"inventor");
            Talk(shop);
            SlotPlacement Browse(string name)
            {
                var id = Id("item/" + name);
                for (int page = 1; page <= shop.MerchantStockPageCount; page++)
                {
                    Check(shop.TryShowMerchantStockPage(page), "open inventor stock page " + page);
                    foreach (var placed in shop.FrontCounter.Placed)
                        if (placed.Item.Definition.Id.Equals(id) && shop.IsCustomerStock(placed.Item)) return placed;
                }
                throw new InvalidOperationException("Missing merchant offer across all pages: " + name);
            }
            var offered = Browse("aquascan");
            var purse = tutorial.Player.Credits;
            Check(shop.TryMove(ShopArea.FrontCounter, offered.OriginIndex % shop.FrontCounter.Width,
                offered.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0) &&
                shop.TryQuoteTrade(offered.Item, out var direction, out long price) && direction == TradeDirection.PlayerBuys &&
                shop.TryTradeAt(offered.Item, direction, price) && tutorial.Player.Credits == purse-price &&
                shop.OwnedItems().Contains(offered.Item), "weigh and buy the same offered instrument");
            var consignment = content.ItemFactory.Create(Id("item/bottled_water"));
            WaterStock.Fill(consignment,3,claim:9990);
            Check(shop.OfferCounterItem(consignment), "merchant offers an incorrectly labelled bottle");
            var instrument = (WaterScanner)offered.Item.Get<IItemInspectionTool>();
            Check(instrument.TryInspect(consignment) && consignment.Get<IWaterQualityLabel>().DisplayPurity == 9990 &&
                !instrument.Match(consignment,shop) && instrument.Confront(consignment,shop) && shop.Conversation.IsActive &&
                consignment.Get<IWaterQualityLabel>().DisplayPurity == WaterStock.Purity(consignment.Get<ILiquidContainer>().Contents),
                "the purchased scanner reads merchant stock and exposes its claim through a confrontation");
        }
        var scanner = content.ItemFactory.Create(Id("item/metal_scanner"));
        for (int upgrade = 0; upgrade < 17; ++upgrade)
        {
            var part = content.ItemFactory.Create(Id("item/common_electronic"));
            Check(scanner.Get<IItemDropTarget>().OnDropItem.Invoke(part, ItemDropPhase.Use) == ItemDropResult.Accept && part.Lifecycle != ItemLifecycle.Alive, "scanner accepts and consumes electronic parts");
        }
        var restoredScanner = content.ItemFactory.Restore(content.ItemFactory.Save(scanner));
        var unusedPart = content.ItemFactory.Create(Id("item/common_electronic"));
        Check(restoredScanner.Get<IScavengingScanner>().ExtraDropPercent == 100 && restoredScanner.UnitValue == 505 &&
            restoredScanner.Get<IItemDropTarget>().OnDropItem.Invoke(unusedPart, ItemDropPhase.Use) != ItemDropResult.Accept && unusedPart.Lifecycle == ItemLifecycle.Alive,
            "scanner cap, rejected material and price persist");
        unusedPart.Destroy(); restoredScanner.Destroy(); scanner.Destroy();

        IGameItem created = null;
        var modPool = new WeightedItemLootTable(new ResourceId("example", "loot_table", "supplies"),
            (1, (factory, _) => throw new Exception("unselected spawn called")),
            (1, (factory, _) => created = factory.Create(Id("item/water_jug"))));
        var dropped = modPool.Roll(content.ItemFactory, new FixedRoll(.75));
        Check(ReferenceEquals(created, dropped), "recipient receives the same instance built by the selected callback");
        dropped.Destroy();
        var junkyard = content.Results.Get(ShopLoot.Tables)[DumpingGroundLoot.Key];
        IGameItem Force(double group, double entry) => junkyard.Roll(content.ItemFactory,new FixedRoll(group,entry));
        var fullBox = Force(.85, .80); // household table starts at .835, strip box is seventh of eight
        Check(fullBox.Definition.Id.Equals(Id("item/water_test_container")) && fullBox.Get<IItemContents>().ContainedItems.Count() == 10,
            "rolled full kit is the normal box instance containing ten real strips");
        fullBox.Destroy();
        var otherBox = Force(.85,.97);
        Check(otherBox.Get<IItemContents>().ContainedItems.Count() == 9 && otherBox.Definition.Id.Equals(Id("item/water_tablet_container")),
            "selected tablet-box constructor fills nine tablets");
        otherBox.Destroy();
        var module = Force(.804,.1);
        Check(module.Definition.Id.Equals(Id("item/system_module_performance")) && module.Get<IItemShape>().Grid.Width == 3,
            "module roll returns an initialized instance from the chosen variant");
        var savedModule = content.ItemFactory.Restore(content.ItemFactory.Save(module));
        Check(savedModule.Get<IItemShape>().Grid.Width == 3 && savedModule.UnitValue == module.UnitValue,"generated module retains shape and price");
        module.Destroy(); savedModule.Destroy();
        foreach (var id in new[] { "cup_noodle","nudka","red_beer","scratcher","welder","crowbar","wire_cutter",
            "screwdriver","glass_shard","module_extractor","turbo_booster" })
        {
            var find = content.ItemFactory.Create(Id("item/"+id));
            Check(find.Get<IItemShape>().Grid.OccupiedCount > 0, "registered salvage "+id);
            find.Destroy();
        }
        var normalDrop = junkyard.Roll(new ItemLootContext(content.ItemFactory,new FixedRoll(115,.804,.1),20,false));
        Check(normalDrop.Get<IModuleAffixes>().Count == 0,"no early affixes");
        var externalDrop = WeightedItemLootTable.ContextItem(normalDrop.Definition,(instance,context) =>
        {
            var slots = instance.Get<IModuleAffixes>();
            Check(slots.TryAddAffix(Id("module_affix/premium")) && !slots.TryAddAffix(Id("module_affix/inferior")),"external drop can choose a compatible registered affix");
        })(new ItemLootContext(content.ItemFactory,new Random(3)));
        Check(externalDrop.Get<IModuleAffixes>().Count==1 && normalDrop.Get<IModuleAffixes>().Count==0,"affixes belong to the rolled instance");
        externalDrop.Destroy(); normalDrop.Destroy();
        bool sawGrowth = false, sawBreakdown = false;
        for (int seed=0;seed<96;seed++)
        {
            var test = junkyard.Roll(new ItemLootContext(content.ItemFactory,new FixedRoll(seed,.804,.1),seed%2==0 ? 1 : 21,seed%2==0));
            var m = test.Get<IModuleAffixes>();
            var ids = Enumerable.Range(0, m.Count).Select(i => m.GetAffix(i).Id.FullId).ToArray();
            if (ids.Any(id => id.EndsWith("/learning_algorithm")))
            {
                var copy = content.ItemFactory.Restore(content.ItemFactory.Save(test));
                int value = copy.Get<IMachineModule>().BaseStats.Performance;
                copy.Get<IModuleOnUse>().AfterMachineRun(default);
                Check(copy.Get<IMachineModule>().BaseStats.Performance == value+1 && test.Get<IMachineModule>().BaseStats.Performance == 0,
                    "learning survives reload and is local to the installed instance");
                copy.Destroy(); sawGrowth = true;
            }
            if (ids.Any(id => id.EndsWith("/degrading"))) sawBreakdown = true;
            test.Destroy();
        }
        Check(sawGrowth && sawBreakdown,"late and skip-intro drop callbacks generated module effects");
        using (var run = Start("apprentice", true))
        {
            var owner = run.Player;
            var days = owner.Properties.GetProperty(LotteryLuck.Days);
            days.SetModifier(run, 2);
            var potion = content.ItemFactory.Create(Id("item/liquid_luck"));
            run.Shop.RestoreItem(potion, ShopArea.Counter);
            Check(potion.Get<IPlayerItemUse>().TryUse(owner) && days.BaseValue == 3 && days.Value == 5 &&
                run.Shop.Counter.Placed.Any(entry => entry.Item.Definition.Id.Equals(Id("item/mini_bottle"))),
                "A potion consumed from the counter returns its bottle and adds only to stored days.");
        }
        using (var dependence = Start("apprentice",true,"alcohol_addiction"))
        {
            dependence.Mount(runtime); dependence.Shop.Mount(runtime);
            var bottle = dependence.Player.Inventory.Placed.First(p => p.Item.Definition.Id.Id=="nudka").Item;
            var owner = dependence.Player;
            Check(owner.Get<ITradePriceEffects>().PenaltyPercent==8 && bottle.Get<IPlayerItemUse>().TryUse(owner) &&
                owner.Get<ITradePriceEffects>().PenaltyPercent==0,"opening drink relieves only its owner's withdrawal");
            for (int i=0;i<7;i++) owner.AdvanceDay();
            Check(owner.Get<ITradePriceEffects>().PenaltyPercent==8,"withdrawal resumes three days after alcohol cover ends");
            for (int i=0;i<17;i++) owner.AdvanceDay();
            Check(!owner.Properties.Get(ShopPlayerProperties.AlcoholDependence) && owner.Get<ITradePriceEffects>().PenaltyPercent==0,"twenty days clears the perk");
        }
        using (var origin = Start("apprentice",true))
        {
            var sample = origin.SaveData();
            sample["day"] = 9; sample["shop"]["components"]["probablystolen::component/shop_market_day"]["day"] = 8;
            sample["shop"]["components"]["probablystolen::component/network_account"]["networkUpgrades"][MarketOrders.Access.FullId] = new JObject { ["day"] = 8, ["count"] = 1, ["held"] = true };
            sample["market"] = new JObject { ["entries"] = new JArray(new JObject {
                ["id"] = Id("market_event/construction_project").FullId,["start"] = 9,["end"] = 11 }) };
            using var first = GameRun.Restore((JObject)sample.DeepClone(),content);
            using var second = GameRun.Restore((JObject)sample.DeepClone(),content,null,first.Calendar);
            var a = first.Shop; var b = second.Shop;
            Check(ReferenceEquals(first.Shop.GetMarket(),second.Shop.GetMarket()) && a.Get<ShopOrderBoard>().Orders.Count == 2 && b.Get<ShopOrderBoard>().Orders.Count == 2 && !ReferenceEquals(a.Get<ShopOrderBoard>().Orders[0],b.Get<ShopOrderBoard>().Orders[0]),"same event, distinct order instances");
            var order = a.Get<ShopOrderBoard>().Orders.First(x=>x.Definition.Id.Id=="ll_construction");
            for (int i=0;i<5;i++) a.AddStartingItem(Id("item/scrap_metal"));
            first.Mount(runtime); first.Shop.Mount(runtime);
            second.Mount(runtime); second.Shop.Mount(runtime);
            long before = first.Player.Credits;
            Check(a.Get<ShopOrderBoard>().TryDeliverOrder(order) && first.Player.Credits == before+75 && !a.Get<ShopOrderBoard>().TryDeliverOrder(order) &&
                !b.Get<ShopOrderBoard>().Orders.Any(x=>x.Delivered) && a.Get<ShopOrderBoard>().DeliveryCount(order.Definition.Id) == 1,"independent fulfilment and single payout");
            using var reloaded = GameRun.Restore(first.SaveData(),content);
            Check(reloaded.Shop.Get<ShopOrderBoard>().Orders.Any(x=>x.Delivered) && reloaded.Shop.Get<ShopOrderBoard>().DeliveryCount(order.Definition.Id)==1,"order completion survives reload");
            reloaded.Shop.SetConsoleDay(12);
            Check(!reloaded.Shop.Get<ShopOrderBoard>().Orders.Any(x=>x.Issued==9) && reloaded.Shop.Get<ShopOrderBoard>().DeliveryCount(order.Definition.Id)==1,"expired listing preserves delivery history");
        }
        Console.WriteLine("SALVAGE/MARKET PASS 11 item definitions, 96 generation seeds, module state reload, two stores and one event.");

        using (var merchantRun = Start("water_merchant",true))
        {
            merchantRun.Mount(runtime);
            var shop = merchantRun.Shop; shop.Mount(runtime);
            var jug = Find(shop.Storage,"water_jug");
            var purifier = Find(shop.Storage,"portable_water_purifier").Item.Get<IPortablePurifier>();
            var label = jug.Item.Get<IWaterQualityLabel>();
            Check(label.DisplayPurity < 9600 && purifier.TryUseOn(jug.Item) && label.DisplayPurity >= 9800 && !label.Exposed,
                "portable purifier updates the sales label on the starting six-litre rustwater jug");
            Check(shop.TryMove(ShopArea.Storage,jug.OriginIndex%shop.Storage.Width,jug.OriginIndex/shop.Storage.Width,ShopArea.DisplayCase,0,0),"display purified opening jug");
            shop.SetShutterOpen(true); Call(shop,"waterSpace2"); Talk(shop);
            Check(shop.TryMove(ShopArea.DisplayCase,0,0,ShopArea.Counter,0,0),"weigh the displayed water");
            long funds = shop.Player.Credits;
            var tablet = new ProbablyOverhaul.Unity.ShopTabletQuote(shop,shop.ShowingCustomerOffer());
            Check(!tablet.Merchant && tablet.Sales.Any(line=>line.Item==jug.Item) && tablet.Exchange(tablet.RequiresBudgetConfirmation) &&
                shop.Player.Credits > funds && !shop.Counter.Contains(jug.Item),"sell purified opening jug using the displayed tablet quote and budget confirmation");
        }
        using (var sample = Start("apprentice",true))
        {
            sample.Mount(runtime);
            var shop = sample.Shop; shop.Mount(runtime);
            shop.SetConsoleDay(19);
            var showcase = new ProbablyOverhaul.Story.Content.ShowcaseVisitors(content.Categories);
            var jug = content.ItemFactory.Create(Id("item/water_jug"));
            var bottle = jug.Get<ILiquidContainer>();
            var liquid = new GameLiquid(content.Chemicals);
            liquid.SetAmount(liquid.Catalog.Get(Id("chemical/water")),6000000);
            bottle.SetContents(liquid);
            Check(shop.Attractiveness == 250 && shop.GetGrid(ShopArea.DisplayCase).Place(jug,0,0),"six litre jug occupies display");
            var queue = new LinkedList<ShopVisit>();
            showcase.Generate(shop,new GenerateShopCustomers(19,shop,new HashSet<ResourceId>(),queue));
            Check(queue.First?.Value.Customer.Equals(Id("customer/waterSpace2")) == true,"250 appeal, displayed six litres, normal label selects mid-tier water buyer");
            var buyer = shop.Catalog.TryGetCustomer(Id("customer/waterSpace2"),out var definition) ? definition : null;
            Check(buyer?.Trade.Bid(queue.First.Value,jug) > 0,"water visitor actually bids on the jug");
            shop.SetShutterOpen(true);
            Call(shop, "waterSpace2");
            Talk(shop);
            Check(shop.CanDiscussTrade && shop.TryMove(ShopArea.DisplayCase,0,0,ShopArea.Counter,0,0) &&
                shop.TryQuoteTrade(jug,out var saleDirection,out long quoted,true) && saleDirection == TradeDirection.PlayerSells &&
                shop.TryTradeAt(jug,saleDirection,quoted,true), "sell the six-litre jug through the actual opening queue and weighing counter");
            shop.TryDismissCustomer();
            jug = content.ItemFactory.Create(Id("item/water_jug"));
            jug.Get<ILiquidContainer>().SetContents(liquid);
            Check(shop.GetGrid(ShopArea.DisplayCase).Place(jug,0,0), "second displayed jug for premium grade");
            jug.Get<IWaterQualityLabel>().SetLabel(10000,true);
            queue.Clear(); showcase.Generate(shop,new GenerateShopCustomers(19,shop,new HashSet<ResourceId>(),queue));
            Check(queue.First?.Value.Customer.Equals(Id("customer/waterStockpiler")) == true,"disclosed pure water attracts premium shopper after day fourteen");
            for (int d = 20; d <= 28; d++) shop.SetConsoleDay(d);
            var fixedMarket = new JObject { ["entries"] = new JArray(new JObject {
                ["id"] = "ps::market_event/scheduled_treatment_maintenance", ["start"] = 28, ["end"] = 29 }) };
            sample.Shop.GetMarket().Restore(fixedMarket,shop.Day,shop.Catalog);
            queue.Clear(); sample.Shop.GetMarket().GenerateVisitors(shop,new GenerateShopCustomers(shop.Day,shop,new HashSet<ResourceId>(),queue));
            Check(queue.First?.Value.Customer.Id == "generic_water_buyer" && sample.Shop.GetMarket().PricePercent(jug) == 35,
                "the same water maintenance event sets the water price and contributes its own buyer");
            var calendar = sample.Shop.GetMarket().Save();
            using var loaded = GameRun.Restore(sample.SaveData(),content);
            Check(JToken.DeepEquals(calendar,loaded.Shop.GetMarket().Save()) && sample.Shop.GetMarket().PricePercent(jug) == loaded.Shop.GetMarket().PricePercent(jug),"drawn market events survive reload");
        }
        {
            int samples = 0, waterDays = 0, minimum = int.MaxValue, maximum = 0;
            for (int day = 14; day <= 20; day++)
                for (int repetition = 0; repetition < 6; repetition++)
                {
                    using var run = Start("apprentice");
                    run.Mount(runtime);
                    var shop = run.Shop;
                    shop.Mount(runtime);
                    shop.SetConsoleDay(day);
                    var jug = content.ItemFactory.Create(Id("item/water_jug"));
                    var container = jug.Get<ILiquidContainer>();
                    var water = new GameLiquid(container.Contents.Catalog);
                    water.SetAmount(water.Catalog.Get(Id("chemical/water")), 6000000);
                    container.SetContents(water);
                    Check(shop.Attractiveness == 250 && shop.GetGrid(ShopArea.DisplayCase).Place(jug, 0, 0), "control the post-tutorial showcase");
                    shop.SetShutterOpen(true);
                    var visits = (JArray)shop.SaveData()["waiting"];
                    minimum = Math.Min(minimum, visits.Count);
                    maximum = Math.Max(maximum, visits.Count);
                    if (visits.Any(v => ResourceId.Parse((string)v["customer"]).Equals(Id("customer/waterSpace2")))) waterDays++;
                    samples++;
                }
            Console.WriteLine($"POST-TUTORIAL SHUTTER: {waterDays}/{samples} with a water buyer; {minimum}–{maximum} total visitors; 250 appeal, 6 L, days 14–20 independently sampled.");
            Check(waterDays == samples, "a full jug consistently attracts the registered showcase buyer");
        }
        using (var ordinary = Start("apprentice"))
        using (var arthritis = Start("apprentice", false, "degenerative_osteoarthritis"))
        {
            var dressing = content.Items.Get(Id("item/topical_bandage_item"));
            int startingCount = ordinary.Player.HeldItems.Count(dressing) + 2;
            Check(arthritis.Player.HeldItems.Count(dressing) == startingCount, "arthritis adds two topical bandages at opening");
            using var resumed = GameRun.Restore(arthritis.SaveData(), content);
            Check(resumed.Player.HeldItems.Count(dressing) == startingCount, "restoring the persistent search restriction does not repeat opening supplies");
        }
        using (var visit = Start("apprentice",true))
        {
            visit.Mount(runtime); var shop = visit.Shop; shop.Mount(runtime);
            shop.SetShutterOpen(true);
            while (shop.TryCallNextCustomer()) { Talk(shop); shop.TryDismissCustomer(); }
            shop.SetShutterOpen(false);
            Check(shop.TryTravelTo(Id("outside_destination/dumping_ground")) && shop.TryDoOutingActivity(),"registered dumping ground action reachable");
            Check((bool?)visit.Player.Get<PlayerOuting>().VisitData["test::scavenging/found"] == true,
                "an external tool-drop hook runs through the actual successful search");
            var materialTools = new[] { "welder", "wire_cutter", "screwdriver", "screwdriver" }
                .Select(name => content.ItemFactory.Create(Id("item/" + name))).ToArray();
            int beforeGround = playerRules.GroundChecks;
            foreach (var tool in materialTools) Check(shop.DropOnOutingGround(tool), "admit registered salvage tool");
            Check(playerRules.GroundChecks == beforeGround + materialTools.Length,
                "check admission once per drop even when earlier cells are occupied");
            using (var denied = content.ItemFactory.Create(Id("item/wire")))
            {
                denied.CustomName = "forbidden on ground";
                int beforeDenied = playerRules.GroundChecks;
                Check(!shop.DropOnOutingGround(denied) && !((IItemSlotTransfer)shop.OutingGround).TryPutItem(denied, 0) &&
                    playerRules.GroundChecks == beforeDenied + 2 && !denied.IsHeld(),
                    "direct grid import and ground drop both respect a denied admission");
            }
            var drops = new List<ResourceId>();
            ((ScavengingDestination)shop.CurrentDestination).ToolDrops.Value(new SearchFind(shop, new FixedRoll(0d),
                id => { drops.Add(id); return true; }, () => { }));
            Check(drops.SequenceEqual(new[] { Id("item/nuts_metal"), Id("item/wire"), Id("item/scrap_metal") }),
                "tool drops use the registered order and roll once for either screwdriver");
            foreach (var tool in materialTools) tool.Destroy();
            var keep = content.ItemFactory.Create(Id("item/water_test_strip"));
            var leave = content.ItemFactory.Create(Id("item/water_test_strip"));
            var possession = new List<bool>();
            using var track = shop.Player.HeldItems.Observe(keep, possession.Add);
            Check(shop.DropOnOutingGround(keep) && shop.DropOnOutingGround(leave) && shop.TryCollectGroundItem(keep),"carry actual ground item");
            Check(shop.TryDropCarriedItem(keep) && shop.OutingGround.Contains(keep) && shop.TryCollectGroundItem(keep),
                "can put a held find back on the ground and pick up the same instance again");
            var pack = content.ItemFactory.Create(Id("item/fanny_pack"));
            Check(shop.DropOnOutingGround(pack) && shop.TryMoveOutingItem(pack,OutingPocket.Backpack),"equip a found backpack from the ground");
            Check(shop.TryMoveOutingItem(keep,OutingPocket.RightHand) && shop.Player.Carry[CarrySlot.RightHand] == keep &&
                shop.TryMoveOutingItem(keep,OutingPocket.BagContents,0,0) &&
                !shop.TryMoveOutingItem(pack,OutingPocket.BagContents) && !shop.TryMoveOutingItem(keep,OutingPocket.Ground,12,0) &&
                pack.Get<IItemGridStorage>().TryGetPlacement(keep,out _),"drag between both hands and the pack, reject invalid drops without losing custody");
            Check(shop.TryMoveOutingItem(keep,OutingPocket.Ground,10,6) && shop.OutingGround.GetItem(10,6)==keep &&
                shop.TryMoveOutingItem(keep,OutingPocket.BagContents,0,0),"drag from pack to an exact ground cell and back");
            Check(possession.SequenceEqual(new[] { false, true, false, true, false, true }) && !shop.Player.HeldItems.Contains(leave),
                "outside title follows ground pickup and drop; moving between hands and backpack is silent");
            var destination = (ScavengingDestination)shop.CurrentDestination;
            var rules = visit.Player.Get<ScavengingRisk>();
            var attempts = visit.Player.Properties.GetProperty(ScavengingRisk.Attempts);
            var arthritis = Id("perk/degenerative_osteoarthritis");
            Check(visit.Player.TryAddPerk(arthritis) && rules.AdjustLimit.Value(15, 5) == 3 &&
                rules.AdjustLimit.Value(22, 5) == 2, "mobility reduces the personal limit once per elapsed week");
            shop.Get<ScavengingConditions>().ExtraAttempts.SetModifier(runtime, 5);
            attempts.SetBase(2);
            Check(!destination.Preview.Value(shop).CanSearch && !shop.TryDoOutingActivity(),
                "bonus attempts cannot bypass the perk's personal limit");
            Check(visit.Player.TryRemovePerk(arthritis) && destination.Preview.Value(shop).CanSearch,
                "removing the perk withdraws its own search veto");
            attempts.SetBase(5);
            shop.Get<ScavengingConditions>().ExtraAttempts.RemoveModifier(runtime);
            decimal unlit = rules.RiskMultiplier.Value;
            var lamp = content.ItemFactory.Create(Id("item/flashlight"));
            var spareLamp = content.ItemFactory.Create(Id("item/flashlight"));
            Check(shop.DropOnOutingGround(lamp) && shop.DropOnOutingGround(spareLamp) && unlit > 0 &&
                rules.RiskMultiplier.Value == unlit / 2 && lamp.Components.Possession == null && spareLamp.Components.Possession == null && !visit.Player.HeldItems.Contains(lamp),
                "two ground flashlights halve risk once without becoming carried possessions");
            Check(shop.TryMoveOutingItem(lamp, OutingPocket.LeftHand), "move a risk tool to the free hand");
            spareLamp.Destroy();
            Check(rules.RiskMultiplier.Value == unlit / 2, "removing one light leaves the other active");
            var lightRule = rules.BindRiskTool(Id("outing_tool/flashlight"), .25m);
            Check(rules.RiskMultiplier.Value == unlit / 8, "registering an additional rule observes an already present tool");
            lightRule.Dispose();
            lightRule.Dispose();
            spareLamp = content.ItemFactory.Create(Id("item/flashlight"));
            Check(shop.DropOnOutingGround(spareLamp), "place a spare after removing one rule");
            spareLamp.Destroy();
            Check(rules.RiskMultiplier.Value == unlit / 2, "withdrawing one tool rule removes only its modifier");
            var outside = visit.SaveData();
            using var restored = GameRun.Restore(outside,content);
            restored.Mount(runtime); restored.Shop.Mount(runtime);
            Check(restored.Player.Get<ScavengingRisk>().RiskMultiplier.Value == unlit / 2,
                "restoring an equipped light rebuilds its risk contribution");
            var restoredBag = restored.Player.Carry[CarrySlot.Backpack];
            Check(restored.Player.HeldItems.Contains(restoredBag) && restored.Player.HeldItems.Contains(restoredBag.Get<IItemContents>().ContainedItems.First()) &&
                !restored.Player.HeldItems.Contains(keep), "restored carry rebuilds the correct player's index");
            Check(restored.Shop.OutingGround.HasPlacedItems && !restored.Shop.TryReturnFromOutside(),"saved outing retains items and requests confirmation");
            var abandonedGround = shop.OutingGround;
            Check(shop.TryReturnFromOutside(true) && abandonedGround.OutingTraveller == null && leave.Lifecycle != ItemLifecycle.Alive && keep.Lifecycle == ItemLifecycle.Alive && shop.OutingGround == null && shop.Counter.Contains(pack) && pack.Get<IItemGridStorage>().TryGetPlacement(keep,out _),"leaving destroys the ground and preserves the carried instance");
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
            using var subscription = shop.GeneratingCustomers.Subscribe(day =>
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
                Check(fabric.UnitValue == 65, "new kotton_fabric keeps full base value");
                wear.SetRemaining(500);
                Check(fabric.UnitValue == 49, "half-worn kotton_fabric drops by 25% (mode 1)");
                wear.SetRemaining(0);
                Check(fabric.UnitValue == 32, "depleted kotton_fabric drops by 50% (mode 1)");
            }
            Check(LiquidLuckArtwork.ComputeRustwaterRgb(content.Chemicals) != 0,
                "liquid_luck rustwater tint derives a non-zero color from base chemicals");
            using (var hydroItem = content.ItemFactory.Create(Id("item/hydroponic")))
                Check(hydroItem.Get<IHydroponicMachine>().ProcessingSpeed == 8,
                    "unmodded hydroponic machine exposes its base processing speed");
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
            shop.SetShutterOpen(true);
            var waiting = (JArray)shop.SaveData()["waiting"];
            Check(waiting.Count > 1 && generations == 1, "opening creates one committed visit list");
            Check(display.Export(food), "remove display merchandise after opening");
            food.Destroy();
            visitors.LeadingCategory(shop,out _);
            shop.SetShutterOpen(true);
            Check(generations == 1 && JToken.DeepEquals(waiting,shop.SaveData()["waiting"]), "display edits, queries and repeated opening preserve ordered visit instances");
            Check(shop.TryCallNextCustomer() && shop.CurrentVisit.Customer.Equals(guestId) && shop.WaitingCustomers == waiting.Count - 1,
                "bell serves the admitted visitor even after their qualifying merchandise has been removed");
            Check(shop.TryDismissCustomer() && shop.TryCallNextCustomer() && shop.DialogueHistory.Entries.Any(),
                "recorder receives the next visitor's greeting");
            using var copy = GameRun.Restore(dayQueue.SaveData(),content);
            copy.Mount(runtime); copy.Shop.Mount(runtime);
            Check(JToken.DeepEquals(shop.SaveData()["waiting"],copy.Shop.SaveData()["waiting"]) &&
                copy.Shop.DialogueHistory.Entries.SequenceEqual(shop.DialogueHistory.Entries), "mid-day restore retains the queue and does not replay recorded speech");
            var packet = content.ItemFactory.Create(Id("item/packet_red_cigarette"));
            try
            {
                packet.Get<ICigaretteMarkings>().SetMarks(1,0,0,0,true);
                Check(packet.UnitValue == 100 && !packet.DisplayName.Contains("Counterfeit"), "undetected counterfeit displays its genuine label");
                packet.Get<IAuthenticityLabel>().Relabel(false);
                Check(packet.UnitValue == 50 && packet.DisplayName.Contains("Counterfeit"), "relabel updates the same item's display and value");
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
            Check(a.Properties.Get(ShopPlayerProperties.CanScavenge) && !b.Properties.Get(ShopPlayerProperties.CanScavenge) &&
                a.Properties.Get(ShopPlayerProperties.CommissaryAccess) && !b.Properties.Get(ShopPlayerProperties.CommissaryAccess),
                "maimed and banned commissary apply only to the selected player");
            Check(!a.Properties.Get(ShopPlayerProperties.PostedFugitivesVisit) &&
                a.Reputation.ForFaction(Id("faction/revolution")).Amount == -10 &&
                a.Reputation.ForFaction(Id("faction/black_market")).Amount == -10, "known snitch opening and visitor policy");
            Check(marked.Shop.GetGrid(ShopArea.CassetteStorage).Placed.Count(p => p.Item.Get<IItemCondition>().Shabby) == 7 &&
                limited.Shop.GetGrid(ShopArea.CassetteStorage).Placed.Count() == 4 &&
                a.Inventory.Placed.Any(p => p.Item.Definition.Id.Id == "pink_injector"), "one-time cassette and injector grants");
            a.AdvanceDay();
            using var loaded = GameRun.Restore(marked.SaveData(), content);
            Check(loaded.Player.Properties.Get(ShopPlayerProperties.DaysSinceNarcoticUse) == 4 &&
                loaded.Shop.GetGrid(ShopArea.CassetteStorage).Placed.Count() == 7 &&
                loaded.Player.Reputation.ForFaction(Id("faction/revolution")).Amount == -10, "restore without replaying grants");
            var waste = content.ItemFactory.Create(Id("item/water_test_strip"));
            var exempt = content.ItemFactory.Create(Id("item/water_tablet"));
            var trash = marked.Shop.GetGrid(ShopArea.Trash);
            exempt.Categories.Set(content.Categories.Get(Id("category/hazardous_waste")), true);
            Check(trash.Place(waste, 0, 0) && trash.Place(exempt, 2, 0), "prepare ordinary and retained waste");
            cleaner.Resolve.Value(marked.Shop, true);
            Check(waste.Lifecycle == ItemLifecycle.Destroyed && trash.Contains(exempt) && marked.Shop.GarbageLevel == 0,
                "janitorial collection removes only eligible trash");
            Check(a.TryRemovePerk(Id("perk/narcotic_addiction")) && b.TryRemovePerk(Id("perk/maimed")), "detach selected perks");
            a.AdvanceDay();
            Check(a.Properties.Get(ShopPlayerProperties.DaysSinceNarcoticUse) == 4 &&
                b.Properties.Get(ShopPlayerProperties.CanScavenge), "detach removes only the holder's effect and daily callback");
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
            Check(shop.DropOn(dose, target) == ItemDropResult.Accept && !dose.IsPresent(shop) &&
                granted.Get<ILiquidContainer>().Contents.GetAmount(content.Chemicals.Get(Id("chemical/chlorine"))) == 15000, "drop a tablet straight from the box into a jug");
            var strip = Child(strips, out _);
            Check(shop.TryUseOn(strip, target) && strip.IsPresent(shop) && strip.Item.Get<IWaterTestStrip>().PurityBasisPoints == 8695 &&
                ItemWindows.Build(strip.Item) is ItemDocumentWindow reading && reading.PageSet.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("ps::document/water_test_result")), "used strip stays in its slot and opens the measured result");
            int count = shop.Storage.Placed.Count();
            try { console.Execute("/give water_jug 2 {\"this\":{\"Missing\":5}}", null); throw new InvalidOperationException("Accepted missing field"); }
            catch (FormatException error) { Check(error.Message.Contains("Missing") && shop.Storage.Placed.Count() == count, "failed give identifies field and grants nothing"); }
            console.Execute("/setMoney 321", null);
            console.Execute("/createCalendarEvent 6 fixture", null);
            using (var copy = GameRun.Restore(debug.SaveData(), content))
                Check(copy.Player.Credits == 321 && copy.Shop.Get<ShopCalendar>().CalendarNotes(6).Single() == "fixture", "command changes survive in-memory restore");
            shop.SetShutterOpen(true);
            Call(shop, "scavGeneral"); Talk(shop); Check(shop.TryDismissCustomer(), "skip-intro first visitor leaves");
            Check(shop.TryCallNextCustomer() && ProbablyOverhaul.Story.Content.OpeningSuppliers.Pool.Contains(shop.CurrentVisit.Customer.Id), "skip-intro schedules a real supplier");
            Talk(shop); Check(shop.FrontCounter.Placed.Any(p => shop.IsCustomerStock(p.Item)), "skip-intro supplier delivers tradable goods");
            Check(shop.TryDismissCustomer(), "dismiss the last first-day supplier");
            shop.SetShutterOpen(false);
            int visitorsAfterOuting;
            using (var outing = GameRun.Restore(debug.SaveData(), content))
            {
                outing.Mount(runtime); outing.Shop.Mount(runtime);
                var dump = Id("outside_destination/dumping_ground");
                var carry = outing.Player.Get<PlayerCarryInventory>();
                var bag = content.ItemFactory.Create(Id("item/fanny_pack"));
                var tablet = content.ItemFactory.Create(Id("item/water_tablet"));
                var other = shop.Player.Carry;
                var otherBag = content.ItemFactory.Create(Id("item/fanny_pack"));
                Check(shop.TryPlaceProductionOverflow(shop.Counter, otherBag), "second player's backpack is in their own inventory");
                Check(bag.Get<IItemStorageAccess>().TryPutItem(tablet, 0) && outing.Shop.TryPlaceProductionOverflow(outing.Shop.Counter, bag), "pack a real item inside the selected bag");
                Check(outing.Shop.GetTravelBackpacks().Contains(bag) && !outing.Shop.GetTravelBackpacks().Contains(otherBag) &&
                    !outing.Shop.TryTravelTo(dump, otherBag) && !outing.Shop.IsOutside, "cannot travel with another player's bag");
                var original = outing.Shop.Counter.Position(bag);
                try
                {
                    outing.Shop.TryTravelTo(ResourceId.Parse("test::outside_destination/failed_entry"), bag);
                    throw new InvalidOperationException("Destination callback did not execute");
                }
                catch (ApplicationException) { }
                Check(!outing.Shop.IsOutside && outing.Shop.CanOpenTransit && carry[CarrySlot.Backpack] == null &&
                    outing.Shop.Counter.Position(bag).OriginIndex == original.OriginIndex, "failed arrival restores the same bag to its original position and refunds the outing");
                var left = content.ItemFactory.Create(Id("item/water_test_strip"));
                var right = content.ItemFactory.Create(Id("item/water_tablet"));
                Check(carry.TryEquip(CarrySlot.LeftHand, left) && carry.TryEquip(CarrySlot.RightHand, right), "separate left and right hand positions");
                Check(outing.Shop.TryTravelTo(dump, bag) && carry[CarrySlot.Backpack] == bag && !outing.Shop.Counter.Contains(bag) &&
                    other[CarrySlot.LeftHand] == null && other[CarrySlot.Backpack] == null && !shop.IsOutside, "move the same bag and isolate both travellers");
                using var atDump = GameRun.Restore(outing.SaveData(), content);
                atDump.Mount(runtime); atDump.Shop.Mount(runtime);
                var restoredBag = atDump.Player.Carry[CarrySlot.Backpack];
                var restoredLeft = atDump.Player.Carry[CarrySlot.LeftHand];
                var restoredRight = atDump.Player.Carry[CarrySlot.RightHand];
                Check(restoredBag.Get<IItemContents>().ContainedItems.Single().Definition.Id.Equals(tablet.Definition.Id) &&
                    restoredLeft.Definition.Id.Equals(left.Definition.Id) && restoredRight.Definition.Id.Equals(right.Definition.Id),
                    "all three positions and nested contents survive restoring outside");
                Check(atDump.Shop.TryReturnFromOutside() && !atDump.Shop.CanOpenTransit && !atDump.Shop.TryTravelTo(dump),
                    "return after loading outside spends this night's visit");
                Check(atDump.Player.Carry[CarrySlot.Backpack] == null && atDump.Shop.OwnedItems().Contains(restoredBag) &&
                    atDump.Shop.OwnedItems().Contains(restoredLeft) && atDump.Shop.OwnedItems().Contains(restoredRight), "return all three carried instances once");
                atDump.Shop.EndDay();
                Check(atDump.Shop.WentOutLastNight, "apply the attendance modifier the next day");
                atDump.Shop.GetMarket().Restore(null,atDump.Day,atDump.Shop.Catalog); // compare the attendance adjustment without random market visitors
                atDump.Shop.SetShutterOpen(true);
                visitorsAfterOuting = atDump.Shop.WaitingCustomers;
                Call(atDump.Shop, "wanted4");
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
            Check(treatment.TryUse(debug.Player) && debug.Player.Properties.GetOrDefault(ProbablyOverhaul.Scavenging.ScavengingInjuries.Condition).Severity == 8,
                "unfertilized graft roe treats this player");
            var wound = debug.Player.Properties.GetProperty(ProbablyOverhaul.Scavenging.ScavengingInjuries.Condition);
            wound.SetModifier(roe, default);
            shop.EndDay();
            Check(wound.Value.Severity == 0 && wound.BaseValue.Severity == 4, "a temporary override leaves underlying overnight recovery active");
            wound.RemoveModifier(roe);
            Check(debug.Player.Properties.GetOrDefault(ProbablyOverhaul.Scavenging.ScavengingInjuries.Condition).Severity == 4 &&
                shop.Get<ShopNightServices>().NightReportLines().Contains(shop.Texts.Bind(Id("night_report/wounds"), "mobility_regained").Value),
                "the registered injury provider heals once and issues the matching night report");
            debug.Shop.GetMarket().Restore(null,debug.Day,shop.Catalog);
            Check(shop.Day == 2 && !shop.IsShutterOpen && shop.WaitingCustomers == 0, "second morning before opening");
            shop.SetShutterOpen(true);
            Check(shop.WaitingCustomers >= 2, "second business day has a scheduled and an ordinary visitor");
            Check(shop.WaitingCustomers == visitorsAfterOuting + 1, "opening day two after an outing reduces attendance by one and preserves the scheduled visit");
            Call(shop, "wanted4"); Talk(shop);
            Check(shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "card_rev") && shop.TryCallNextCustomer(),
                "Odin hands over the phone card and the following visitor arrives");
        }
        JObject snapshot;
        using (var run = Start("apprentice"))
        {
            var shop = run.Shop;
            var inventory = run.Player.Inventory;
            var bay = Find(inventory, "storage_bay");
            Check(run.Player.Credits == 550 && inventory.Placed.Count() == 8 && bay.Item.UnitValue == 75 && bay.Item.Get<IItemCondition>().Shabby, "apprentice stock and condition");
            Check(shop.GetGrid(ShopArea.Dossier).Placed.Single().Item.Definition.Id.Id == "mentor_contract" &&
                shop.GetGrid(ShopArea.CassetteStorage).Placed.Select(p => p.Item.Get<IMusicCassette>().Track.Id).SequenceEqual(new[] { "track3d", "track4d", "track5d", "track6d" }), "separate starting fixtures");
            run.Mount(runtime); shop.Mount(runtime);
            var meat = Find(inventory, "processed_meat");
            int width = inventory.Width;
            Check(meat.Item.Get<IItemCalories>().Calories == 800 &&
                shop.TryDropOn(ShopArea.Storage, meat.OriginIndex % width, meat.OriginIndex / width, ShopArea.Storage, bay.OriginIndex % width, bay.OriginIndex / width) &&
                shop.TryEject(ShopArea.Storage, bay.OriginIndex % width, bay.OriginIndex / width), "use the storage bay");
            shop.SetShutterOpen(true);
            Call(shop, "mentor");
            Check(shop.CurrentVisit.Get<ICustomerPortrait>().Art.Id.Id == "portraits/mentor", "mentor's counter portrait");
            Talk(shop);
            var papers = shop.FrontCounter.Placed.Where(p => p.Item.Definition.Id.Id == "tutorial_page").Select(p => p.Item).ToHashSet();
            Check(papers.Count == 2 && shop.DropSelection(ShopArea.FrontCounter, papers, ShopArea.Dossier) == 2 &&
                papers.All(shop.GetGrid(ShopArea.Dossier).Contains), "drag both real mentor notes onto the archive fixture");
            Call(shop, "food_scav_story"); Talk(shop);
            Check(shop.QuoteWholesale() == null && shop.QuoteWeighedPurchase() == null, "first supplier has no off-scale wholesale discount");
            var cat = Find(shop.FrontCounter, "cat_bar");
            var goods = new HashSet<IGameItem> { cat.Item };
            Check(!shop.CanOpenTransit && shop.DropSelection(ShopArea.FrontCounter, goods, ShopArea.Trash) == 0,
                "open shop blocks travel and unpaid stock cannot be discarded");
            Check(shop.FrontCounter.Placed.Count(p => shop.IsCustomerStock(p.Item)) == 5 &&
                shop.TryMove(ShopArea.FrontCounter, cat.OriginIndex % shop.FrontCounter.Width, cat.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0) &&
                shop.TryBuyWeighed(shop.QuoteWeighedPurchase()) && run.Player.Credits == 535 && !shop.IsCustomerStock(cat.Item), "first supplier's actual stock and purchase");
            Check(shop.DropSelection(ShopArea.Counter, goods, ShopArea.Trash) == 1 &&
                shop.GetGrid(ShopArea.Trash).Contains(cat.Item), "the same goods can enter the trash after payment");
            Check(shop.TryMove(ShopArea.Trash, 0, 0, ShopArea.Counter, 0, 0), "recover the purchase before closing");
            Check(shop.TryDismissCustomer(), "dismiss supplier");
            Call(shop, "spacerFoodStory"); Talk(shop);
            meat = Find(inventory, "processed_meat");
            Check(shop.TryMove(ShopArea.Storage, meat.OriginIndex % width, meat.OriginIndex / width, ShopArea.Counter, 3, 0) &&
                shop.TryTrade(meat.Item) && run.Player.Credits == 564, "sell starting meat to first buyer");
            Check(shop.TryDismissCustomer(), "first food buyer leaves");
            Call(shop, "spacerFoodStory2"); Talk(shop); shop.TryDismissCustomer();
            Call(shop, "wanted_intro");
            for (int i = 0; i < 4; i++) shop.Conversation.Advance();
            Check(!shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "wanted_paper"), "notice waits for line five");
            shop.Conversation.Advance();
            Check(!shop.IsCustomerStock(Find(shop.FrontCounter, "wanted_paper").Item), "Lun gives the player the notice");
            Talk(shop);
            shop.SetShutterOpen(false);
            Check(shop.ClosedForDay && !shop.IsShutterOpen && !shop.CanOpenTransit &&
                !run.Player.Get<StoryFlags>().Get<bool>("tutorial.afterhoursIntroduced"), "closing allows sleep before the mentor unlocks transit");
            shop.SetShutterOpen(true);
            Check(!shop.IsShutterOpen, "cannot reopen after closing");
            shop.EndDay(); snapshot = run.SaveData();
        }
        using (var restored = GameRun.Restore(snapshot, content))
            Check(restored.Day == 2 && restored.Player.Credits == 559 && restored.Player.Inventory.Placed.Count(p => p.Item.Definition.Id.Id == "processed_meat") == 1 &&
                restored.Shop.Counter.GetItem(0, 0).Definition.Id.Id == "cat_bar", "overnight save retains wallet, purchase and remaining stock");
        string junkerFace;
        using (var secondDay = GameRun.Restore(snapshot, content))
        {
            secondDay.Mount(runtime); var shop = secondDay.Shop; shop.Mount(runtime);
            shop.SetShutterOpen(false);
            shop.SetShutterOpen(true);
            var notebook = Find(shop.FrontCounter, "tutorial_book").Item;
            var page = shop.FrontCounter.Placed.Single(p => p.Item.TryGet<HandwrittenNote>(out var note) &&
                note.Heading == content.Texts.Bind(ResourceId.Parse("ps::mentor_note/wholesale"),"title").Value);
            var cover = notebook.Get<IItemSpriteVariant>();
            Check(cover.Art.Id.Id.EndsWith("/tutorial_book", StringComparison.Ordinal) && page.Item.Get<ReadableDocument>().PageSet.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("ps::document/note")) &&
                shop.TryDropOn(ShopArea.FrontCounter, page.MainIndex % shop.FrontCounter.Width, page.MainIndex / shop.FrontCounter.Width,
                    ShopArea.FrontCounter, shop.FrontCounter.Position(notebook).MainIndex % shop.FrontCounter.Width,
                    shop.FrontCounter.Position(notebook).MainIndex / shop.FrontCounter.Width) &&
                cover.Art.Id.Id.EndsWith("/tutorial_book_full", StringComparison.Ordinal), "opening the shop on day two gives the handbook and its readable wholesale page");
            shop.SetShutterOpen(false); shop.SetShutterOpen(true);
            Check(shop.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Equals(notebook.Definition.Id)) == 1, "handbook delivered once");
            shop.ReturnCounterStock(); shop.ReturnCounterStock();
            Call(shop, "junker2");
            junkerFace = shop.CurrentVisit.Get<ICustomerPortrait>().Art.Id.Id;
            shop.Conversation.Advance(); shop.Conversation.Advance();
            Check(shop.QuoteWholesale() == null && !shop.FrontCounter.Placed.Any(p => shop.IsCustomerStock(p.Item)), "no offer before the junker's third line");
            shop.Conversation.Advance();
            snapshot = secondDay.SaveData();
        }
        using (var shortWallet = GameRun.Restore(snapshot, content))
        {
            shortWallet.Mount(runtime);
            var shop = shortWallet.Shop;
            shop.Mount(runtime);
            Check(shop.CurrentVisit.Get<ICustomerPortrait>().Art.Id.Id == junkerFace, "restored visitor keeps the same face");
            var quote = shop.QuoteWholesale();
            shortWallet.Player.SetCredits(quote.Price - 1);
            int purchases = 0;
            using var listener = shortWallet.Player.Get<ITradeAbility>().Purchased.Subscribe(_ => purchases++);
            Check(!shop.TryBuyWholesale(quote) && shortWallet.Player.Credits == 63 && purchases == 0 &&
                shop.FrontCounter.Placed.Count(p => shop.IsCustomerStock(p.Item)) == 6, "unaffordable lot leaves all six titles and funds intact");
            var wire = Find(shop.FrontCounter, "wire");
            Check(shop.TryMove(ShopArea.FrontCounter, wire.OriginIndex % shop.FrontCounter.Width, wire.OriginIndex / shop.FrontCounter.Width,
                ShopArea.Counter, 0, 0) && shop.TryTrade(wire.Item), "vendor also sells an individual wire");
            long remainder = shortWallet.Player.Credits;
            Check(!shop.TryBuyWholesale(quote) && shop.QuoteWholesale().Count == 5 && shortWallet.Player.Credits == remainder &&
                purchases == 1, "a unit sale invalidates the previous lot without charging again");
        }
        using (var week = GameRun.Restore(snapshot, content))
        {
            week.Mount(runtime); var shop = week.Shop; shop.Mount(runtime); var grid = week.Player.Inventory;
            var quoted = shop.QuoteWholesale();
            Check(quoted?.Count == 6 && quoted.Price == 64 && shop.TryBuyWholesale(quoted) && !shop.TryBuyWholesale(quoted) &&
                week.Player.Credits == 495, "restored wholesale offer charges once for all six items");
            Check(shop.TryDismissCustomer(), "junker departs"); shop.ReturnCounterStock(); shop.ReturnCounterStock();
            Call(shop, "lowerRepairman"); Talk(shop);
            var wire = Find(grid, "wire");
            Check(shop.CustomerBudget is >= 100 and <= 125 &&
                shop.TryMove(ShopArea.Storage, wire.OriginIndex % grid.Width, wire.OriginIndex / grid.Width, ShopArea.Counter, 0, 0) &&
                shop.TryTrade(wire.Item) && week.Player.Credits == 513, "repairman buys the wire just acquired");
            shop.TryDismissCustomer(); Call(shop, "food_scav_story2"); Talk(shop);
            var cans = shop.QuoteWholesale();
            Check(cans?.Count == 6 && cans.Price == 128 && shop.TryBuyWholesale(cans), "six cans at the rounded lot price");
            shop.TryDismissCustomer(); shop.ReturnCounterStock(); shop.ReturnCounterStock();
            Call(shop, "mentorAfterhours"); Talk(shop);
            Check(week.Player.Get<StoryFlags>().Get<bool>("tutorial.afterhoursIntroduced") &&
                !shop.IsCustomerStock(Find(shop.FrontCounter, "fanny_pack").Item), "afterhours lesson and player-owned gifts");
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
            shop.SetShutterOpen(false); shop.EndDay(); shop.SetShutterOpen(true); Call(shop, "mentor_visual_inspection"); Talk(shop);
            Check(week.Player.Get<StoryFlags>().Get<bool>("tutorial.visualInspectionIntroduced"), "inspection lesson");
            shop.ReturnCounterStock(); shop.ReturnCounterStock();
            Call(shop, "story_cigarette_vendor"); Talk(shop);
            var pack = Find(shop.FrontCounter, "packet_red_cigarette");
            var lens = Find(grid, "magnifier");
            Check(shop.TryDropOn(ShopArea.Storage, lens.OriginIndex % grid.Width, lens.OriginIndex / grid.Width, ShopArea.FrontCounter,
                pack.OriginIndex % shop.FrontCounter.Width, pack.OriginIndex / shop.FrontCounter.Width) && shop.IsCustomerStock(pack.Item) &&
                pack.Item.Get<IVisualEvidence>().Inspect().Text.Contains("Logo: variant 2"), "inspect the story fake before purchasing");
            shop.TryDismissCustomer(); Call(shop, "spacerFoodI"); Talk(shop);
            Check(shop.CustomerBudget is >= 80 and <= 105, "food buyer budget"); shop.TryDismissCustomer();
            Call(shop, "scavGeneral"); Talk(shop);
            Check(shop.QuoteWholesale() is { Count: > 0, DiscountPercent: >= 15 and <= 25 }, "scavenger has an offer");
            shop.TryDismissCustomer(); Call(shop, "wanted3"); Talk(shop);
            Check(shop.CurrentVisit.Get<IWantedCustomer>().Bounty == 100 && shop.CustomerBudget is >= 125 and <= 150, "wanted customer has its own identity and bid");
            shop.TryDismissCustomer();
            int rentPayments = 0;
            while (week.Day <= 7)
            {
                int day = week.Day, visitorCount = 0;
                while (shop.TryCallNextCustomer())
                {
                    Check(++visitorCount <= 100, $"First-week visitor queue did not drain on day {day}.");
                    if (shop.CurrentVisit.Customer.Id == "landlord")
                    {
                        long beforeRent = week.Player.Credits, rent = shop.GetLease().AmountDue;
                        Check(day == 7 && shop.Conversation.Choose(0), $"Pay first rent on day 7; observed day {day}.");
                        long debit = beforeRent - week.Player.Credits;
                        Check(debit == rent, $"First-week rent debit: expected {rent}, observed {debit}.");
                        rentPayments++;
                    }
                    Talk(shop);
                    if (shop.CurrentVisit != null) Check(shop.TryDismissCustomer(), "visitor can leave");
                }
                shop.SetShutterOpen(false);
                shop.EndDay();
                Check(week.Day == day + 1, $"Expected day {day + 1} after settling day {day}; observed {week.Day}.");
                if (week.Day <= 7) shop.SetShutterOpen(true);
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

        using (var bills = Start("apprentice"))
        {
            bills.Mount(runtime); bills.Shop.Mount(runtime);
            var shop = bills.Shop;
            shop.SetConsoleDay(6);
            var calendar = shop.GetMarket();
            void SetMarket(bool blackout) => calendar.Restore(new JObject
            {
                ["entries"] = blackout ? new JArray(new JObject
                {
                    ["id"] = "ps::market_event/stationWideBlackout", ["start"] = 6, ["end"] = 7
                }) : new JArray()
            }, shop.Day, shop.Catalog);
            long PowerQuote() => shop.Get<ShopNightServices>().QuoteNightServices(true, out _)
                .Single(line => line.Service.Id.Equals(Id("store_service/power"))).Cost;
            SetMarket(false);
            var regularPrice = PowerQuote();
            Check(!calendar.GridPowerInterrupted && regularPrice == 5, $"Normal novice day-6 grid power: expected 5, observed {regularPrice}.");
            SetMarket(true);
            var blackoutPrice = PowerQuote();
            Check(calendar.GridPowerInterrupted && blackoutPrice == 0, $"Blackout day-6 grid power: expected 0, observed {blackoutPrice}.");
        }

        void EndTradingDay(ShopSession shop)
        {
            shop.SetShutterOpen(true);
            while (!shop.CanCloseShutter)
            {
                if (shop.CurrentVisit == null) Check(shop.TryCallNextCustomer(), "mandatory visitor arrives before closing");
                else if (!shop.TryDismissCustomer()) Talk(shop);
            }
            shop.SetShutterOpen(false);
            shop.EndDay();
        }
        using (var rentRun = Start("apprentice", true))
        {
            rentRun.Mount(runtime); rentRun.Shop.Mount(runtime);
            while (rentRun.Day < 7) EndTradingDay(rentRun.Shop);
            Check(!rentRun.Shop.CanEndDay && rentRun.Shop.GetLease().AmountDue == 200, "rent due on first seventh day");
            rentRun.Shop.SetShutterOpen(true);
            FindLandlord(rentRun.Shop);
            snapshot = rentRun.SaveData();
        }
        void FindLandlord(ShopSession shop)
        {
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "landlord") return;
                if (!shop.TryDismissCustomer()) Talk(shop);
            }
            throw new InvalidOperationException("Landlord not in the due day's queue.");
        }
        using (var paid = GameRun.Restore(snapshot, content))
        {
            paid.Mount(runtime); paid.Shop.Mount(runtime);
            long initialCredits = paid.Player.Credits, due = paid.Shop.GetLease().AmountDue;
            Check(paid.Shop.Conversation.Choose(0) && paid.Player.Credits == initialCredits - due && paid.Shop.GetLease().DueDay == 14, "pay rent from the restored dialogue");
            Talk(paid.Shop); paid.Shop.SetShutterOpen(false); paid.Shop.EndDay();
            Check(paid.Day == 8 && paid.Shop.GetLease().Arrears == 0 && paid.Shop.GetLease().WeeklyRent == (int)(200 * 1.05f), "following rent period");
        }
        using (var missed = GameRun.Restore(snapshot, content))
        {
            missed.Mount(runtime); missed.Shop.Mount(runtime);
            long initialCredits = missed.Player.Credits;
            Check(missed.Shop.Conversation.Choose(1) && missed.Shop.GetLease().Arrears == 200 && missed.Player.Credits == initialCredits, "first deferral uses landlord grace");
            Talk(missed.Shop);
            while (missed.Day < 14) EndTradingDay(missed.Shop);
            missed.Shop.SetShutterOpen(true);
            FindLandlord(missed.Shop);
            Check(missed.Shop.Conversation.Choose(1), "decline second rent");
            Talk(missed.Shop);
            using var closed = GameRun.Restore(missed.SaveData(), content);
            Check(closed.Ending == "rent" && !missed.Shop.CanEndDay && !missed.Shop.TryCallNextCustomer(), "eviction survives restore and ends business");
        }

        using (var run = Start("water_merchant", true))
        {
            var shop = run.Shop;
            var grid = run.Player.Inventory;
            Check(run.Player.Credits == 400 && grid.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/labeler"))) && run.Shop.Get<NetworkAccount>().HasNetworkUpgrade(Id("network_upgrade/water_trader")),
                "water merchant inventory, funds and unlock");
            var jug = Find(grid, "water_jug");
            Check(jug.Item.DisplayName == "Localized water jug", "opening jug resolves the game's item name for its tooltip");
            var sample = jug.Item.Get<ILiquidContainer>().Contents;
            var water = content.Chemicals.Get(Id("chemical/water"));
            var initialPurity = sample.GetAmount(water) * 10000L / sample.Volume;
            Check(sample.Volume == 6000000 && initialPurity is >= 9000 and <= 9200, "full low-end rust water");
            var bottles = grid.Placed.Where(p => p.Item.Definition.Id.Id == "large_bottled_water").Select(p => p.Item.Get<ILiquidContainer>().Contents).ToArray();
            var ghost = bottles.Single(s => s.Volume != 0);
            Check(bottles.Length == 2 && ghost.Volume == 2000000 && ghost.GetAmount(water) * 10000L / ghost.Volume is >= 9600 and <= 9799, "one ghostwater and one empty large bottle");
            var kit = Find(grid, "water_test_container");
            var tablets = Find(grid, "water_tablet_container").Item.Get<IItemContents>();
            Check(kit.Item.Get<IItemContents>().ContainedItems.Count() == 10 && tablets.ContainedItems.Count() == 9 &&
                kit.Item.Get<IItemStorageAccess>().FindInput(tablets.ContainedItems.First()) < 0, "packed kits accept the right supplies");
            var stripPanel = kit.Item.Get<IItemInventoryPanel>();
            var tabletPanel = Find(grid, "water_tablet_container").Item.Get<IItemInventoryPanel>();
            Check(stripPanel.Region(0).Width == 10 && stripPanel.Region(0).Height == 2 &&
                tabletPanel.Region(0).Width == 1 && tabletPanel.Region(0).Height == 9 &&
                Find(grid, "water_guide").Item.Get<ReadableDocument>().PageSet.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("ps::document/water_guide")), "water merchant container and reader layouts");
            run.Mount(runtime); shop.Mount(runtime);
            var chosenStrip = kit.Item.Get<IItemContents>().ContainedItems.Last();
            int kitRevision = stripPanel.Revision;
            Check(stripPanel.TryGetPlacement(chosenStrip, out var stripPlace) &&
                shop.TryEject(ShopArea.Storage, kit.OriginIndex % grid.Width, kit.OriginIndex / grid.Width, stripPlace.MainIndex,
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
            bool Drop(SlotPlacement from, SlotPlacement to) => shop.TryDropOn(ShopArea.Storage, from.OriginIndex % grid.Width, from.OriginIndex / grid.Width,
                ShopArea.Storage, to.OriginIndex % grid.Width, to.OriginIndex / grid.Width);
            var strip = Find(grid, "water_test_strip");
            Check(Drop(strip, jug) && strip.Item.Get<IWaterTestStrip>().PurityBasisPoints == initialPurity && !Drop(strip, jug), "one reading per physical strip");
            var tool = Find(grid, "portable_water_purifier");
            Check(Drop(tool, jug) && tool.Item.Get<IPortablePurifier>().Remaining == 15 && !Drop(tool, jug) &&
                jug.Item.Get<ILiquidContainer>().Contents.GetAmount(water) >= 5880000, "portable purifier processes 6 L for 60 charge");
            var pitcher = Find(grid, "water_pitcher");
            var fullBottle = grid.Placed.Single(p => p.Item.Definition.Id.Id == "large_bottled_water" && p.Item.Get<ILiquidContainer>().Contents.Volume > 0);
            var sources = new HashSet<IGameItem> { jug.Item, fullBottle.Item };
            long beforePour = sources.Sum(i => i.Get<ILiquidContainer>().Contents.Volume);
            Check(shop.DropSelection(ShopArea.Storage, sources, ShopArea.Storage, pitcher.MainIndex) == 2 &&
                pitcher.Item.Get<ILiquidContainer>().Contents.Volume == 3000000 && fullBottle.Item.Get<ILiquidContainer>().Contents.Volume == 0 &&
                sources.Sum(i => i.Get<ILiquidContainer>().Contents.Volume) == beforePour - 3000000 &&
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
                !shop.TryDropOn(ShopArea.Storage, edge, bottom, ShopArea.Storage, x, y, 0) &&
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
            Check(shop.TryDropOn(ShopArea.Storage, 12, 8, ShopArea.Storage, x, y, 0) &&
                ReferenceEquals(grid.GetItem(12,8), spare) && ReferenceEquals(machine.GetSlot(0).Item, equipped),
                "explicit drop exchanges them back");
            Check(grid.Export(spare), "remove test spare");
            spare.Destroy();
            int beforePrint = panel.Revision;
            Check(panel.SectionCount == 2 && panel.Region(0).Start == 0 && panel.VisibleWidth(1) == 4 &&
                cell.CanSupply(25) && !cell.CanSupply(26) && !shop.TryExecuteCommand(ShopArea.Storage, x, y, 1) &&
                shop.TryExecuteCommand(ShopArea.Storage, x, y, 0) && cell.CanSupply(21) && !cell.CanSupply(22) && panel.Revision != beforePrint,
                "the small-bottle button consumes four power and refreshes the tray");
            var output = machine.GetSlot(firstOutput).Item;
            Check(output?.Definition.Id.Id == "small_bottled_water" &&
                shop.TryEject(ShopArea.Storage, x, y, firstOutput, ShopArea.Storage, 7 * grid.Width + 3) &&
                grid.GetItem(3,7) == output && machine.GetSlot(firstOutput).Item == null,
                "the visible printed bottle can be taken from its exact output cell");
            for (int i = 0; i < 9; i++)
            {
                var part = content.ItemFactory.Create(Id("item/common_electronic"));
                Check(grid.Place(part, 12, 8) && Drop(grid.Position(part), printer), "upgrade through the counter interaction");
                if (i == 2) Check(shop.TryExecuteCommand(ShopArea.Storage, x, y, 1), "third upgrade unlocks regular bottle");
            }
            Check(shop.TryExecuteCommand(ShopArea.Storage, x, y, 2) && cell.CanSupply(4) && !cell.CanSupply(5), "ninth upgrade unlocks large bottle");
            snapshot = run.SaveData();
        }
        using (var restored = GameRun.Restore(snapshot, content))
        {
            var grid = restored.Player.Inventory;
            Check(Find(grid, "water_test_container").Item.Get<IItemContents>().ContainedItems.Count() == 9 &&
                Find(grid, "water_test_strip").Item.Get<IWaterTestStrip>().PurityBasisPoints.HasValue &&
                Find(grid, "portable_water_purifier").Item.Get<IPortablePurifier>().Remaining == 15 &&
                Find(grid, "bottle_printer").Item.Get<IBottlePrinter>().Upgrades == 9 &&
                Find(grid, "bottle_printer").Item.Get<IItemMachine>().GetSlot(0).Item.Get<IItemPower>().CanSupply(4), "used merchant equipment survives restore");
        }
        using (var inspection = Start("water_merchant"))
        {
            var shop = inspection.Shop;
            var grid = inspection.Player.Inventory;
            inspection.Mount(runtime); shop.Mount(runtime);
            shop.SetShutterOpen(true);
            Call(shop, "mentor"); Talk(shop);
            Call(shop, "food_scav_story"); Talk(shop);
            var water = content.Chemicals.Get(Id("chemical/water"));
            Check(shop.OfferCounterItem(Id("item/bottled_water"), 5, it => it.Get<ILiquidContainer>().SetAmount(water, 100000)), "supplier presents a bottle");
            var kit = Find(grid, "water_test_container");
            Check(shop.TryEject(ShopArea.Storage, kit.OriginIndex % grid.Width, kit.OriginIndex / grid.Width), "take a strip for inspection");
            var strip = Find(grid, "water_test_strip");
            var bottle = Find(shop.FrontCounter, "bottled_water");
            bool Apply(SlotPlacement tool) => shop.TryDropOn(ShopArea.Storage, tool.OriginIndex % grid.Width, tool.OriginIndex / grid.Width,
                ShopArea.FrontCounter, bottle.OriginIndex % shop.FrontCounter.Width, bottle.OriginIndex / shop.FrontCounter.Width);
            Check(Apply(strip) && strip.Item.Get<IWaterTestStrip>().PurityBasisPoints == 10000 &&
                !Apply(Find(grid, "portable_water_purifier")) && shop.IsCustomerStock(bottle.Item), "inspect consigned stock and preserve ownership");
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
            Check(shop.DropOn(new ShopWindowTarget(area, cell), target, 0) == ItemDropResult.Accept, "insert cell through the nested window");
            Check(shop.TryExecutePanelCommand(target, controls, 0), "execute the nested printer's command");
            var printed = printer.Get<IItemMachine>().GetSlot(1).Item;
            Check(printed?.Definition.Id.Id == "small_bottled_water" && shop.TryEject(area, x, y, 1, ShopArea.Counter, null, target) &&
                shop.GetGrid(ShopArea.Counter).Contains(printed), "take the actual child printer's output to the counter");
            Check(shop.DropOn(outer, target, 0) == ItemDropResult.Reject, "a window cannot receive its own ancestor");
            Check(baySlots.TryExportItem(slot, out var removed) && removed == printer &&
                !shop.CanOpenWindow(target) && !shop.TryExecutePanelCommand(target, controls, 0),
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
        Console.WriteLine("BASE OPENINGS PASS days 1–3 visits, wholesale, inspection and a continuous apprentice run through first rent; eviction, water, printing and upgrades.");
    }
}
