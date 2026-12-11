using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Agriculture;
using System;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static class CartelVisits
{
    private static readonly DialogueText Handler = StoryVisit.Name("name_cartel_handler");
    private static StoryFlags Flags(ShopSession shop) => shop.Player.Get<StoryFlags>();
    private static int Target(ShopSession shop) => Flags(shop).Get("cartel.quantity", 10);
    private static int Purity(ShopSession shop) => Flags(shop).Get("cartel.purity", 40);
    private static bool Active(ShopSession shop) => shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CartelAccess);
    private static void Materials(ShopSession shop, int count = 3)
    {
        for (int i = 0; i < count; i++) shop.GiveCounterItem(StockItem.Item("dream_cap"), ShopArea.FrontCounter);
        shop.GiveCounterItem(StockItem.Item("common_chemical"), ShopArea.FrontCounter);
    }
    internal static void Register(RegistrationPlan plan)
    {
        var face = CustomerPortraits.Fixed("cartel_handler");
        new StoryVisit("cartel/introduction", "cartelIntro", "Cartel Handler", (s, _) => Active(s) && s.Day == 1, (shop, _, key) =>
        {
            int n = int.Parse(key);
            var text = n == 5 ? StoryVisit.Text("dialog_cartel_intro_5", Target(shop)) : n == 6 ?
                StoryVisit.Text("dialog_cartel_intro_6", Purity(shop)) : StoryVisit.Text("dialog_cartel_intro_" + key);
            return new DialogueLine(Handler, text, n == 12 ? null : (n + 1).ToString(), n == 7 ? () => Materials(shop) : null);
        }, onEnd: (s, _) =>
        {
            if (s.Get<ShopServiceAccess>().IsServiceIntroduced(ShopStoryContent.Insurance)) s.Get<ShopServiceAccess>().SetServiceUnlocked(ShopStoryContent.Insurance, false);
        }, priority: true).Register(plan, face);
        new StoryVisit("cartel/officer", "cartelSec", "Security Officer", (s, _) => Active(s) && s.Day == 2, (s, _, key) =>
        {
            var officer = StoryVisit.Name("name_security_officer");
            if (key == "1") return new DialogueLine(officer, StoryVisit.Text("dialog_cartel_sec_1"), "2");
            if (key == "2") return new DialogueLine(officer, StoryVisit.Text("dialog_cartel_sec_2"), choices: new[] {
                new DialogueChoice(StoryVisit.Text("dialog_cartel_sec_choice_report"), "report"),
                new DialogueChoice(StoryVisit.Text("dialog_cartel_sec_choice_no_report"), "no_report") });
            return new DialogueLine(officer, StoryVisit.Text("dialog_cartel_sec_" + key + "_response"),
                leave: key == "report" ? () => s.Get<ShopVisitQueue>().Enqueue(new ShopVisit(OpeningSchedule.Customer("cartelSecSnitched")), true) : null);
        }).Register(plan, CustomerPortraits.Security);
        new StoryVisit("cartel/report", "cartelSecSnitched", "Cartel Handler", null, StoryVisit.Lines("name_cartel_handler", "dialog_cartel_snitched_", 9,
            (n, s, _) => { if (n == 2) s.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Cartel).Change(-20); })).Register(plan, face);
        new StoryVisit("cartel/checkin", "cartelHandlerCheckin", "Cartel Handler", (s, _) => Active(s) && s.Day % 7 == 4, (s, _, key) =>
        {
            bool reliable = s.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.DiscountedCartelMaterials);
            int cost = reliable ? -6 : -12;
            if (key == "4") return new DialogueLine(Handler, StoryVisit.Text("dialog_cartel_checkin_4"), choices: new[] {
                new DialogueChoice(StoryVisit.Text("dialog_cartel_checkin_choice_ingredient", cost), "materials"),
                new DialogueChoice(StoryVisit.Text("dialog_cartel_checkin_choice_ok"), "ok") });
            if (key == "ok") return new DialogueLine(Handler, StoryVisit.Text("dialog_cartel_checkin_all_good"));
            if (key is "materials" or "materials_2" or "materials_3")
            {
                int line = key == "materials" ? 1 : key == "materials_2" ? 2 : 3;
                bool last = line == (reliable ? 2 : 3);
                return new DialogueLine(Handler, s.Texts.Bind(s.CurrentVisit.Customer, (reliable ? "reliable_" : "unreliable_") + line),
                    last ? null : "materials_" + (line + 1), last ? () => { Materials(s); s.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Cartel).Change(cost); } : null);
            }
            int n = int.Parse(key);
            return new DialogueLine(Handler, StoryVisit.Text("dialog_cartel_checkin_" + key, n == 2 ? Target(s) : Purity(s)), (n + 1).ToString());
        }, recurring: true).Register(plan, face);
        new StoryVisit("cartel/weekly", "cartelHandlerWeekly", "Cartel Handler", (s, _) => Active(s) && s.Day > 1 && s.Day % 7 == 1,
            Weekly, recurring: true).Register(plan, face);

        void Buyer(string id, string speaker, string prefix, int lines, string category, Func<ShopSession, bool> due, Func<ShopSession, long?> budget)
        {
            CustomerInterests tastes = null;
            plan.OnRegister(BuiltInFlows.Customers, (_, r) => tastes = new CustomerInterests(new[] { r.Get(BuiltInFlows.Categories).Get(StockItem.Category(category)) }));
            new StoryVisit("cartel/" + id, id, speaker, (s, _) => Active(s) && due(s), StoryVisit.Lines(speaker, prefix, lines),
                trade: new CustomerTrade((_, item) => tastes.Accepts(item) ? TradeValue.Of(item) : null, budget),
                dismissable: true, recurring: true, assemble: visit => { visit.Set<ICustomerInterests>(tastes);
                    visit.Set<ITradeConversation>(new TradeReplies(visit, StoryVisit.Name(speaker), false, true)); }).Register(plan, CustomerPortraits.BlackMarket);
        }
        bool Chemist(ShopSession shop) => shop.Offers(static access => access.Reagents.Value);
        CustomerInterests dealer = null;
        var farmer = new CustomerInterests(null);
        plan.OnRegister(BuiltInFlows.Customers, (_, r) => dealer = new CustomerInterests(
            new[] { r.Get(BuiltInFlows.Categories).Get(StockItem.Category("narcotic")) }));
        void Trading(ShopSession shop, ShopVisit visit, CustomerInterests interests, bool sells, bool buys)
        {
            visit.Set<ICustomerInterests>(interests);
            visit.Set<ITradeConversation>(new TradeReplies(visit,shop.Texts.Bind(visit.Customer,"name"),sells,buys));
        }
        new StoryVisit("cartel/dealer", "street_dealer", "Dealer", (s, _) => Active(s) && s.Day == 3 ||
            Chemist(s) && s.Day > 7 && s.Day % 7 is 2 or 5, (s, _, key) =>
        {
            var visit = s.CurrentVisit;
            bool returning = (bool)visit.Data["returning"];
            return new DialogueLine(s.Texts.Bind(visit.Customer, "name"), s.Texts.Bind(visit.Customer, (returning ? "return_" : "first_") + key),
                int.Parse(key) == (returning ? 4 : 7) ? null : (int.Parse(key) + 1).ToString());
        }, onArrival: (s, _) =>
        {
            s.CurrentVisit.Data["returning"] = Flags(s).Get<bool>("cartel.dealerVisited");
            Flags(s).Set("cartel.dealerVisited", true);
        }, trade: new CustomerTrade((_, item) => dealer.Accepts(item) ? TradeValue.Of(item) : null, s => 200 + 4L * s.Day),
            recurring: true, dismissable: true).Register(plan, CustomerPortraits.BlackMarket, (s,v) => Trading(s,v,dealer,false,true));
        new StoryVisit("cartel/farmer", "shadyFarmer", "Farmer", (s, _) => Chemist(s) && s.Day % 7 is 3 or 6,
            (s, _, key) => new DialogueLine(s.Texts.Bind(s.CurrentVisit.Customer, "name"),
                s.Texts.Bind(s.CurrentVisit.Customer, "line_" + key), key == "1" ? "2" : null),
            onEnd: (s, _) =>
            {
                for (int i = 0; i < 2; i++) ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item("dream_cap"), it => it.Get<Agriculture.ISizedProduce>().SetSize(Agriculture.ProduceSize.Small));
                ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item("dream_cap"));
                foreach (string id in new[] { "dream_cap", "dream_cap", "coffee_bean", "coffee_bean", "kotton_fabric", "nightmare_cap" })
                    if (GameplayRandom.Current.Next(100) < 75) ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item(id));
                for (int i = 0; i < 2; i++) ICustomerStock.Find(s.CurrentVisit)?.TryOffer(StockItem.Item("nutrifruit"), it => it.Get<Agriculture.ISizedProduce>().SetSize(Agriculture.ProduceSize.Normal));
            }, trade: new CustomerTrade(), recurring: true, dismissable: true).Register(plan, CustomerPortraits.Farmer, (s,v) => Trading(s,v,farmer,true,false));
        Buyer("cartelWoundedSoldier", "name_cartel_soldier", "dialog_cartel_soldier_", 4, "medical", s => s.Day is 9 or 18 or 27, _ => 150);
    }

    private static DialogueLine Weekly(ShopSession shop, StoryEventScope scope, string key)
    {
        var visit = shop.CurrentVisit.Data;
        var flags = Flags(shop);
        int target = Target(shop), purity = Purity(shop);
        if (key == "1") return new DialogueLine(Handler, StoryVisit.Text("dialog_cartel_weekly_1", target), "2");
        if (key == "2") return new DialogueLine(Handler, StoryVisit.Text("dialog_cartel_weekly_2", purity), "3");
        if (key == "3") return new DialogueLine(Handler, StoryVisit.Text("dialog_cartel_weekly_3"), choices: new[] {
            new DialogueChoice(StoryVisit.Text("dialog_cartel_weekly_choice_continue"), "receipt", () =>
            {
                var goods = shop.Counter.Placed.Concat(shop.FrontCounter.Placed).Select(p => p.Item).Where(i =>
                    !VisitTradeStock.Contains(shop.CurrentVisit, i) && i.Definition.Id.Equals(StockItem.Item("dream_dust"))).ToArray();
                double total = 0;
                foreach (var item in goods)
                {
                    var sample = item.Get<IBlendableIngredient>().Composition;
                    if (sample.Volume > 0) total += 100d * sample.GetAmount(sample.Catalog.Get(new ResourceId("ps", "chemical", "dream_cap_extract"))) / sample.Volume;
                }
                visit["count"] = goods.Length; visit["quality"] = goods.Length == 0 ? 0 : total / goods.Length;
                foreach (var item in goods) item.Destroy();
            }) });
        int count = (int?)visit["count"] ?? 0;
        double quality = (double?)visit["quality"] ?? 0;
        var reputation = shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Cartel);
        DialogueLine Say(string field, string next = null, Action leave = null, params object[] args)
        {
            var text = shop.Texts.Bind(shop.CurrentVisit.Customer, field);
            return new DialogueLine(Handler, args.Length == 0 ? (DialogueText)text : text.Format(args), next, leave);
        }
        int stage = flags.Get<int>("cartel.exitStage");
        bool exit = shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.CartelExitNegotiation) && reputation.Amount >= 100 + 25 * stage;
        bool final = exit && stage >= 4;
        if (key == "receipt")
        {
            if (count == 0) return Say("no_dust_1", "no_dust_2");
            if (count < target) return Say("short_1", "short_2");
            return Say(count == target ? "met" : "exceeded", "purity_intro", () => reputation.Change(count));
        }
        if (key == "no_dust_2") return Say(key, "no_dust_3");
        if (key == "no_dust_3" || key == "scam_3") return Say(key, leave: () => shop.Get<RunOutcome>().FinishRun("cartel_retired"));
        if (key == "short_2") return Say(key, "short_3", null, target);
        if (key == "short_3") return Say(key, "purity_intro", () => reputation.Change(-4 * (target - count)));
        if (key == "purity_intro") return Say(key, "purity_pause");
        if (key == "purity_pause") return Say(key, quality <= purity / 4 ? "scam_1" : quality <= purity - 5 ? "low_1" : quality <= purity + 10 ? "good" : "high_1");
        if (key is "scam_1" or "scam_2" or "high_1" or "low_1") return Say(key, key.Substring(0, key.Length - 1) + (key.EndsWith("1") ? "2" : "3"));
        if (key is "good" or "high_2" or "low_2")
        {
            int surplus = (int)(quality - purity);
            int delta = surplus > 10 ? 10 + (surplus - 10) / 4 : surplus;
            return Say(key, "terms", () => reputation.Change(delta));
        }
        if (key == "terms" && !final) return Say("next_1", "next_2");
        if (key == "next_2") return Say(key, "next_3", null, target + 5);
        if (key == "next_3") return Say(key, "pay", null, Math.Min(70, purity + 5));
        if (key == "pay" || key == "terms") return Say("pay", final ? "exit_1" : "bye", () =>
        {
            if (!final) { flags.Set("cartel.quantity", target + 5); flags.Set("cartel.purity", Math.Min(70, purity + 5)); }
            shop.Player.Get<IPlayerWallet>().Add(150 + (long)shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.CartelStipendPerStanding) * (int)reputation.Amount);
            if (count >= target && quality > purity - 5) shop.GiveCounterItem(StockItem.Item("chem_module"), ShopArea.FrontCounter);
            Materials(shop);
        });
        if (key == "bye") return Say(key, exit ? "exit_1" : null);
        if (key.StartsWith("exit_", StringComparison.Ordinal))
        {
            int n = int.Parse(key.Substring(5)), end = final ? 6 : 3;
            return Say((final ? "released_" : "exit_stage_" + (stage + 1) + "_") + n,
                n == end ? null : "exit_" + (n + 1), n != end ? null : () =>
            {
                flags.Set("cartel.exitStage", stage + 1);
                if (final) { shop.Player.Get<PlayerProperties>().Set(ShopPlayerProperties.CartelAccess, false); shop.Get<ShopServiceAccess>().IntroduceService(ShopStoryContent.Insurance); }
            });
        }
        throw new InvalidOperationException("Unknown cartel settlement dialogue line: " + key);
    }
}
