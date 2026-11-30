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
    internal static readonly PlayerPropertyKey<int> LuckDays = new("ps::player_property/liquid_luck_days");
    internal static readonly PlayerPropertyKey<bool> EarlyAccess = new("ps::player_property/early_lottery");
    internal static readonly PlayerPropertyKey<int> Scratchers = new("ps::player_property/scratchers_started");
    internal static readonly PlayerPropertyKey<int> FinishedScratchers = new("ps::player_property/scratchers_finished");
    internal static readonly PlayerPropertyKey<decimal> ScratcherWinnings = new("ps::player_property/scratcher_winnings");
    internal static readonly PlayerPropertyKey<bool> CoinGranted = new("ps::player_property/lottery_coin_granted");
    internal static readonly HeldItemEffect CoinEffect = new();

    internal static bool Unlocked(ShopSession shop) => shop.Day > 14 || shop.Player.Properties.GetOrDefault(EarlyAccess);
    internal static void SetLuckDays(Player p,int days)
    {
        p.Properties.Set(LuckDays,days);
        if (days > 0) p.Properties.SetModifier(ShopPlayerProperties.Luck,LuckDays,75);
        else p.Properties.RemoveModifier(ShopPlayerProperties.Luck,LuckDays);
    }

    internal static void Register(RegistrationPlan plan)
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
            if (s.Market!=null) s.Set<WorldStore>(new WorldStore(s));
        }));
        plan.OnRegister(BuiltInFlows.PlayerProperties,w =>
        {
            w.Define(LuckDays,0); w.Define(EarlyAccess,false); w.Define(Scratchers,0); w.Define(CoinGranted,false);
            w.Define(FinishedScratchers,0); w.Define(ScratcherWinnings,0m);
        });
        plan.OnRegister(BuiltInFlows.Items,w =>
        {
            var edition=w.Texts.Bind(Ticket,"edition");
            var oldName=w.Texts.Bind(Ticket,"old_name");
            var name=w.Texts.Bind(Ticket,"name");
            var redeem=w.Texts.Bind(Ticket,"redeem");
            var category=w.Categories.Get(StockItem.Category("lottery"));
            var def=StockItem.Define(w,"lottery_ticket","Lottery ticket",25,StockItem.Art("lottery_ticket"),2,1,b =>
            {
                var t=new LotteryTicket(edition,oldName,redeem,category);
                b.Add<ILotteryTicket>(t); b.Add<IItemUnitValue>(t); b.Add<IPlayerItemUse>(t);
                b.Add<IItemInfoProvider>(t); b.Add<IItemSpriteVariant>(t);
            },"lottery", StockSeizureRules.Eligible.Id);
            def.NameSource=item => ((LotteryTicket)item.Get<ILotteryTicket>()).Name ?? name.Value;
            var guide=StockItem.Define(w,"lottery_info","Lottery guide",1,StockItem.Art("lottery_info"),2,2,
                b=>b.Add<ReadableDocument>(new ReadableDocument(StockItem.Document("lottery_info"))),"document","important_tag");
            w.SetWindowBuilder(guide.Id,ItemDocumentWindow.FromItem);
            var started=w.Texts.Bind(Coin,"started"); var average=w.Texts.Bind(Coin,"average");
            StockItem.Define(w,"gamblers_coin","Gambler's coin",50,StockItem.Art("gamblers_coin"),1,1,b =>
                b.Add<IItemInfoProvider>(new GamblersCoin(started,average)),"important_tag");
        });
        plan.OnPostRegister(BuiltInFlows.Items,w => w.Items.Get(StockItem.Item("liquid_luck"))
            .Extend(b => b.Add<IPlayerItemUse>(new LiquidLuckDrink(b.Factory))));
        plan.OnRegister(BuiltInFlows.StoryEvents,w =>
        {
            sellerName=w.Texts.Bind(Seller,"name");
            intro=Enumerable.Range(1,8).Select(i=>w.Texts.Bind(Seller,"intro_"+i)).ToArray();
            returning=Enumerable.Range(1,2).Select(i=>w.Texts.Bind(Seller,"return_"+i)).ToArray();
            var wornOff=w.Texts.Bind(StockItem.Item("liquid_luck"),"expired");
            w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","lottery/draw"),ShopSession.StoreScene,scope =>
            {
                var shop=scope.Scene<ShopSession>(); var player=shop.Player;
                scope.Track(player.HeldItems.Observe(CoinEffect,held =>
                {
                    if (held) player.Properties.SetModifier(ShopPlayerProperties.Luck,CoinEffect,5);
                    else player.Properties.RemoveModifier(ShopPlayerProperties.Luck,CoinEffect);
                }));
                int remaining=player.Properties.Get(LuckDays);
                SetLuckDays(player,remaining);
                scope.On(shop.NightCompleted,night =>
                {
                    if (shop.Market.Lottery.Draw(shop) && shop.Catalog.TryMarketEvent(winningNews.Id,out var release))
                        shop.Market.Schedule(release,night.Day+1,true,WeeklyLottery.Display(shop.Market.Lottery.WinningNumbers));
                    int left=player.Properties.Get(LuckDays);
                    if (left>0)
                    {
                        SetLuckDays(player,left-1);
                        if (left==1) shop.AddNightReportLine(wornOff);
                    }
                });
                scope.On(shop.ShutterOpened,_=>
                {
                    if (player.Properties.Get(Scratchers)<10 || player.Properties.Get(CoinGranted)) return;
                    shop.RestoreItem(shop.ItemFactory.Create(Coin),ShopArea.FrontCounter);
                    player.Properties.Set(CoinGranted,true);
                });
                scope.On(shop.StockOffered, offer =>
                {
                    if (!player.Properties.GetOrDefault(EarlyAccess)) return;
                    var id = offer.Item.Definition.Id;
                    bool ticket = id.Equals(Ticket);
                    if (!ticket && !id.Equals(Scratcher) && !id.Equals(ScratcherStack)) return;
                    string key = ticket ? boughtTickets : boughtScratchers;
                    int count = offer.Visit.Data.Value<int>(key);
                    int price = ticket ? 25 : id.Equals(Scratcher) ? 20 : 100;
                    if ((uint)count >= impulse.Length || player.Credits < price * impulse[count].CashMultiple) return;
                    if ((count == 0 || GameplayRandom.Current.Next(100) < impulse[count].Chance) && offer.TryPurchase(price))
                        offer.Visit.Data[key] = count + 1;
                });
                scope.On(shop.TradeCompleted,trade =>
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
                for (int i=0;i<5;i++) shop.OfferCounterItem(StockItem.Item("scratcher"),s=>s.Get<ScratchTicket>().Generate(GameplayRandom.Current,shop.Player.Properties.Get(ShopPlayerProperties.Luck)));
            },trade:new CustomerTrade((_,item)=>item.TryGet<ILotteryTicket>(out var t) && t.Result!=0 && item.UnitValue>1 ? item.UnitValue : null),
            dismissable:true,recurring:true).Register(plan,CustomerPortraits.Fixed("trade_board_official"));
    }
    private static void Offer(ShopSession shop) => shop.OfferCounterItem(Ticket,25,
        item=>shop.Market.Lottery.Issue(item.Get<ILotteryTicket>(),shop.Player.Properties.Get(ShopPlayerProperties.Luck),GameplayRandom.Current));

    private sealed class WorldStore : IHostComponentLifetime
    {
        private readonly ShopSession shop;
        internal WorldStore(ShopSession shop) { this.shop=shop; shop.Market.Lottery.Attach(shop); }
        public void OnRemoved()
        {
            shop.Market.Lottery.Detach(shop);
        }
    }
    private sealed class GamblersCoin : ItemComponent,IItemInfoProvider
    {
        private readonly TextRef started,average;
        internal GamblersCoin(TextRef started,TextRef average) { this.started=started; this.average=average; }
        protected override void OnCreated() => CoinEffect.SetActive(Owner,true);
        public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter output)
        {
            if (item.Components.Possession?.Owner is not Player p) return;
            output.Add(new ItemInfoEntry(started.Format(p.Properties.Get(Scratchers))));
            int count=p.Properties.Get(FinishedScratchers);
            if (count>0) output.Add(new ItemInfoEntry(average.Format((p.Properties.Get(ScratcherWinnings)/count).ToString("0.#"))));
        }
    }
}
