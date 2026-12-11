using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

internal static class WeeklyLotteryContent
{
    internal static readonly ResourceId Ticket = StockItem.Item("lottery_ticket"), Coin = StockItem.Item("gamblers_coin");
    private static readonly ResourceId Scratcher = StockItem.Item("scratcher"), ScratcherStack = StockItem.Item("scratcher_stack");
    private static readonly string boughtTickets = new ResourceId("ps", "visit_state", "impulse_tickets").FullId,
        boughtScratchers = new ResourceId("ps", "visit_state", "impulse_scratchers").FullId;
    private static readonly (int CashMultiple, int Chance)[] impulse = { (1,100), (2,50), (5,40), (10,30), (25,20) };
    private static readonly ResourceId Seller = new("ps","customer","lottery_representative");
    internal static readonly PlayerPropertyKey<bool> EarlyAccess = new("ps::player_property/early_lottery");
    internal static readonly PlayerPropertyKey<int> Scratchers = new("ps::player_property/scratchers_started");
    internal static readonly PlayerPropertyKey<int> FinishedScratchers = new("ps::player_property/scratchers_finished");
    internal static readonly PlayerPropertyKey<decimal> ScratcherWinnings = new("ps::player_property/scratcher_winnings");
    internal static readonly PlayerPropertyKey<bool> CoinGranted = new("ps::player_property/lottery_coin_granted");

    internal static bool Unlocked(ShopSession shop) => shop.Day > 14 || shop.Player.Get<PlayerProperties>().GetOrDefault(EarlyAccess);
    internal static void Register(RegistrationPlan plan, Unity.Visuals.ISpriteLayerSource sprites = null)
    {
        TextRef sellerName=null;
        MarketEventDefinition winningNews=null;
        plan.OnRegister(BuiltInFlows.MarketEvents,w=>
        {
            var draw=new ResourceId("ps","market_event","lottery_draw");
            winningNews=new MarketEventDefinition(draw,w.Texts.Bind(draw,"title"),w.Texts.Bind(draw,"description"),1,1)
            { DrawRandomly=false,NewsTitle=w.Texts.Bind(draw,"news_title") };
            w.Register(winningNews);
        });
        TextRef[] intro=null, returning=null;
        plan.OnRegister(BuiltInFlows.NightServices,w=>w.OnShopCreated(s=>
        {
            if (s.WorldCalendar is IWeeklyLotteryCalendar { Lottery: { } lottery }) s.Set(new WorldStore(s, lottery));
        }));
        plan.OnRegister(BuiltInFlows.PlayerProperties,w =>
        {
            w.Define(LotteryLuck.Days, 0, static (left, right) => (int)Math.Clamp((long)left + right, int.MinValue, int.MaxValue));
            w.OnPlayerCreated(player => player.Set(new LotteryLuck(player)));
            w.Define(EarlyAccess,false); w.Define(Scratchers,0); w.Define(CoinGranted,false);
            w.Define(FinishedScratchers,0); w.Define(ScratcherWinnings,0m);
        });
        plan.OnRegister(BuiltInFlows.Items,w =>
        {
            var edition=w.Texts.Bind(Ticket,"edition");
            var oldName=w.Texts.Bind(Ticket,"old_name");
            var name=w.Texts.Bind(Ticket,"name");
            var redeem=w.Texts.Bind(Ticket,"redeem");
            var category=w.Categories.Get(StockItem.Category("lottery"));
            StockItem.Define(w,"scratcher_stack","Scratch ticket stack",100,"Items/items_misc","scratch_stack",2,2,
                b => b.Add<IPlayerItemUse>(new ScratchTicketStack(b.Factory)), "document");
            var def=StockItem.Define(w,"lottery_ticket","Lottery ticket",25,StockItem.Art("lottery_ticket"),1,2,b =>
            {
                var t=new LotteryTicket(edition,redeem,category);
                b.Add<ILotteryTicket>(t); b.Add<IItemUnitValue>(t); b.Add<IPlayerItemUse>(t);
                b.Add<IItemInfoProvider>(t); b.Add<IItemSpriteVariant>(t);
            },"lottery", StockSeizureRules.Eligible.Id);
            def.NameSource=item => item.Get<ILotteryTicket>().Expired ? oldName.Value : name.Value;
            var guide=StockItem.Define(w,"lottery_info","Lottery guide",1,StockItem.Art("lottery_info"),2,2,
                b=>b.Add<ReadableDocument>(new ReadableDocument(StockItem.Document("lottery_info"))),"document","protected_property");
            w.SetWindowBuilder(guide.Id,ItemDocumentWindow.FromItem);
            var started=w.Texts.Bind(Coin,"started"); var average=w.Texts.Bind(Coin,"average");
            StockItem.Define(w,"gamblers_coin","Gambler's coin",50,StockItem.Art("gamblers_coin"),1,1,b =>
                b.Add<IItemInfoProvider>(new GamblersCoin(started,average)),"protected_property");
        });
        plan.OnPostRegister(BuiltInFlows.Items,w =>
        {
            var luck = w.Items.Get(StockItem.Item("liquid_luck"));
            luck.Extend(b => b.Add<IPlayerItemUse>(new LiquidLuckDrink(b.Factory)));
            var layerSource = sprites ?? (w.Assets.HasHost ? w.Assets : null);
            LiquidLuckArtwork.Bind(luck, layerSource, w.Chemicals);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents,w =>
        {
            sellerName=w.Texts.Bind(Seller,"name");
            intro=Enumerable.Range(1,8).Select(i=>w.Texts.Bind(Seller,"intro_"+i)).ToArray();
            returning=Enumerable.Range(1,2).Select(i=>w.Texts.Bind(Seller,"return_"+i)).ToArray();
            var wornOff=w.Texts.Bind(StockItem.Item("liquid_luck"),"expired");
            w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","lottery/draw"),ShopSession.StoreScene,scope =>
            {
                var shop=scope.Scene<ShopSession>(); var player=shop.Player;
                scope.On(shop.NightCompleted,night =>
                {
                    if (shop.WorldCalendar is IWeeklyLotteryCalendar { Lottery: { } lottery } && lottery.Draw(shop) &&
                        shop.GetMarketEvents() is { } market && shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(winningNews.Id,out var release))
                        market.Schedule(release,night.Day+1,true,WeeklyLottery.Display(lottery.WinningNumbers));
                    if (player.Get<LotteryLuck>().AdvanceNight())
                        shop.Get<ShopNightServices>().AddNightReportLine(wornOff);
                });
                scope.On(shop.ShutterOpened,_=>
                {
                    if (player.Get<PlayerProperties>().Get(Scratchers)<10 || player.Get<PlayerProperties>().Get(CoinGranted)) return;
                    shop.RestoreItem(shop.ItemFactory.Create(Coin),ShopArea.FrontCounter);
                    player.Get<PlayerProperties>().Set(CoinGranted,true);
                });
                scope.On(shop.Events.GetEvent<ShopStockOffer>(), offer =>
                {
                    if (!player.Get<PlayerProperties>().GetOrDefault(EarlyAccess)) return;
                    var id = offer.Item.Definition.Id;
                    bool ticket = id.Equals(Ticket);
                    if (!ticket && !id.Equals(Scratcher) && !id.Equals(ScratcherStack)) return;
                    string key = ticket ? boughtTickets : boughtScratchers;
                    int count = offer.Visit.Data.Value<int>(key);
                    int price = ticket ? 25 : id.Equals(Scratcher) ? 20 : 100;
                    if ((uint)count >= impulse.Length || player.Get<IPlayerWallet>().Balance < price * impulse[count].CashMultiple) return;
                    if ((count == 0 || GameplayRandom.Current.Next(100) < impulse[count].Chance) && offer.TryPurchase(price))
                        offer.Visit.Data[key] = count + 1;
                });
                scope.On(shop.Get<ShopCounterTrade>().TradeCompleted,trade =>
                {
                    if (trade.Direction==TradeDirection.PlayerBuys && trade.Visit.Customer.Equals(Seller) && trade.Item.Definition.Id.Equals(Ticket))
                        Offer(shop);
                });
            },initiallyActive:true));
        });
        new StoryVisit("lottery/representative",Seller.Id,"Lottery representative",(s,_)=>Unlocked(s) && s.Day%7==4,
            (shop,scope,key) =>
            {
                int i=int.Parse(key); var lines=(bool?)scope.State["introduced"]==true ? returning : intro;
                return new DialogueLine(sellerName,lines[i-1],i < lines.Length ? (i+1).ToString() : null);
            },onEnd:(shop,scope)=>
            {
                if ((bool?)scope.State["introduced"]!=true) shop.GiveCounterItem(StockItem.Item("lottery_info"),ShopArea.FrontCounter);
                scope.State["introduced"]=true;
                for (int i=0;i<10;i++) Offer(shop);
                for (int i=0;i<5;i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("scratcher"),s=>s.Get<IScratchTicket>().Generate(GameplayRandom.Current,shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck)));
            },trade:new CustomerTrade((_,item)=>item.TryGet<ILotteryTicket>(out var t) && t.Result!=0 && item.UnitValue>1 ? item.UnitValue : null),
            dismissable:true,recurring:true).Register(plan,CustomerPortraits.Scavenger);
    }
    private static void Offer(ShopSession shop)
    {
        if (shop.WorldCalendar is IWeeklyLotteryCalendar { Lottery: { } lottery })
            ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Ticket,25,item=>lottery.Issue(item.Get<ILotteryTicket>(),
                shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck),GameplayRandom.Current));
    }

    private sealed class WorldStore : IHostComponentLifetime
    {
        private readonly ShopSession shop;
        private readonly IWorldLottery lottery;
        internal WorldStore(ShopSession shop, IWorldLottery lottery) { this.shop=shop; this.lottery=lottery; lottery.Attach(shop); }
        public void OnRemoved()
        {
            lottery.Detach(shop);
        }
    }
    private sealed class ScratchTicketStack : ItemComponent, IScratchTicketStack, IItemStateComponent
    {
        private readonly IItemFactory factory;
        private int? spawnLuck;
        public void SetSpawnLuck(int luck) => spawnLuck = luck;
        internal ScratchTicketStack(IItemFactory factory) { this.factory = factory; }
        public DialogueText ActionName => ItemActionText.Use;
        public bool CanUse(Player player) => player.Inventory?.Session != null && player.HeldItems.Contains(Owner);
        public bool TryUse(Player player)
        {
            if (!CanUse(player)) return false;
            var shop = player.Inventory.Session;
            var holder = Owner.ImmediateHolder();
            var tickets = new IGameItem[5];
            try
            {
                int luck = spawnLuck ?? player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck);
                for (int i = 0; i < tickets.Length; i++)
                {
                    tickets[i] = factory.Create(Scratcher);
                    tickets[i].Get<IScratchTicket>().Generate(GameplayRandom.Current,luck);
                }
                ItemSound.Play(Owner,Unity.ShopDocumentWindow.Pickup);
                Owner.Destroy();
                foreach (var ticket in tickets)
                {
                    if (holder is ShopGrid grid && grid.PlaceInFirstSpace(ticket)) continue;
                    if (holder is IItemStorageAccess storage && storage.FindInput(ticket) is int slot && slot >= 0 && storage.TryPutItem(ticket,slot)) continue;
                    shop.RestoreItem(ticket);
                }
                return true;
            }
            finally
            {
                foreach (var ticket in tickets)
                    if (ticket != null && !ticket.IsHeld()) ticket.Destroy();
            }
        }
        public string StateKey => "ps::component/scratch_ticket_stack";
        public int SchemaVersion => 1;
        public JObject SaveData() => new() { ["luck"] = spawnLuck };
        public void ReadData(JObject data,int version) => spawnLuck = (int?)data["luck"];
    }
    private sealed class GamblersCoin : ItemComponent,IItemInfoProvider
    {
        private readonly TextRef started,average;
        internal GamblersCoin(TextRef started,TextRef average) { this.started=started; this.average=average; }
        protected override void OnCreated() => LotteryLuck.Coin.SetActive(Owner,true);
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
    var item = context.Item;
            if (item.Components.Possession?.Owner is not Player p) return;
            output.Add(new ItemInfoEntry(started.Format(p.Get<PlayerProperties>().Get(Scratchers))));
            int count=p.Get<PlayerProperties>().Get(FinishedScratchers);
            if (count>0) output.Add(new ItemInfoEntry(average.Format((p.Get<PlayerProperties>().Get(ScratcherWinnings)/count).ToString("0.#"))));
        }
    }
}
