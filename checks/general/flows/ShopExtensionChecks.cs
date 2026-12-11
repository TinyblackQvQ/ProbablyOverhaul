using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

internal static class ShopExtensionChecks
{
    private static ResourceId Id(string path) => ResourceId.Parse("ps::" + path);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Frozen(Action edit)
    {
        try { edit(); } catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Published definition accepted an edit.");
    }

    private class Calendar : IRunWorldCalendar
    {
        public int Day { get; private set; }
        public string SnapshotKey => "foreign_calendar";
        public JObject Save() => new();
        public void Restore(JObject data, int day) => Day = day;
        public void BeginDay(GameRun run) => Day = run.Day;
    }
    private sealed class LotteryCalendar : Calendar, IWeeklyLotteryCalendar
    {
        internal readonly Lottery Service = new();
        public IWorldLottery Lottery => Service;
    }
    private sealed class Lottery : IWorldLottery
    {
        internal int Stores, Draws;
        public long WinningNumbers => 0;
        public void Attach(ShopSession shop) => Stores++;
        public void Detach(ShopSession shop) => Stores--;
        public bool Draw(ShopSession shop) { Draws++; return false; }
        public void Issue(ILotteryTicket ticket, int luck, Random random) => throw new InvalidOperationException("Unexpected ticket issue.");
    }
    private sealed class Certificate : ItemComponent, IAppraisalCertificate
    {
        public ResourceId Customer => Id("customer/scavAppraisalRandom");
        public int Chance(ShopSession shop) => 0;
    }
    private sealed class Ticket : ItemComponent, IScratchTicket
    {
        internal int Generated;
        internal int Luck;
        public void Generate(Random random, int luck) { Generated++; Luck = luck; }
    }
    private sealed class Commission : IEquipmentOrder
    {
        public bool Pending => true;
        public IGameItem Candidate => null;
        public string SubmitLabel => "foreign";
        public string PaymentLabel => "foreign";
        public long BasePayment => 63;
        public long? Quote(IGameItem item) => BasePayment;
        public void Describe(IGameItem item, Action<string,string> row, Func<long,string> credits) => row("quote", "foreign");
        public bool TrySubmit(IGameItem item, long expectedPrice) => expectedPrice == BasePayment;
        public bool AllowsWork(IGameItem item, IGameItem supply) => true;
        public Action PrepareWork(IGameItem item, IGameItem supply) => null;
        public bool VisitServiceParts(IGameItem item, Action<IGameItem,long> accept) => true;
        public long? Bid(IGameItem item) => BasePayment;
        public long? Payment(IGameItem item) => BasePayment;
        public void Delivered(IGameItem item) { }
        public void Cancel() { }
    }

    internal static void Run(EventBus bus)
    {
        var requester = new ResourceId("farm","order_requester","seller");
        var id = new ResourceId("farm","shop_order","seeds");
        var customer = Id("customer/ll_gun_buyer");
        var spec = Id("equipment_order/basic_accurate");
        var senders = new Dictionary<ResourceId,TextRef>();
        var saleItem = new ResourceId("shop_extension", "item", "receipt_sample");
        const int reward = 1000;
        bool withLottery = false;
        var ext = new Mod("shop_extension", plan =>
        {
            plan.OnPostRegister(BuiltInFlows.StartingScenarios, w => w.SetWorldCalendar(() => withLottery ? new LotteryCalendar() : new Calendar()));
            plan.OnPostRegister(BuiltInFlows.CustomerProfiles, w => w.Get(Id("customer/inventor")).Profile.FixedPrices = false);
            plan.OnPostRegister(BuiltInFlows.Customers, w =>
            {
                w.Get(Id("customer/wanted_intro")).Trade = new CustomerTrade((_,_) => 10, _ => 400);
                var vendor = new CustomerDefinition(Id("customer/inventor"), "Independent inventor", _ => {}) { Trade = new CustomerTrade() };
                CustomerReception.Configure(vendor);
                w.Register(vendor);
                foreach (var name in new[] { "eleanor6", "eleanorScav" })
                    w.Register(new CustomerDefinition(Id("customer/" + name), name, _ => {}) { Trade = new CustomerTrade() });
            });
            plan.OnPostRegister(BuiltInFlows.EquipmentOrders, w =>
            {
                var original = w.Get(spec);
                w.Register(new EquipmentOrderDefinition(spec,customer,original.Request,reward,null,original.Rules.ToArray()));
            });
            plan.OnPostRegister(BuiltInFlows.BargainingRules, w =>
                w.Edit(w.Get(BargainingRulesDefinition.DefaultId).OddsHandler)
                    .RegAfter((ref FunctionCall<BargainOddsContext, (int Accept, int Leave)> call) => call.Result = (0,0)));
            plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(saleItem, ShapeGrid.SingleCell)));
            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                w.Items.Get(Id("item/scratcher")).Extend(b => b.Set<IScratchTicket>(new Ticket()));
                w.Items.Get(Id("item/cert1")).Extend(b =>
                {
                    var certificate = new Certificate();
                    b.Set<IAppraisalCertificate>(certificate);
                    b.Set<IDisplayVisitor>(certificate);
                });
            });
            plan.OnRegister(BuiltInFlows.ShopOrders, w =>
            {
                senders[requester] = w.Texts.ForSource(requester.Source).Bind(requester,"name","Vendor");
                w.Register(new ShopOrderDefinition(id,Id("faction/revolution"),senders[requester],null,1,1,1,0,_ => true) { Requesters = senders });
            });
        }, null, "ps");
        ContentRegistration Load()
        {
            var batch = new ContentRegistration(new ItemRegistry(), bus);
            batch.Load(new ContentMod[] { new BaseGameContent(), ext });
            return batch;
        }
        var registration = Load();
        var second = Load();
        var a = registration.Results.Get(BuiltInFlows.ControlTooltipBlocks).First();
        var b = second.Results.Get(BuiltInFlows.ControlTooltipBlocks).First();
        Check(!ReferenceEquals(a,b), "Two catalogs share a control tooltip definition.");
        var upgrade = registration.Results.Get(BuiltInFlows.NetworkUpgrades).First();
        Frozen(() => upgrade.RenewalDays = 0);
        var marketEvent = registration.Results.Get(BuiltInFlows.MarketEvents).First();
        Frozen(() => marketEvent.ClosesTransit = !marketEvent.ClosesTransit);
        Check(registration.Shop.TryGetCustomer(Id("customer/inventor"), out var inventor) && inventor.Trade.AllowsBargaining,
            "A removed profile restriction disabled an independently negotiable merchant.");
        var order = registration.Results.Get(BuiltInFlows.ShopOrders)[id];
        Frozen(() => order.Requesters = null);
        senders.Clear();
        Check(order.Requesters.ContainsKey(requester), "A published requester table retained an external dictionary.");
        Check(registration.Results.Get(BuiltInFlows.EquipmentOrders)[spec].Reward == reward, "Equipment-order post replacement was lost.");

        var setup = new NewGameSetup(registration.NewGame, registration.Perks, false);
        setup.TrySelectScenario(Id("scenario/apprentice"));
        setup.SelectDifficulty(Id("difficulty/normal"));
        setup.TrySetSkipIntro(true);
        using var run = GameRun.Create(setup.CreateRequest(), registration);
        var closed = run.SaveData();
        closed["shop"]["shutterOpen"] = false;
        closed["shop"]["closedForDay"] = true;
        using (var evening = GameRun.Restore(closed, registration))
        {
            var nightRuntime = new ItemRuntimeContext(bus);
            evening.Mount(nightRuntime);
            evening.Shop.Mount(nightRuntime);
            Check(evening.Shop.CanEndDay, "Could not settle a closed store with a foreign calendar.");
            evening.Shop.EndDay();
            Check(evening.Day == (int)closed["day"] + 1, "Independent calendar did not advance one day.");
        }
        withLottery = true;
        Lottery lottery;
        using (var secondEvening = GameRun.Restore(closed, registration))
        {
            var nightRuntime = new ItemRuntimeContext(bus);
            secondEvening.Mount(nightRuntime);
            secondEvening.Shop.Mount(nightRuntime);
            lottery = ((LotteryCalendar)secondEvening.Calendar).Service;
            secondEvening.Shop.EndDay();
            Check(lottery.Stores == 1 && lottery.Draws == 1, "The foreign lottery did not settle the night.");
        }
        withLottery = false;
        Check(lottery.Stores == 0, "Foreign lottery retained the closed store.");
        var runtime = new ItemRuntimeContext(bus);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        CheckPurifierFeedback(registration, shop);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        var board = shop.Get<ShopOrderBoard>();
        Check(board.TryIssueOrder(id, requester) && board.Orders.Last().Requester.Value == "Vendor", "Issued sender is missing.");
        using var offeredStack = registration.ItemFactory.Create(Id("item/scratcher_stack"));
        int offeredLuck = run.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck) + 7;
        ((IScratchTicketStack)offeredStack.Get<IPlayerItemUse>()).SetSpawnLuck(offeredLuck);
        var stack = registration.ItemFactory.Restore(registration.ItemFactory.Save(offeredStack));
        shop.RestoreItem(stack);
        Check(stack.Get<IPlayerItemUse>().TryUse(run.Player), "Could not open a restored ticket stack.");
        var tickets = shop.OwnedItems().Select(item => item.TryGet<IScratchTicket>(out var ticket) ? ticket as Ticket : null)
            .Where(ticket => ticket != null).ToArray();
        Check(tickets.Length > 0 && tickets.All(ticket => ticket.Generated == 1 && ticket.Luck == offeredLuck),
            "Opening the restored stack did not generate its tickets with the luck recorded at offer time.");

        var introduced = new ShopVisit(Id("customer/wanted_intro"));
        shop.Get<ShopVisitQueue>().Enqueue(introduced, next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == introduced, "Wanted intro did not arrive.");
        for (int i = 0; i < 25 && shop.Get<DialogueSession>().IsActive; i++) shop.Get<DialogueSession>().Advance();
        Check(shop.CurrentVisit == introduced && !shop.Get<DialogueSession>().IsActive, "Story dismissed an introduced merchant with final trade terms.");
        run.Player.Get<StoryFlags>().Set("tutorial.bargainingIntroduced",true);
        Check(shop.ActiveTrade.TryBargain(introduced,BargainOffer.Discount,25) &&
            introduced.Data["bargain"]?.Value<int>("Discount") == 0, "A guaranteed rejection still granted the proposed discount.");
        for (int i = 0; i < 8 && shop.Get<DialogueSession>().IsActive; i++) shop.Get<DialogueSession>().Advance();
        Check(shop.TryDismissCustomer(), "Could not dismiss the test merchant.");

        run.Player.Get<IPlayerWallet>().Add(1000);
        foreach (var name in new[] { "eleanor6", "eleanorScav" })
        {
            var seller = new ShopVisit(Id("customer/" + name));
            shop.Get<ShopVisitQueue>().Enqueue(seller, next:true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == seller, "Could not call Eleanor's merchant.");
            for (int i = 0; i < 32 && shop.Get<DialogueSession>().IsActive && !shop.Get<ShopCounterTrade>().CanDiscussTrade; i++)
            {
                if (!shop.Get<DialogueSession>().Advance()) shop.Get<DialogueSession>().Choose(0);
            }
            // The receipt is the input to this story. Give the controlled sale room on both counters.
            foreach (var stock in VisitTradeStock.Items(shop.CurrentVisit).ToArray()) stock.Destroy();
            int counterX = shop.Counter.Width;
            shop.Counter.Expand(counterX + 1, shop.Counter.Height);
            shop.FrontCounter.Expand(shop.FrontCounter.Width + 1, shop.FrontCounter.Height);
            IGameItem goods = null;
            Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(saleItem, 400, item => goods = item), "Could not offer Eleanor's sale.");
            Check(shop.FrontCounter.TryGetPlacement(goods, out var placement) &&
                shop.TryMove(ShopArea.FrontCounter, placement.MainIndex % shop.FrontCounter.Width,
                    placement.MainIndex / shop.FrontCounter.Width, ShopArea.Counter, counterX, 0),
                "Could not weigh the specific item offered for this receipt.");
            Check(shop.Get<ShopCounterTrade>().TryQuoteTrade(goods, out var direction, out var price) && direction == TradeDirection.PlayerBuys,
                $"Eleanor's item had no purchase quote. Trading {shop.Get<ShopStorefront>().IsShutterOpen}, trade {shop.Get<ShopCounterTrade>().CanDiscussTrade}, dialogue {shop.Get<DialogueSession>().IsActive}.");
            Check(shop.Get<ShopCounterTrade>().TryTradeAt(goods, direction, price), $"Missing real purchase receipt for {price} credits.");
            goods.Destroy();
            Check(shop.TryDismissCustomer(), "Eleanor did not leave after the purchase.");
        }
        Check(run.Player.Get<StoryFlags>().Get<int>("eleanor.savings") == 800 &&
            run.Player.Get<StoryFlags>().Get<int>("eleanor.savingsDoneDay") == shop.Day,
            "The two sellers did not advance Eleanor's savings.");

        var certificate = registration.ItemFactory.Create(Id("item/cert1"));
        shop.RestoreItem(certificate,ShopArea.DisplayCase);
        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(Id("customer/appraisalBoardPromotion"),
            new JObject { ["story"] = Id("story/appraisal/promotion").FullId }), next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext(), "Appraisal promotion visit did not arrive.");
        for (int i = 0; i < 16 && shop.Get<DialogueSession>().IsActive; i++)
            if (!shop.Get<DialogueSession>().Advance()) Check(shop.Get<DialogueSession>().Choose(0), "Appraisal promotion fee was unavailable.");
        Check(certificate.Lifecycle == ItemLifecycle.Destroyed && shop.GetGrid(ShopArea.DisplayCase).Placed.Any(p =>
            p.Item.Definition.Id.Equals(Id("item/cert2"))), "Appraisal promotion did not replace the externally implemented certificate in its original area.");

        var terms = new JObject { ["greeting"] = 0, ["extraPay"] = 0, ["spec"] = spec.FullId };
        var visit = new ShopVisit(customer,new JObject { ["probablystolen::component/equipment_order"] = terms });
        shop.Get<ShopVisitQueue>().Enqueue(visit,next:true);
        terms = (JObject)visit.Data["probablystolen::component/equipment_order"];
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && (int?)terms["terms"]?["pay"] == 86,
            "Legacy basic_accurate was reissued with the new catalog's 1000-credit reward.");
        var newTerms = (JObject)terms["terms"];
        newTerms["pay"] = 57;
        var saved = run.SaveData();
        using var restored = GameRun.Restore(saved, registration);
        restored.Mount(runtime); restored.Shop.Mount(runtime);
        var restoredVisit = restored.Shop.CurrentVisit;
        var restoredPay = restoredVisit.Get<IEquipmentOrder>().BasePayment;
        var adjusted = (long)decimal.Round(57 * (100m + restored.Shop.Get<RunOpening>().RetailMarkupPercent) / 100m);
        Check((int?)restoredVisit.Data["probablystolen::component/equipment_order"]?["terms"]?["pay"] == 57 && restoredPay == adjusted,
            $"Previously issued commission lost its saved terms. Expected {adjusted}, got {restoredPay}.");
        restoredVisit.Set<IEquipmentOrder>(new Commission());
        Check(restoredVisit.Get<ICounterCommission>().BasePayment == 63 &&
            restoredVisit.Get<IServiceSaleMaterials>().VisitServiceParts(null,null) && restoredVisit.Get<IConversation>().Finished,
            "Commission counter or player material settlement still used the former order.");

        Console.WriteLine("Shop extensions passed: independent catalogs and calendar, ticket replacement, merchant story, bargaining, legacy orders and active commission.");
    }
    private static void CheckPurifierFeedback(ContentRegistration registration, ShopSession shop)
    {
        int feedback = 0;
        void Received(DialogueText message, ResourceId? sound, bool alert) => feedback++;
        shop.Feedback += Received;
        try
        {
            using var cleanBottle = registration.ItemFactory.Create(StockItem.Item("bottled_water"));
            WaterStock.Fill(cleanBottle, 0);
            using var purifier = registration.ItemFactory.Create(StockItem.Item("portable_water_purifier"));
            Check(shop.Storage.PlaceInFirstSpace(purifier), "Could not place the purifier.");
            if (!shop.Counter.PlaceInFirstSpace(cleanBottle)) throw new InvalidOperationException("Place clean bottle failed.");
            var purifierTarget = new ShopWindowTarget(ShopArea.Storage, purifier);
            var cleanTarget = new ShopWindowTarget(ShopArea.Counter, cleanBottle);
            if (shop.Get<ShopItemActions>().TryUseOn(purifierTarget, cleanTarget))
                throw new InvalidOperationException("PortablePurifier should still return false on already-clean water.");
            if (feedback != 1)
                throw new InvalidOperationException("A rejected clean bottle should publish one feedback event.");

            using var dirtyBottle = registration.ItemFactory.Create(StockItem.Item("water_jug"));
            WaterStock.Fill(dirtyBottle, 4, startingRust: true);
            purifier.Get<IPortablePurifier>().SetRemaining(1);
            if (!shop.Counter.PlaceInFirstSpace(dirtyBottle)) throw new InvalidOperationException("Place dirty jug failed.");
            feedback = 0;
            if (shop.Get<ShopItemActions>().TryUseOn(purifierTarget, new ShopWindowTarget(ShopArea.Counter, dirtyBottle)))
                throw new InvalidOperationException("PortablePurifier should fail when charge is insufficient.");
            if (feedback != 1)
                throw new InvalidOperationException("A rejected dirty bottle should publish one feedback event.");
        }
        finally { shop.Feedback -= Received; }
    }

}
