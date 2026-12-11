using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Unity;

internal static class TradeReportChecks
{
    internal static void Verify(ContentRegistration content, ItemRuntimeContext runtime, IReadOnlyDictionary<string,JObject> locales)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(),content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        var visitor = new ShopVisit(ResourceId.Parse("ps::customer/lunCriminel"));
        shop.Get<ShopVisitQueue>().Enqueue(visitor, next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visitor,"secretly wanted visitor admitted");
        shop.Get<DialogueSession>().Close();
        var goods = content.ItemFactory.Create(ResourceId.Parse("ps::item/portable_water_purifier"));
        goods.Get<IStolenGoods>().SetHeat(100);
        Check(shop.Counter.PlaceInFirstSpace(goods) && shop.CurrentVisit.Get<VisitTradeStock>().TryConsign(goods,325,true),"weigh screenshot's 325-credit purifier");
        var quote = new ShopTabletQuote(shop,true,goods);
        Check(quote.Rows.Single(r => r.Item == goods).Price == 244,"325 credits minus the fourth heat tier rounds to 244");
        var shortage = shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).Single(e => e.Id.Id == "scheduled_treatment_maintenance");
        Check(shop.GetMarket().Schedule(shortage,shop.Day),"schedule water maintenance");
        quote = new ShopTabletQuote(shop,true,goods);
        Check(quote.Rows.Single(r => r.Item == goods).Price == 325,"opposing modifiers cancel in settlement");
        Check(quote.Details.Count == 4 && quote.Details[0].Amount == 325 && quote.Details[1].Amount == 325,"basis and ask precede individual adjustments");
        foreach (var (locale, table) in locales)
        {
            content.Texts.SetLocale(locale);
            var english = locales["en"];
            string Native(string key) => (string)(table[key] ?? english[key]);
            string Label(TradePriceLine line) => line.Label.ResolveIn(content.Texts, (t,k) => Native(t+":"+k));
            Check(quote.Details.Any(l => l.Amount == -25 && l.Percentage && Label(l) == Native("Mechanic:item_feature_five_finger_iv")), locale+" localized fourth heat tier");
            Check(quote.Details.Any(l => l.Amount == 25 && l.Percentage && Label(l) == Native("Mechanic:event_normal_water_maintenance_display")), locale+" localized real active event despite zero net effect");
        }
        run.Player.Get<IPlayerWallet>().Add(1000);
        long wallet = run.Player.Get<IPlayerWallet>().Balance;
        Check(shop.Get<ShopCounterTrade>().TryTradeAt(goods,TradeDirection.PlayerBuys,325) && run.Player.Get<IPlayerWallet>().Balance == wallet - 325, "panel and actual transfer agree");

        var chinese = locales["zh"];
        content.Texts.SetLocale("zh");
        shop.Localize = (table,key) => (string)(chinese[table+":"+key] ?? locales["en"][table+":"+key]) ?? key;
        wallet = run.Player.Get<IPlayerWallet>().Balance;
        ShopVisit escort = null;
        shop.Get<CounterSecuritySession>().ReportEscortRequested += v => escort = v;
        Check(shop.Get<CounterSecuritySession>().TryAct(run.Player,visitor,CounterAction.Report), "accept secret warrant");
        Check(run.Player.Get<IPlayerWallet>().Balance == wallet && !Reports().Any(),"no reward or receipt while the patrol arrives");
        for (int i=0;i<15 && shop.Get<DialogueSession>().IsActive;i++) shop.Get<DialogueSession>().Advance();
        Check(escort == visitor && !shop.TryDismissCustomer() && !shop.Get<ShopCounterTrade>().CanDiscussTrade && run.Player.Get<IPlayerWallet>().Balance == wallet && !Reports().Any(),"wait for officers to leave after last line");
        shop.Get<ShopStorefront>().SetShutterOpen(false);
        Check(shop.Get<ShopStorefront>().IsShutterOpen && shop.CurrentVisit == escort, "shutter respects an active escort");
        shop.Get<CounterSecuritySession>().FinishReportEscort(escort);
        shop.Get<CounterSecuritySession>().FinishReportEscort(escort);
        var receipt = Reports().Single();
        string expected = string.Format(shop.Text("Mechanic","mech_report_wanted_body"),150,shop.Text("ClientName","name_lower_levels_citizen"))+
            "\n\n"+shop.Text("Mechanic","mech_report_rep_improved");
        Check(run.Player.Get<IPlayerWallet>().Balance == wallet + 150 && receipt.Body == expected, "exact Chinese warrant receipt once on departure: "+receipt.Body);
        var rewardSource = new object();
        run.Player.Get<PlayerProperties>().SetModifier(ShopPlayerProperties.ReportRewardMultiplier, rewardSource, 1.25m);
        var posted = new ShopVisit(ResourceId.Parse("ps::customer/wanted4"));
        shop.Get<ShopVisitQueue>().Enqueue(posted, next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == posted,"posted warrant admitted");
        shop.Get<DialogueSession>().Close();
        posted.DisplayName = "Concealed name";
        Check(shop.Get<CounterSecuritySession>().TryAct(run.Player,posted,CounterAction.Report),"report posted wanted visitor");
        for (int i=0;i<15 && shop.Get<DialogueSession>().IsActive;i++) shop.Get<DialogueSession>().Advance();
        Check(escort == posted,"posted warrant reaches escort");
        shop.Get<CounterSecuritySession>().FinishReportEscort(escort);
        var named = Reports().Single(r => r != receipt);
        Check(named.Body == string.Format(shop.Text("Mechanic","mech_report_wanted_body"),375,shop.Text("ClientName","name_odin"))+
            "\n\n"+shop.Text("Mechanic","mech_report_rep_improved"),"posted warrant uses localized real name even with a different alias");
        run.Player.Get<PlayerProperties>().RemoveModifier(ShopPlayerProperties.ReportRewardMultiplier, rewardSource);
        content.Texts.SetLocale("en");
        Check(receipt.Body == expected, "issued report retains its written language");
        shop.Localize = (table,key) => (string)locales["en"][table+":"+key] ?? key;
        var doctor = new ShopVisit(ResourceId.Parse("ps::customer/lowLevelDoctor"));
        shop.Get<ShopVisitQueue>().Enqueue(doctor, next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == doctor,"variety buyer admitted");
        shop.Get<DialogueSession>().Close();
        var medical = content.ItemFactory.Create(ResourceId.Parse("ps::item/common_medical"));
        Check(shop.Counter.PlaceInFirstSpace(medical),"weigh medical goods");
        var resale = new ShopTabletQuote(shop,false,medical);
        Check(resale.Details.Any(l => l.Percentage && l.Amount == 15 && l.Label.ResolveIn(content.Texts) ==
            (string)locales["en"]["Mechanic:item_feature_variety_buyer_bonus"]), "variety buyer's real premium on player goods");
        medical.Get<IStolenGoods>().SetHeat(100);
        Check(shop.CurrentVisit.Get<VisitTradeStock>().TryConsign(medical,50), "customer takes title to stolen evidence");
        long earned = 50 + (long)decimal.Round(medical.UnitValue * .04m);
        double standing = doctor.Get<ICustomerFaction>().GetStanding(run.Player).Amount;
        wallet = run.Player.Get<IPlayerWallet>().Balance;
        Check(shop.Get<CounterSecuritySession>().TryAct(run.Player,doctor,CounterAction.Report),"report stolen customer goods");
        medical.Get<IStolenGoods>().SetHeat(0);
        for (int i=0;i<15 && shop.Get<DialogueSession>().IsActive;i++) shop.Get<DialogueSession>().Advance();
        Check(escort == doctor && run.Player.Get<IPlayerWallet>().Balance == wallet, "evidence decision precedes escort");
        shop.Get<CounterSecuritySession>().FinishReportEscort(escort);
        var stolenSlip = Reports().Single(r => r != receipt && r != named);
        var faction = shop.Catalog.Factions.Single(f => f.Id.Equals(FactionRanks.Lower));
        string theft = string.Format(shop.Text("Mechanic","mech_report_thief_body"),earned)+"\n\n"+
            shop.Text("Mechanic","mech_report_rep_slightly_improved")+
            string.Format(shop.Text("Mechanic","mech_report_faction_degraded"),faction.Name.ResolveIn(content.Texts,shop.Text));
        Check(run.Player.Get<IPlayerWallet>().Balance == wallet + earned && run.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Lower).Amount == standing - 8 &&
            stolenSlip.Body == theft,"stolen-goods receipt and faction penalty based on evidence when reported");
        Console.WriteLine("Verified native fourth heat tier, offsetting water event and 11 localized detailed quotes; actual settlement and Chinese patrol receipt.");

        IEnumerable<HandwrittenNote> Reports() => shop.FrontCounter.Placed.Select(p=>p.Item).Where(i=>i.Definition.Id.Equals(IssuedDocuments.Slip)).Select(i=>i.Get<HandwrittenNote>());
    }
    private static void Check(bool condition,string description)
    {
        if (!condition) throw new InvalidOperationException("Trade and patrol: "+description);
    }
}
