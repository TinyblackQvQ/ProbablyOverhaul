// TEMP-PARITY: REV13
using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Trading;

internal static partial class Program
{
    private static ResourceId Id(string path) => ResourceId.Parse("ps::" + path);
    private static readonly ResourceId Buyer = Id("customer/lower_level_flexi_buyer");
    private static int checks;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        checks++;
    }
    private sealed class VisitingFishShape : ProbablyOverhaul.Agriculture.IAnimalGrowthShape
    {
        public IItemFlip Flip => null;
        public ShapeGrid Grid { get; } = ShapeGrid.Rectangle(1,1);
        public int Rotation { get; set; }
        public int Stage { get; private set; } = -1;
        public ShapeGrid PreviewStage(int desiredStage) => Grid;
        public void CommitStage(int desiredStage) => Stage = desiredStage;
    }

    private sealed class UnskinnedSocket : IItemInventoryPanel
    {
        public int SectionCount => 1;
        public SlotGrid Region(int section) => new SlotGrid(0,1,1);
        public int VisibleWidth(int section) => 1;
        public string SectionTitleKey(int section) => null;
        public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) { placement = default; return false; }
        public int Revision => 0;
    }

    private sealed class VisitingBudget : TradeAbility, INegotiableBudget
    {
        private long funds = 200;
        public override long? Funds => funds;
        public bool TryAdjustBudget(int percentChange) { funds += funds * percentChange / 100; return true; }
        protected override Action ApplyPurchase(TradeReceipt trade) => null;
        protected override Action ApplySale(TradeReceipt trade) => null;
    }

    private sealed class WarrantExtension : ContentMod
    {
        internal WarrantExtension() : base("test","ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.NightServices,w => w.Register(new NightServiceDefinition(
                new ResourceId("test","store_service","overnight"),"Night shift",_ => 7,(s,selected) => {
                    var flags = s.Player.Get<StoryFlags>();
                    flags.Set("test.settlements",flags.Get<int>("test.settlements")+1);
                    flags.Set("test.selected",selected);
                },s => s.Player.Get<StoryFlags>().Get<bool>("test.service"))));
            plan.OnRegister(BuiltInFlows.Items, w => {
                w.Items.Get(Id("item/tilapia")).Extend(b => {
                    b.Remove<IItemShape>();
                    b.Add<IItemShape>(new VisitingFishShape());
                });
                var chemicals = w.Chemicals;
                var water = chemicals.Get(Id("chemical/water"));
                w.Items.Get(Id("item/caffeine_pill")).Extend(b => {
                    b.Remove<IBlendableIngredient>();
                    var sample = new GameLiquid(chemicals);
                    sample.SetAmount(water, 27);
                    b.Add<IBlendableIngredient>(new BlendableIngredient(sample));
                });
            });
            plan.OnRegister(BuiltInFlows.Items, RegisterCrateFixture);
            plan.OnRegister(BuiltInFlows.ShopOrders, w => w.Register(new ShopOrderDefinition(
                PackedBandageOrder, Id("faction/lower_level"), w.Texts.Bind(PackedBandageOrder, "title"),
                null, 1, 1, 9, 0, item => item.Definition.Id.Equals(Id("item/bandage_item")))));
            var extraNotice = new ResourceId("test","wanted_notice","optional");
            plan.OnRegister(BuiltInFlows.WantedNotices,w => w.Register(new WantedNotice(extraNotice,"Optional notice","9999")));
            plan.OnRegister(BuiltInFlows.Items,w => w.Register(new ItemDefinition(new ResourceId("test","item","test_poster"), ShapeGrid.SingleCell, b =>
                b.Add<IWantedBulletin>(new WantedBulletin(extraNotice,Id("wanted_notice/wanted4"))))));
            plan.OnRegister(BuiltInFlows.Items,w => w.Register(new ItemDefinition(new ResourceId("test","item","letter"), ShapeGrid.SingleCell, b =>
                b.Add<ReadableDocument>(new ReadableDocument(ProbablyOverhaul.Resources.ResourceId.Parse("ps::document/note"), item => (item.Description, "custom signature"))))));
            plan.OnRegister(BuiltInFlows.Customers,w => {
                var visitor = new CustomerDefinition(new ResourceId("test","customer","warrant_check"), "Visitor", _ => { })
                    { Trade = new CustomerTrade((_, item) => TradeValue.Of(item), _ => 1000) };
                visitor.Extend(v => {
                    v.Set<IWantedCustomer>(new WantedCustomer(v,50));
                    if ((bool?)v.Data["ownBudget"] == true) v.Set<ITradeAbility>(new VisitingBudget());
                    var subject = new CounterSecuritySubject { HolsterResumesDialogue = true };
                    v.Set<ICounterSecuritySubject>(subject);
                    v.Set<IArrestConversation>(subject);
                    v.Set<ITradeReputation>(new FactionTradeReputation(Id("faction/lower_level")));
                });
                w.Register(visitor);
            });
        }
    }
    public static void Main()
    {
        using var bus = new EventBus(e => throw e);
        var runtime = new ItemRuntimeContext(bus);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(plan => {
            plan.OnRegister(BuiltInFlows.StartingScenarios, w => w.Register(new StartingScenarioDefinition(Id("scenario/check"))));
            plan.OnRegister(BuiltInFlows.Difficulties, w => w.Register(new DifficultyDefinition(Id("difficulty/check"))));
            plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Id("item/check_trader"), ShapeGrid.SingleCell,
                builder => builder.Add<ITradeAbility>(new Wallet(20)))));

            plan.OnRegister(BuiltInFlows.Items, w => {
                var display = new StockItemDefinition(Id("item/display_food_check"), "Display food", ShapeGrid.Rectangle(1, 1)) { DefaultUnitValue = 150 };
                display.AddCategory(w.Categories.Get(Id("category/food")));
                w.Register(display);
            });
            plan.OnRegister(BuiltInFlows.Customers, w => {
                var trader = new CustomerDefinition(Id("customer/trade_check"), "Trader", _ => { })
                    { Trade = new CustomerTrade((_, item) => item.Definition.Id.Id == "scav_token" ? 100 : (long?)null, _ => 75) };
                trader.Extend(visit => {
                    if (!visit.Data.Value<bool>("talk")) return;
                    visit.Set<IConversation>(new Conversation("hello", key =>
                        new DialogueLine("Trader", key, key == "hello" ? "offer" : null)
                        { Enter = () => visit.Data["entered"] = visit.Data.Value<int>("entered") + 1 }));
                });
                w.Register(trader);

            });
        }), new WarrantExtension() });
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(Id("scenario/check")); setup.SelectDifficulty(Id("difficulty/check"));
        using var initial = GameRun.Create(setup.CreateRequest(), content);
        CheckActorContracts(content, initial);
        string jacksonFlag = ProbablyOverhaul.Story.Content.ShopStoryContent.JacksonIntroduced;
        Check(content.Shop.TryGetOutsideDestination(Id("outside_destination/dr_jackson"), out var jackson) &&
            !jackson.Discovered.Value(initial.Shop), "The tutorial starts before the Jackson introduction");
        setup.TrySetSkipIntro(true);
        using (var customSkip = GameRun.Create(setup.CreateRequest(), content))
        {
            var flags = customSkip.Player.Get<StoryFlags>();
            Check(flags.Get<bool>(jacksonFlag) && jackson.Discovered.Value(customSkip.Shop), "A custom scenario inherits skipped introductions");
            flags.Set(jacksonFlag, false);
            using var resumed = GameRun.Restore(customSkip.SaveData(), content);
            Check(!jackson.Discovered.Value(resumed.Shop), "Jackson discovery follows the saved story state");
        }
        JObject Fresh(int day)
        {
            var snapshot = initial.SaveData();
            snapshot["day"] = day;
            return snapshot;
        }
        void Play(JObject snapshot, JObject shopSave, Action<GameRun, ShopSession> play, Action<GameRun> arrange = null)
        {
            if (shopSave != null) snapshot["shop"] = shopSave.DeepClone();
            using var run = GameRun.Restore(snapshot, content);
            arrange?.Invoke(run);
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            shop.SetShutterOpen(true);
            play(run, shop);
        }
        Play(Fresh(1), null, (_, shop) =>
        {
            Check(shop.TryWelcomeCustomer(Id("customer/trade_check")), "welcome crate seller");
            CheckCrateDrop(shop);
        });
        Play(Fresh(1),null,(run,shop) =>
        {
            var factory = shop.ItemFactory;
            IGameItem bottle = null, tablet = null;
            Check(shop.GiveCounterItem(Id("item/bottled_water"),ShopArea.Counter,i => bottle = i),"place a bottle on the scale");
            Check(shop.GiveCounterItem(Id("item/water_tablet"),ShopArea.FrontCounter,i => tablet = i),"place a purification tablet on the front counter");
            var liquid = bottle.Get<ILiquidContainer>();
            var chemicals = liquid.Contents.Catalog;
            var water = chemicals.Get(Id("chemical/water")); var microbes = chemicals.Get(Id("chemical/microbe"));
            var chlorine = chemicals.Get(Id("chemical/chlorine"));
            liquid.SetAmount(water,150000); liquid.SetAmount(microbes,10000);
            int from = shop.FrontCounter.Position(tablet).OriginIndex, to = shop.Counter.Position(bottle).OriginIndex;
            Check(shop.TryDropOn(ShopArea.FrontCounter,from % shop.FrontCounter.Width,from / shop.FrontCounter.Width,
                ShopArea.Counter,to % shop.Counter.Width,to / shop.Counter.Width) && liquid.Contents.GetAmount(chlorine)==15000,"drop tablet into mounted shop bottle");
            shop.OnFixedUpdate(10);
            Check(liquid.Contents.GetAmount(chlorine)==0 && liquid.Contents.GetAmount(microbes)<10000,"chlorine reacts inside the mounted shop");
            using var fish = factory.Create(Id("item/tilapia"));
            var growth = fish.Get<ProbablyOverhaul.Agriculture.IAquaticGrowth>();
            var body = (VisitingFishShape)fish.Shape;
            growth.Move(default);
            Check(body.Stage == -1, "detached growth leaves the footprint unchanged");
            var space = new SlotStorage(new[] { new BasicSlot() });
            var grid = new SlotGrid(0, 1, 1);
            Check(space.TryPutGrid(fish, grid, 0, 0, 0), "place external fish shape");
            growth.Move(new ProbablyOverhaul.Agriculture.AnimalEnclosure(space, grid));
            Check(body.Stage == 2, "fish growth commits the replacement footprint");
            space.TryExport(0, out _);
            var printer = factory.Create(Id("item/bottle_printer"));
            var battery = factory.Create(Id("item/energy_credit"));
            Check(shop.Storage.Place(printer,0,0) && shop.Storage.Place(battery,3,0), "place printer and loose battery");
            var inventory = new InventorySurface(shop, ShopArea.Storage);
            var socket = new InventorySurface(shop,new ShopWindowTarget(ShopArea.Storage, printer),new UnskinnedSocket(),printer.Storage,0);
            Check(socket.IsSocket && shop.PackSelection(inventory,socket,new System.Collections.Generic.HashSet<IGameItem> { battery }) == 1 &&
                socket.At(0,0) == battery,"reskinned socket accepts equipment without a backdrop");
            using var normal = factory.Create(Id("item/dream_dust"));
            using var restoredNormal = factory.Restore(factory.Save(normal));
            Check(normal.Get<IBlendableIngredient>().Composition.Volume == 2000 &&
                JObject.DeepEquals(factory.Save(normal), factory.Save(restoredNormal)), "own ingredient initializer runs on creation and restore preserves sampled composition");
            using var pill = factory.Create(Id("item/caffeine_pill"));
            using var restoredPill = factory.Restore(factory.Save(pill));
            long beforeMix = liquid.Contents.GetAmount(water);
            Check(restoredPill.Get<IItemTargetTool>().TryUseOn(bottle) && liquid.Contents.GetAmount(water) == beforeMix + 27,
                "dissolution uses the registered replacement ingredient after save and restore");
            var box = factory.Create(Id("item/water_test_container"));
            var strip = factory.Create(Id("item/water_test_strip"));
            Check(box.Get<IItemStorageAccess>().TryPutItem(strip,0) && TradeValue.Of(box)==4,"marked storage contributes fresh strip to actual trade value");
            var editable = (IItemValueOverride)box;
            editable.CustomUnitValue = 19;
            using (var loaded = factory.Restore(factory.Save(box)))
            {
                Check(loaded.UnitValue == 19, "per-instance value survives item save");
                ((IItemValueOverride)loaded).CustomUnitValue = null;
                Check(loaded.UnitValue == 1, "clearing the override restores the item's price");
            }
            using var letter = factory.Create(new ResourceId("test","item","letter"));
            letter.CustomDescription = "body\\nfinal paragraph";
            var document = (ItemDocumentWindow)ItemWindows.Build(letter);
            Check(document.ReadText(letter) == (letter.Description, "custom signature"), "default document window preserves the registered text builder");
            box.Destroy();
        });
        Play(Fresh(1),null,(run,shop) =>
        {
            var displayed = shop.ItemFactory.Create(Id("item/wanted_paper")).Get<IWantedBulletin>().Read(shop);
            var extra = new ResourceId("test","wanted_notice","optional");
            Check(shop.Catalog.Results.Get(BuiltInFlows.WantedNotices)[extra].PrintedReward == "9999" && displayed.Count==9 &&
                displayed.Select(n => n.Id.Id).SequenceEqual(Enumerable.Range(1,9).Select(i => "wanted"+i)), "base paper selects its nine named entries even with an external notice registered");
            var custom = shop.ItemFactory.Create(new ResourceId("test","item","test_poster")).Get<IWantedBulletin>().Read(shop);
            Check(custom.Count==2 && custom[0].Id.Equals(extra) && custom[1].Id.Equals(Id("wanted_notice/wanted4")),"another paper selects a different roster and order");
            void Welcome(bool ownBudget = false)
            {
                shop.QueueCustomer(new ShopVisit(new ResourceId("test","customer","warrant_check"), new JObject { ["ownBudget"] = ownBudget }),next:true);
                Check(shop.TryCallNextCustomer(),"receive external customer without a posted notice");
            }
            Welcome();
            ShopVisit guest = shop.CurrentVisit;
            run.Player.Get<StoryFlags>().Set("tutorial.bargainingIntroduced",true);
            IGameItem kit = null;
            shop.GiveCounterItem(Id("item/water_test_container"),ShopArea.Counter,i => kit = i);
            kit.Get<IItemStorageAccess>().TryPutItem(shop.ItemFactory.Create(Id("item/water_test_strip")),0);
            Check(shop.TryQuoteTrade(kit,out var direction,out long price) && price==4,"registered buyer quotes contents on the counter");
            var chilled = shop.ItemFactory.Create(Id("item/soda_red"));
            chilled.Get<ProbablyOverhaul.Nutrition.IRefrigeratedProduct>().KeepCold(ProbablyOverhaul.Nutrition.RefrigeratorZone.Chill);
            Check(shop.Counter.PlaceInFirstSpace(chilled) && chilled.UnitValue == 18 && shop.TryQuoteTrade(chilled, out _, out long coldPrice) &&
                coldPrice == 18, "counter quotes the same chilled price shown on the soda");
            var addon = new object();
            chilled.SetValueModifier(addon, 20);
            Check(shop.TryQuoteTrade(chilled, out _, out coldPrice) && coldPrice == 21, "live quote includes a second independent price contribution");
            chilled.Destroy();
            var flags = run.Player.Get<StoryFlags>();
            var warrant = (WantedCustomer)guest.Get<IWantedCustomer>();
            warrant.Bounty = 812;
            long cash = run.Player.Credits;
            Check(!shop.Get<CounterSecuritySession>().TryAct(run.Player,guest,CounterAction.Draw),"locked sidearm");
            Check(shop.Get<CounterSecuritySession>().TryAct(run.Player,guest,CounterAction.Report) && run.Player.Credits==cash,"bounty awaits escort");
            Check(!shop.Get<CounterSecuritySession>().TryAct(run.Player,guest,CounterAction.Report),"resolved report cannot pay twice");
            Check(shop.CurrentVisit == guest && !shop.TryDismissCustomer(),"reported visitor waits for the patrol");
            Check(shop.Conversation.Advance() && shop.Conversation.Advance() && shop.Conversation.Current.Position == ProbablyOverhaul.Dialogue.DialogueSpeakerPosition.Security &&
                shop.Conversation.Advance() && shop.CurrentVisit == null && run.Player.Credits == cash+812,"patrol takes the visitor away before the reward");
            Welcome();
            ((WantedCustomer)shop.CurrentVisit.Get<IWantedCustomer>()).IsWanted = false;
            cash = run.Player.Credits;
            Check(shop.Get<CounterSecuritySession>().TryAct(run.Player,shop.CurrentVisit,CounterAction.Report) && run.Player.Credits==cash,"false report awaits escort");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            Check(run.Player.Credits==cash-50,"revoked warrant follows false report rules");
            Welcome(); guest = shop.CurrentVisit;
            flags.Set(ProbablyOverhaul.Story.Content.ShopStoryContent.SidearmUnlocked,true);
            Check(shop.Get<CounterSecuritySession>().TryAct(run.Player,guest,CounterAction.Draw) && shop.Get<CounterSecuritySession>().IsAiming,"draw for this visit");
            Check(shop.TryQuoteTrade(kit,out _,out var afterDraw) && afterDraw==price,"drawing preserves prices");
            Check(shop.Get<CounterSecuritySession>().TryAct(run.Player,guest,CounterAction.Holster) && !shop.Get<CounterSecuritySession>().IsAiming,"holster without shooting");
            Check(shop.ActiveTrade.TryBargain(guest,BargainOffer.Discount,25),"offer customer a discount");
            Check(shop.Conversation.IsActive && shop.CanDiscussTrade && shop.TryQuoteTrade(kit,out direction,out price) && price == 3,
                "discount is in the active quote while the customer is still speaking");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            Check(shop.TryQuoteTrade(kit,out direction,out price) && price==3,"bargain changes the actual quotation");
            double before = run.Player.Reputation.ForFaction(Id("faction/lower_level")).Amount;
            Check(shop.TryTradeAt(kit,direction,price) && run.Player.Reputation.ForFaction(Id("faction/lower_level")).Amount>before,"receipt applies the buyer's faction standing");
            long priorEvidence = shop.Get<ShopInvestigation>().Outstanding;
            Check(shop.Get<CounterSecuritySession>().TryAct(run.Player,guest,CounterAction.Draw) &&
                shop.Get<CounterSecuritySession>().TryAct(run.Player,guest,CounterAction.Shoot) &&
                shop.Conversation.IsActive && !shop.Get<CounterSecuritySession>().IsAiming && shop.Get<ShopInvestigation>().Outstanding == priorEvidence,
                "civilian shooting starts the inspection before settlement");
            while (shop.Conversation.IsActive) Check(shop.Conversation.Advance(), "complete the shooting investigation");
            Check(shop.Get<ShopInvestigation>().Outstanding == priorEvidence + 250 && shop.CurrentVisit != guest, "officers settle the manslaughter charge");
            Welcome(ownBudget:true);
            var visitor = shop.CurrentVisit;
            Check(shop.CustomerBudget == 200 && shop.ActiveTrade.TryBargain(visitor, BargainOffer.Discount,25) &&
                shop.CustomerBudget == 300 && visitor.Budget == 1000, "bargaining adjusts the active mod participant's budget");
        });
        Play(Fresh(1),null,(run,shop) =>
        {
            var sleeper = Id("perk/short_sleeper");
            int Penalty()
            {
                var attendance = new RegularVisitorAttendance(run.Player,3,1);
                bus.Publish(attendance); return attendance.OutingPenalty;
            }
            Check(Penalty()==1 && run.Player.TryAddPerk(sleeper) && Penalty()==0 &&
                run.Player.TryRemovePerk(sleeper) && Penalty()==1,"install and remove Short Sleeper attendance behavior");
            Check(shop.Catalog.TryGetPhoneContact(51189,out var contact) && contact.Answer.Value(shop, false)==null,"Odin's number before introduction");
            var flags = run.Player.Get<StoryFlags>();
            flags.Set("odin.available", true);
            var phone = new DialogueSession();
            phone.Open(contact.Answer.Value(shop, false));
            Check(phone.Current.Text.Key=="odin_regular1" && phone.Choose(0) &&
                flags.Get<int>("odin.visitDay")==shop.Day+2 && contact.Answer.Value(shop, false)==null,"51189 appointment enters conversation and sets cooldown");
            phone.Close();
            flags.Set("test.service",true);
            CloseBusiness(shop);
            var extra = shop.Catalog.Results.Get(BuiltInFlows.NightServices).Single(s => s.Id.Source=="test");
            foreach (var service in shop.Catalog.Results.Get(BuiltInFlows.NightServices))
                if (service.Available.Value(shop)) shop.Get<ShopNightServices>().SelectNightService(service,ReferenceEquals(service,extra));
            long cash = run.Player.Credits;
            shop.EndDay();
            Check(flags.Get<int>("test.settlements")==1 && flags.Get<bool>("test.selected") && cash-run.Player.Credits==7,"selected external service charged and resolved once");
            shop.SetShutterOpen(true);
            NextDay(shop);
            Check(flags.Get<int>("test.settlements")==2 && !flags.Get<bool>("test.selected"),"service receives the unchecked result on the next night");
        });
        JObject saved = null, counter = null;
        void Save(GameRun run, ShopSession shop) { saved = run.SaveData(); counter = shop.SaveData(); }
        bool WaitingFor(ShopSession shop, string id) => shop.SaveData()["waiting"] is JArray visits &&
            visits.Any(visit => visit.Value<string>("customer") == Id("customer/" + id).FullId);
        void Call(ShopSession s, string id) => Check(s.TryCallNextCustomer() && s.CurrentVisit.Customer.Equals(Id("customer/" + id)), id);
        void CallScheduled(ShopSession shop, string id)
        {
            Check(WaitingFor(shop, id), id + " is scheduled");
            while (shop.TryCallNextCustomer() && shop.CurrentVisit.Customer.Id != id)
                while (shop.CurrentVisit != null && !shop.TryDismissCustomer())
                    Check(shop.Conversation.Advance(), "finish the preceding visitor's dialogue");
            Check(shop.CurrentVisit?.Customer.Id == id, "call scheduled visitor " + id);
        }
        void Step(ShopSession s, int n) { for (int i = 0; i < n; i++) Check(s.Conversation.Advance(), "advance " + i); }
        void Finish(ShopSession s)
        {
            for (int i = 0; i < 32 && s.Conversation.IsActive; i++) Step(s, 1);
            Check(s.CurrentVisit == null, "finished visit");
        }

        void CloseBusiness(ShopSession shop)
        {
            for (int i = 0; i < 96 && !shop.CanCloseShutter && !shop.ClosedForDay; i++)
            {
                if (shop.CurrentVisit == null) Check(shop.TryCallNextCustomer(), "mandatory visitor is queued");
                else if (!shop.TryDismissCustomer()) Check(shop.Conversation.Advance(), "finish required opening dialogue");
            }
            shop.SetShutterOpen(false);
            Check(shop.ClosedForDay, "business closed for today");
        }
        void NextDay(ShopSession shop)
        {
            CloseBusiness(shop);
            // These story assertions isolate dialogue payments from optional service charges.
            foreach (var service in shop.Catalog.Results.Get(BuiltInFlows.NightServices))
                if (service.Available.Value(shop)) shop.Get<ShopNightServices>().SelectNightService(service, false);
            shop.EndDay();
            // This fixture asserts the fixed story queue. Market visits are exercised in the calendar fixture.
            shop.GetMarket().Restore(null,shop.Day,shop.Catalog);
            shop.SetShutterOpen(true);
        }

        Play(Fresh(1), null, (run, shop) => {
            shop.QueueCustomer(new ShopVisit(Id("customer/trade_check"), new JObject { ["talk"] = true, ["line"] = "custom data" }), next: true);
            Call(shop, "trade_check"); Step(shop, 1);
            Check(shop.CurrentVisit.Get<IConversation>().Cursor == "offer" && shop.CurrentVisit.Data.Value<int>("entered") == 2, "registered conversation owns cursor and entry effects");
            Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            Check(shop.Conversation.Current.Text.Key == "offer" && shop.CurrentVisit.Data.Value<int>("entered") == 2 &&
                (string)shop.CurrentVisit.Data["line"] == "custom data", "restore binds the same dialogue position without replay or overwriting mod data");
            Step(shop, 1);
            Check(shop.CurrentVisit.Get<IConversation>().Finished, "custom conversation finishes on its owner");
        });
        Play(Fresh(1), null, (run, shop) => {
            int updates = 0;
            shop.TradeOpened += session => session.ItemChanged += (actor, item) => {
                Check((actor == run.Player || actor == shop.CurrentVisit) && item != null, "counter event identifies participant and physical item");
                updates++;
            };
            Check(shop.TryWelcomeCustomer(Id("customer/trade_check")), "open trade");
            using var sampleToken = shop.ItemFactory.Create(Id("item/scav_token"));
            var offerPresence = new List<bool>();
            using var onOffer = run.Player.HeldItems.Observe(sampleToken.Definition, offerPresence.Add);
            Check(shop.OfferCounterItem(Id("item/scav_token"), 35) && shop.OfferCounterItem(Id("item/scav_token"), 0), "two distinct offers");
            Check(!shop.TryMove(ShopArea.FrontCounter, 0, 0, ShopArea.Storage, 0, 0), "unpaid stock stays in shop custody");
            Check(shop.TryMove(ShopArea.FrontCounter, 0, 0, ShopArea.Counter, 0, 0), "weigh item");
            Check(shop.TryTakeCustody(shop.Counter.GetItem(0, 0)), "visitor can hold an item without selling it");
            Check(offerPresence.SequenceEqual(new[] { false }), "visitor offers and weighing never grant title to the player");
            Check(updates == 4, "successful placements, moves and custody changes emit one event each");
            Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            var bought = shop.Counter.GetItem(0, 0);
            var unsold = shop.FrontCounter.GetItem(1, 0);
            var titleChanges = new List<bool>();
            using var titleWatch = run.Player.HeldItems.Observe(bought, titleChanges.Add);
            Check(!run.Player.HeldItems.Contains(unsold) && !run.Player.HeldItems.Contains(bought), "restored visitor stock excluded from possession");
            Check(shop.IsCustomerStock(bought) && shop.IsCustomerStock(unsold), "both titles survive restore");
            Check(!shop.TryTrade(bought) && shop.TryReleaseCustody(bought) && shop.TryConsign(bought, 35), "custody survives loading and can be released without payment");
            int events = 0;
            int playerBuys = 0, playerSells = 0, customerBuys = 0;
            using var onBuy = run.Player.Get<ITradeAbility>().Purchased.Subscribe(_ => playerBuys++);
            using var onSell = run.Player.Get<ITradeAbility>().Sold.Subscribe(_ => playerSells++);
            using var onCustomerBuy = shop.CurrentVisit.Get<ITradeAbility>().Purchased.Subscribe(_ => customerBuys++);
            using var listener = shop.TradeCompleted.Subscribe(e => {
                events++; Check(e.Item == bought && e.Visit == shop.CurrentVisit, "receipt identifies exact instance and occurrence");
                Check(!shop.TryTrade(bought), "no duplicate commit inside receipt");
            });
            run.Player.SetCredits(34);
            Check(!shop.TryTrade(bought) && shop.IsCustomerStock(bought) && events == 0, "declined purchase changes nothing");
            run.Player.SetCredits(100);
            Check(shop.TryTrade(bought) && !shop.IsCustomerStock(bought) && shop.Player.Credits == 65, "purchased item transferred");
            Check(!shop.TryTrade(bought) && shop.CustomerBudget == 92 && events == 1, "full-price sale exceeds budget");
            Check(shop.TryTrade(bought, true) && shop.Player.Credits == 157 && shop.CustomerBudget == 0 && events == 2, "confirmed lower sale");
            Check(titleChanges.SequenceEqual(new[] { false, true, false, true, false }),
                "release, consignment, purchase and sale publish title once each; rejected deals publish nothing");
            Check(playerBuys == 1 && playerSells == 1 && customerBuys == 1, "committed purchases and sales observable on the participants");
            Check(shop.CurrentVisit.Purchases.Sales.Count == 1 && ReferenceEquals(shop.CurrentVisit.Purchases.Sales[0].Item, bought) && bought.Lifecycle == ItemLifecycle.Alive, "buyer receives the live instance");
            Check(!shop.TryTrade(bought) && !shop.Counter.Placed.Any(), "sold item cannot be submitted twice");
            Check(shop.TryDismissCustomer() && !shop.FrontCounter.Placed.Any() && unsold.Lifecycle == ItemLifecycle.Destroyed && bought.Lifecycle == ItemLifecycle.Alive, "sold goods held for feedback after departure, unsold stock withdrawn");
            Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            int reviews = 0;
            IGameItem reviewed = null;
            using var listener = shop.ReviewingSales.Subscribe(e => {
                var batch = e.Buyers.Single();
                var sale = batch.Sales.Single();
                reviewed = sale.Item;
                Check(batch.Day == 1 && batch.Customer.Equals(Id("customer/trade_check")) && sale.Paid == 92 &&
                    reviewed.Lifecycle == ItemLifecycle.Alive && reviewed.Definition.Id.Equals(Id("item/scav_token")), "review receives buyer, actual price and restored live goods");
                reviews++;
            });
            CloseBusiness(shop);
            shop.SetShutterOpen(true);
            Check(!shop.IsShutterOpen && reviews == 0, "the shutter stays closed for the rest of the day");
            shop.EndDay();
            Check(reviews == 0, "closed morning waits for opening");
            shop.SetShutterOpen(true); shop.SetShutterOpen(true);
            Check(reviews == 1 && reviewed.Lifecycle == ItemLifecycle.Destroyed, "business opening settles prior sales once");
        });
        Play(Fresh(1), null, (run, shop) => {
            Call(shop, "mentor"); Step(shop, 3);
            Check(!shop.FrontCounter.Placed.Any() && !shop.TryDismissCustomer(), "mandatory fourth line before grant");
            Step(shop, 1);
            Check(shop.FrontCounter.Placed.Count() == 2, "two pages on leaving line four");
            Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            Check(shop.Conversation.Current.Text.Key == "dialog_mentor_intro_5" && shop.FrontCounter.Placed.Count() == 2, "resume mentor cursor without granting pages again");
            Finish(shop);
            Check(run.Get<StoryProgress>().Status(Id("story/mentor/opening")) == StoryStatus.Finished, "mentor completed");
        });
        Play(Fresh(6), null, (run, shop) => {
            var queue = (JArray)shop.SaveData()["waiting"];
            Check(queue.Count(v => v.Value<string>("customer") == Buyer.FullId) >= 2,
                "REV13 tutorial and weekly schedules both contribute a day-six buyer");
            // Exercise two successive occurrences independently of other visitors on the native schedule.
            shop.QueueCustomer(new ShopVisit(Buyer), next: true);
            shop.QueueCustomer(new ShopVisit(Buyer, new JObject { ["serial"] = 17 }), next: true);
            Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            Call(shop, Buyer.Id); Check((int)shop.CurrentVisit.Data["serial"] == 17, "front insertion survives saves");
            shop.CurrentVisit.Data["serial"] = 22;
            Check(shop.TryDismissCustomer(), "dismiss first queued occurrence");
            Call(shop, Buyer.Id);
            Check(shop.CurrentVisit.Data["serial"] == null, "separate occurrence state");
            Check(shop.CustomerBudget >= 96 && shop.CustomerBudget <= 116, "day-six native budget range");
            Step(shop, 2); Check(!shop.Conversation.IsActive && (string)shop.CurrentVisit.Data["kind"] == "food", "recurring buyer opens trade");
            Save(run, shop);
        });
        Play(saved, counter, (_, shop) => Check(!shop.Conversation.IsActive && shop.CurrentVisit.Customer.Equals(Buyer), "buyer resumes trade after greeting"));
        Play(Fresh(43), null, (run, shop) => {
            CallScheduled(shop, "georgioLoan"); Step(shop, 4);
            Check(shop.Conversation.Current.Choices.Count == 3 && !shop.Conversation.Advance(), "loan choice");
            Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            Check(shop.Conversation.Choose(0), "quarter loan");
            Step(shop, 2); Check(run.Player.Credits == 600, "await Georgio's second response");
            Step(shop, 1); Check(run.Player.Credits == 450 && shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/scav_token"))) &&
                shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/handnote")) && p.Item.Get<HandwrittenNote>().Heading == "note_georgio_iou_title"), "paid with IOU and token");
            Finish(shop); Save(run, shop);
        });
        saved["day"] = 68;
        Play(saved, null, (run, shop) => {
            Check(!WaitingFor(shop, "georgioLoanPayback"), "no early repayment at exactly 25 days");
            NextDay(shop); CallScheduled(shop, "georgioLoanPayback"); Step(shop, 3);
            Check(run.Player.Credits == 450, "no payment before fourth line");
            Step(shop, 1); Check(run.Player.Credits == 1050, "quadruple payment"); Finish(shop);
        });
        Play(Fresh(3), null, (run, shop) => {
            Call(shop, "mentor_visual_inspection"); Finish(shop);
            foreach (var id in new[] { "story_cigarette_vendor", "spacerFoodI", "scavGeneral", "wanted3" })
            { Call(shop, id); Check(shop.TryDismissCustomer(), "dismiss the preceding scheduled visitor"); }
            Call(shop, "eleanorBailOfficer"); Step(shop, 2);
            run.Player.SetCredits(499);
            Check(!shop.Conversation.Choose(0) && !shop.Conversation.Choose(1), "blocked choices recheck wallet and standing");
            run.Player.SetCredits(500); Check(shop.Conversation.Choose(0), "post bail");
            Check(run.Player.Credits == 0, "charge on choice"); Finish(shop); NextDay(shop);
            CallScheduled(shop, "insuranceIntroduction");
            Finish(shop);
            Check(shop.IsServiceUnlocked(Id("store_service/insurance")), "insurance dialogue unlock");
            CallScheduled(shop, "eleanorFreed"); Save(run, shop);
        }, run => { var flags = run.Player.Get<StoryFlags>(); flags.Set("eleanor.arrested", true); flags.Set("eleanor.arrestDay", 1); });
        Play(saved, counter, (run, shop) => {
            Check(run.Player.Get<StoryFlags>().Get<int>("eleanor.helped") == 1 && !run.Player.Get<StoryFlags>().Get<bool>("eleanor.arrested"), "freed arrival once");
            Finish(shop);
        });
        for (int option = 0; option < 3; option++)
        {
            int selected = option;
            Play(Fresh(48), null, (run, shop) => {
                CallScheduled(shop, "georgioSerpicoLetter");
                Check(shop.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Equals(Id("item/handnote")) &&
                    p.Item.Get<HandwrittenNote>().Body?.Contains("note_serpico_letter_body_1") == true) == 1, "letter delivered at start");
                Step(shop, 3);
                Check(shop.Conversation.Current.Text.Key.EndsWith(selected == 1 ? "unable_1" : "offer_1"), "wound threshold");
                Step(shop, selected == 1 ? 2 : 1);
                if (selected == 1) run.Player.Reputation.ForFaction(Id("faction/lower_level")).ChangeRaw(40);
                Check(shop.Conversation.Choose(selected), "delivery option"); Finish(shop);
                Check(run.Player.Credits == (selected == 0 ? 450 : 600), "delivery charge");
                Check(run.Player.Get<StoryFlags>().Get<int>("serpico.foodKcal") == (selected == 2 ? 0 : 2000), "food delivered");
                Save(run, shop);
            }, r => r.Player.Properties.Set(ProbablyOverhaul.Scavenging.ScavengingInjuries.Condition, new ProbablyOverhaul.Scavenging.WoundCondition(selected == 1 ? 6 : 5, false)));
            saved["day"] = 52;
            Play(saved, null, (run, shop) => {
                if (selected == 2) { Check(!WaitingFor(shop, "serpicoOfficerReturn"), "officer stays away when unfed"); return; }
                CallScheduled(shop, "serpicoOfficerReturn"); Finish(shop);
                NextDay(shop); NextDay(shop);
                CallScheduled(shop, "serpico7"); Step(shop, 5);
                Check(!shop.Conversation.Choose(2), "security option requires standing");
                run.Player.Reputation.ForFaction(Id("faction/security")).ChangeRaw(50);
                int route = selected == 0 ? 2 : 1;
                Check(shop.Conversation.Choose(route), "document routing"); Finish(shop);
                Check(run.Player.Get<StoryFlags>().Get<int>("serpico.documentChoice") == route + 1, "document outcome");
            });
        }
        Play(Fresh(12), null, (run, shop) => {
            Call(shop,"mentor_shotgun");
            Step(shop,5);
            Check(!shop.Get<CounterSecuritySession>().SidearmUnlocked,"sidearm locked before the mentor's sixth line");
            Step(shop,1);
            Check(shop.Get<CounterSecuritySession>().SidearmUnlocked,"mentor unlocks the counter sidearm");
            Finish(shop);
            for (int i = 0; i < 4; i++)
                Check(shop.Storage.Place(shop.ItemFactory.Create(TestCase), i, 0), "own a mod crate using supply access");
            CallScheduled(shop, "inventor");
            Check(shop.CustomerStock.Count(i => i.Definition.Id.Equals(Id("item/crypto_module_sup"))) == 1 &&
                shop.CustomerStock.Count(i => i.Definition.Id.Equals(Id("item/blank_keycard"))) >= 4 &&
                shop.CustomerStock.Any(i => i.Definition.Id.Equals(Id("item/desequencer"))),
                "Jackson guarantees one chip per missing access type and enough blanks for four sealed crates");
            Check(shop.CustomerStock.Any(item => item.Definition.Id.Equals(Id("item/fridge"))),
                "Dr. Jackson offers an unowned fridge through normal consignment");
            Check(shop.TryDismissCustomer(), "dismiss the scheduled inventor");
            CallScheduled(shop, "officerLunShot"); Step(shop, 4);
            Check(shop.CustomerBudget == 100 && !shop.Conversation.IsActive, "Lun remains to trade after dialogue");
            shop.GiveCounterItem(Id("item/scav_token"), ShopArea.Counter);
            var sample = shop.Counter.GetItem(0, 0);
            Check(!shop.TryTrade(sample), "Lun refuses unrelated item");
            sample.Categories.Set(content.Categories.Get(Id("category/narcotic")), true);
            Check(shop.TryQuoteTrade(sample, out var direction, out long price) && price == 100 &&
                run.Player.Get<StoryFlags>().Get<int>("lun.addiction") == 0, "placing and quoting narcotic has no story effect");
            Check(!shop.TryTradeAt(sample, direction, 99) && shop.TryTradeAt(sample, direction, price), "commit only the displayed quote");
            Check(run.Player.Get<StoryFlags>().Get<int>("lun.addiction") == 1, "sale changes Lun once"); Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            Check(shop.CustomerBudget == 0 && run.Player.Get<StoryFlags>().Get<int>("lun.addiction") == 1 && shop.Conversation.Current?.Text.Key == "dialog_lun_shot_accept", "Lun resumes his own acknowledgement after the sale");
            Check(shop.CurrentVisit.Purchases.Sales.Single().Item.Categories.Contains(Id("category/narcotic")), "buyer inventory retains the sold instance state on load");
        });
        var lunRun = saved;
        var lunShop = counter;
        foreach (bool visible in new[] { false, true })
        {
            Play(lunRun, lunShop, (run, shop) => {
                while (shop.Day < 24) NextDay(shop);
                CallScheduled(shop, "officerLunInspection"); Step(shop, 3);
                var category = content.Categories.Get(Id("category/narcotic"));
                IGameItem PlaceSample(ShopArea area)
                {
                    IGameItem item = null;
                    Check(shop.GiveCounterItem(Id("item/scav_token"), ShopArea.Counter, i => { item = i; i.Categories.Set(category, true); }), "inspection sample");
                    if (area != ShopArea.Counter)
                    {
                        int from = shop.Counter.Position(item).OriginIndex;
                        var grid = shop.GetGrid(area);
                        Check(Enumerable.Range(0,grid.Width * grid.Height).Any(i => shop.TryMove(ShopArea.Counter,
                            from % shop.Counter.Width,from / shop.Counter.Width,area,i % grid.Width,i / grid.Width)), "place sample in inspected shop");
                    }
                    return item;
                }
                shop.SetPosterRaised(true);
                var hidden = PlaceSample(ShopArea.HiddenStash);
                var inspected = visible ? new[] { PlaceSample(ShopArea.Storage), PlaceSample(ShopArea.FrontCounter), PlaceSample(ShopArea.DisplayCase), PlaceSample(ShopArea.Counter) } : Array.Empty<IGameItem>();
                Check(inspected.All(i => i.Lifecycle == ItemLifecycle.Alive), "inspection waits for fourth line");
                Step(shop, 1);
                Check(inspected.All(i => i.Lifecycle == ItemLifecycle.Destroyed) && hidden.Lifecycle == ItemLifecycle.Alive, "Lun searches exposed goods only");
                Check(shop.Conversation.Current.Text.Key == (visible ? "dialog_lun_inspect_drugs_1" : "dialog_lun_inspect_clear"), "inspection outcome");
                Save(run, shop);
            });
            Play(saved, counter, (run, shop) => {
                IGameItem late = null;
                shop.GiveCounterItem(Id("item/scav_token"), ShopArea.Counter, i => { late = i; i.Categories.Set(content.Categories.Get(Id("category/narcotic")), true); });
                Finish(shop);
                Check(late.Lifecycle == ItemLifecycle.Alive, "resuming the inspection result never searches again");
            });
        }
        Play(Fresh(28), null, (run, shop) => {
            CallScheduled(shop, "eleanorUncle"); Step(shop, 1);
            Check(!shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/luxury_supply_crate"))), "crate not offered early");
            Step(shop, 1);
            var crate = shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(Id("item/luxury_supply_crate")));
            Check(shop.IsCustomerStock(crate.Item), "one consigned crate");
            Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            Step(shop, 5);
            var pos = shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(Id("item/luxury_supply_crate"))).MainIndex;
            Check(shop.TryMove(ShopArea.FrontCounter, pos % shop.FrontCounter.Width, pos / shop.FrontCounter.Width, ShopArea.Counter, 0, 0), "weigh crate");
            var crate = shop.Counter.GetItem(0, 0);
            Check(crate.Definition.Id.Equals(Id("item/luxury_supply_crate")) && shop.TryTradeAt(crate, TradeDirection.PlayerBuys, 0), "accept free crate");
            Check(shop.TryDismissCustomer() && shop.Counter.Contains(crate) && run.Player.Credits == 600, "owned crate retained");
        });
        for (int i = 0; i < 2; i++)
        {
            bool useFood = i == 1;
            Play(Fresh(29), null, (run, shop) => {
                CallScheduled(shop, "eleanor4"); Step(shop, 8);
                if (useFood)
                {
                    run.Player.SetCredits(0);
                    Check(!shop.Conversation.Choose(0) && shop.CanDiscussTrade, "food alternative at the same choice");
                    shop.GiveCounterItem(Id("item/scav_token"), ShopArea.Counter);
                    var food = shop.Counter.GetItem(0, 0); food.Categories.Set(content.Categories.Get(Id("category/food")), true);
                    Check(shop.TryTradeAt(food, TradeDirection.PlayerSells, 0, true), "accept gift as zero-budget sale");
                    Check(run.Player.Get<StoryFlags>().Get<int>("eleanor.helped") == 0, "wait for acknowledgement");
                    Save(run, shop);
                }
                else
                {
                    Check(shop.Conversation.Choose(0) && run.Player.Credits == 550 && run.Player.Get<StoryFlags>().Get<int>("eleanor.helped") == 1, "cash help on choice");
                    Finish(shop);
                }
            });
            if (useFood) Play(saved, counter, (run, shop) => {
                Check(shop.Conversation.Current.Text.Key == "dialog_eleanor4_accept", "resume trade-triggered reply");
                Finish(shop); Check(run.Player.Get<StoryFlags>().Get<int>("eleanor.helped") == 1, "food help on finishing acknowledgement");
            });
        }
        using (var run = GameRun.Restore(Fresh(2), content))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            Check(shop.WaitingCustomers == 0 && !shop.CanEndDay, "closed morning permits showcase arrangement before recruitment");
            Check(shop.GiveCounterItem(Id("item/display_food_check"), ShopArea.Counter) &&
                shop.TryMove(ShopArea.Counter, 0, 0, ShopArea.DisplayCase, 0, 0), "place merchandise before opening");
            shop.SetShutterOpen(true);
            Call(shop, "expeditionSupplier");
            Check(shop.CurrentVisit.Get<ITradeAbility>() != null && shop.Conversation.Current.Text.Key == "dialog_expedition_supplier_1", "showcase produces a trading customer with the authored greeting");
        }
        Play(Fresh(1), null, (run, shop) => {
            Check(shop.GiveCounterItem(Id("item/cassette4d"), ShopArea.Counter) &&
                shop.TryMove(ShopArea.Counter, 0, 0, ShopArea.CassetteDeck, 0, 0), "insert a registered Stardust cassette");
            shop.Get<ShopCassettePlayer>().TogglePlay();
            Check(shop.Get<ShopCassettePlayer>().Track.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("ps::sound/track4d")) && shop.Get<ShopCassettePlayer>().State == CassettePlayback.Playing, "play the track supplied by the cassette");
            Save(run, shop);
        });
        Play(saved, counter, (run, shop) => {
            Check(shop.Get<ShopCassettePlayer>().State == CassettePlayback.Playing && shop.Get<ShopCassettePlayer>().Track.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("ps::sound/track4d")), "reload playing deck");
            shop.Get<ShopCassettePlayer>().TogglePlay();
            Check(shop.Get<ShopCassettePlayer>().State == CassettePlayback.Paused, "play button pauses a playing cassette");
            Save(run, shop);
        });
        Play(saved, counter, (_, shop) => {
            Check(shop.Get<ShopCassettePlayer>().State == CassettePlayback.Paused && shop.Get<ShopCassettePlayer>().Track.Equals(Id("sound/track4d")),
                "a paused cassette restores silently with its track selected");
            shop.Get<ShopCassettePlayer>().TogglePlay();
            Check(shop.Get<ShopCassettePlayer>().State == CassettePlayback.Playing, "resume the restored cassette");
            Check(shop.TryMove(ShopArea.CassetteDeck, 0, 0, ShopArea.CassetteStorage, 0, 0), "remove last cassette");
            shop.Get<ShopCassettePlayer>().Refresh();
            Check(shop.Get<ShopCassettePlayer>().State == CassettePlayback.Stopped, "empty deck clears playback");
        });
        Play(Fresh(4), null, (run,shop) =>
        {
            var wine = Id("network_upgrade/winemaker");
            run.Player.SetCredits(1000);
            Check(shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(wine) && !shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(wine) &&
                run.Player.Credits == 800 && shop.OwnedItems().Count(i => i.Definition.Id.Equals(Id("item/wine_bottle"))) == 3 &&
                shop.OwnedItems().Any(i => i.Definition.Id.Equals(Id("item/wine_book"))), "winemaker purchase delivers its bottles and guide once");
            var grace = Id("network_upgrade/landlord_grace");
            shop.Get<NetworkAccount>().GrantNetworkAccess(grace);
            Check(shop.Get<NetworkAccount>().TryConsumeNetworkUpgrade(grace) && shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(grace) && run.Player.Credits == 700,
                "a used starting rent favor can be bought for 100");
            Check(shop.Get<NetworkAccount>().TryConsumeNetworkUpgrade(grace) && !shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(grace) &&
                shop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(grace,out var renewal) && shop.Get<NetworkAccount>().NetworkPrice(renewal) == 200,
                "a paid favor doubles its next price and observes its cooldown");
            Save(run,shop);
        });
        saved["day"] = 19;
        Play(saved,counter,(run,shop) =>
        {
            Check(shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/landlord_grace")) && run.Player.Credits == 500,
                "the renewed favor can be bought again after 15 days");
        });
        var skipped = Fresh(1); skipped["skipIntro"] = true;
        Play(skipped, null, (run, shop) => {
            Check(shop.WaitingCustomers == 2 && shop.IsServiceUnlocked(Id("store_service/insurance")) &&
                shop.IsServiceUnlocked(Id("store_service/janitorial")), "skip tutorial opens taught services");
        });
        var endless = Fresh(43); endless["endless"] = true;
        Play(endless, null, (_, shop) => Check(!WaitingFor(shop, "georgioLoan"), "no character loan in endless mode"));
        var guests = content.Shop.Customers.Where(c => c.Id.Id != "trade_check").ToArray();
        Console.WriteLine($"REV13 STORY PASS {checks} checks; {guests.Length} bundled visitors, {guests.Count(c => c.Trade != null)} with trading. " +
            string.Join(", ", guests.Select(c => c.Id.Id)));
    }
}
