using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static partial class LouVisits
{
    private static readonly ResourceId Script = new("ps", "story", "lou/visits");
    private static readonly string[] visits = { "wanted5", "wanted5morning", "louBombVisit", "louBoxDrop", "louBoxCollect",
        "louDisguise", "louDemandCollect", "louOperativeIntro", "louOperativeIntroShot", "louOperativeReward", "louOperativeTrapFailed", "louOperativeQuestioning" };
    private static readonly string[] first = { "wanted5_1","wanted5_2","wanted5_3","wanted5_4","wanted5_tools_1",
        "wanted5_tools_2","wanted5_5","wanted5_6","wanted5_7","wanted5_8" };
    private static readonly string[] operative = { "1","rep_2","rep_3","rep_3b","cooperate","rep_4","rep_5","5","rep_7" };
    private static readonly string[] operativeShot = { "1","shot_2","shot_3","cooperate","shot_4","5","shot_6" };
    private static readonly string[] questions = { "ask_1","ask_2","ask_2b","ask_3" };
    private static readonly string[] arrest = { "wanted5_arrest_client_1","wanted5_arrest_sec_1","wanted5_arrest_sec_2",
        "wanted5_arrest_sec_3","wanted5_arrest_client_2","wanted5_arrest_client_3" };
    private static readonly ResourceId LouName = LouItems.Notice;
    private static readonly ResourceId[] gifts = { StockItem.Item("turbo_booster_adv"), StockItem.Item("smuggler_bay"),
        StockItem.Item("backpack_small"), StockItem.Item("module_bay_expansion_kit") };

    private static DialogueText Say(ShopSession s, string key, params object[] args) =>
        new DialogueText(s.Texts.Bind(Script, key), null, args);

    private sealed class SecurityLines : IShotConversation, IArrestConversation
    {
        internal static readonly SecurityLines Instance = new();
        public IConversation OpenShot(ShopSession s, ShopVisit v, SecurityOutcome o, string cursor) =>
            new Conversation(cursor, _ => new DialogueLine(s.Texts.Bind(LouName, "name"), Say(s, "lou_shot_1")));
        public IConversation OpenArrest(ShopSession s, ShopVisit v, SecurityOutcome o, string cursor) =>
            new Conversation(cursor, key =>
            {
                if (key == "alarm") return new DialogueLine("SEC", "", "0", () => v.Data["arrest.line"] = "0");
                int i = int.Parse(key);
                string next = i + 1 < arrest.Length ? (i + 1).ToString() : null;
                return new DialogueLine(arrest[i].Contains("client") ? s.Texts.Bind(LouName, "name") : (DialogueText)"SEC",
                    Say(s, arrest[i]), next, next == null ? null : () => v.Data["arrest.line"] = next);
            });
    }

    private static void RegisterConversations(RegistrationPlan plan)
    {
        foreach (string key in visits)
        {
            bool agent = key.StartsWith("louOperative", StringComparison.Ordinal);
            string sprite = agent ? "maleMerc3" : key == "louDisguise" ? "lou_sec" : "wanted5";
            CustomerTrade terms = null;
            if (!agent)
            {
                var melee = StockItem.Category("melee_weapon");
                var accepted = new[] { "weapon","firearm","melee_weapon","ammunition","medical" }.Select(StockItem.Category).ToArray();
                var welder = StockItem.Item("welder");
                var screwdriver = StockItem.Item("screwdriver");
                terms = new CustomerTrade((v, i) => v.Data.Value<bool>("collecting") ?
                    (accepted.Any(c => i.Categories.Contains(c)) ? 0L : null) :
                    key == "wanted5" && !v.Data.Value<bool>("revealed") &&
                    (i.Categories.Contains(melee) || i.Definition.Id.Equals(welder) || i.Definition.Id.Equals(screwdriver)) ?
                    TradeValue.Of(i) : null, key == "wanted5" ? _ => 250 : null, requireVariety: key == "wanted5")
                    { AllowsBargaining = key == "wanted5", RecordsSaleEvidence = key == "wanted5" };
            }
            new StoryVisit("lou/" + key, key, agent ? "Republic Operative" : "Lou", null,
                (s, _, cursor) =>
                {
                    var v = s.CurrentVisit;
                    var line = Build(s, v, key, cursor);
                    if (v.Data.Value<bool>("revealed") || v.Data.Value<bool>("unmasked") ||
                        cursor.StartsWith("unmask", StringComparison.Ordinal) || cursor.StartsWith("refuse", StringComparison.Ordinal))
                        line.AllowsDismiss ??= false;
                    return line;
                }, onArrival: (s, _) =>
                {
                    if (key == "wanted5" && Day(s, "met") < 0) Stamp(s, "met");
                    if (key == "wanted5morning") Stamp(s, "morning");
                    if (key == "louBombVisit") Stamp(s, "bomb_visit");
                    if (key == "louOperativeQuestioning") Stamp(s, "questioned");
                }, onEnd: (s, _) =>
                {
                    if (s.CurrentVisit?.TryGet<ICounterBarter>(out var pendingBarter) == true && pendingBarter.Pending) return;
                    if (terms != null && (key != "wanted5" || s.CurrentVisit.Data.Value<bool>("revealed"))) s.TryDismissCustomer();
                }, trade: terms, dismissable: key is "wanted5" or "louDisguise", recurring: true)
                .Register(plan, CustomerPortraits.Fixed(sprite), (s, v) =>
                {
                    if (v.Data.Value<bool>("revealed") || v.Data.Value<bool>("unmasked"))
                        v.DisplayName = s.Texts.Bind(LouName, "name");
                    var subject = v.Get<ICounterSecuritySubject>().Profile;
                    subject.Arrestable = key == "wanted5";
                    subject.ReportDuringDialogue = key == "wanted5";
                    subject.NonShootable = agent;
                    subject.ForceShootable = subject.SurvivesShot = !agent;
                    subject.HolsterResumesDialogue = !agent;
                    subject.ReportFactionChange = 0;
                    v.Set<ICustomerFaction>(new FactionTradeReputation(agent ? FactionRanks.Security : FactionRanks.Market));
                    if (agent) return;
                    v.Set(new LouEncounter());
                    v.Set<IShotConversation>(SecurityLines.Instance);
                    v.Set(new CounterAimReaction(new DialogueLine(s.Texts.Bind(LouName, "name"), Say(s, "lou_gun_drawn"))));
                    if (v.Data.Value<bool>("revealed") || key == "louDemandCollect") EnableDonations(v);
                    if (key == "wanted5")
                    {
                        v.Set<IWantedCustomer>(new WantedCustomer(v, 1500));
                        v.Set(new WantedNoticeReference(LouItems.Notice));
                        v.Set<IArrestConversation>(SecurityLines.Instance);
                    }
                    subject.Respond = c =>
                    {
                        if (c.Outcome == SecurityOutcome.WantedCapture) Stamp(s, "arrest");
                        if (c.Outcome == SecurityOutcome.SurvivedShot && Day(s, "shot") < 0) Stamp(s, "shot");
                    };
                    v.Set<ICounterDismissal>(new LouDismissal());
                    if (key == "louBoxCollect")
                    {
                        var bundles = gifts.Select((id, i) => new CounterBarterBundle((activeShop, output) =>
                        {
                            int count = i == 3 ? 2 : 1;
                            for (int c = 0; c < count; c++)
                            {
                                var item = activeShop.ItemFactory.Create(id);
                                output.Add(item);
                                SetShabby(item);
                            }
                        })).ToArray();
                        v.TryGet<ICounterItemObserver>(out var innerObserver);
                        v.TryGet<ITradeConversation>(out var innerConversation);
                        var reward = new CounterBarter(
                            s,
                            v,
                            s.Texts.Bind(LouName, "name"),
                            () =>
                            {
                                string body = s.Text("UI", "ui_lou_reward_body");
                                return body == "ui_lou_reward_body" ? "Lou's thank-you gift: pick one." : body;
                            },
                            bundles,
                            isFreeReward: true,
                            nearCenter: true,
                            completionLines: () => new[]
                            {
                                Say(s, "lou_box_gift_accept"),
                                Say(s, v.Data.Value<string>("box") == "peeked" ? "lou_box_peeked_4" : "lou_box_see_you")
                            },
                            innerObserver: innerObserver,
                            innerConversation: innerConversation);
                        reward.Attach();
                    }
                });
        }
    }

    private static DialogueLine Build(ShopSession s, ShopVisit v, string key, string cursor)
    {
        DialogueText lou = s.Texts.Bind(LouName, "name");
        bool agent = key.StartsWith("louOperative", StringComparison.Ordinal);
        DialogueText speaker = agent ? s.Texts.Bind(v.Customer, "name") : lou;
        DialogueLine Line(string text, string next = null, Action enter = null, params object[] args) =>
            new(speaker, Say(s, text, args), next) { Enter = enter };
        DialogueLine Sequence(string prefix, int n, int count, string next = null, Action enter = null, params object[] args) =>
            Line(prefix + n, n < count ? (n + 1).ToString() : next, enter, args);
        if (!int.TryParse(cursor, out int n))
        {
            if (cursor.StartsWith("reveal", StringComparison.Ordinal) || cursor.StartsWith("trap", StringComparison.Ordinal) ||
                cursor.StartsWith("demand", StringComparison.Ordinal)) return DonationLine(s, v, cursor);
            if (cursor == "box_result" || cursor.StartsWith("result", StringComparison.Ordinal))
            {
                int i = cursor == "box_result" ? 1 : int.Parse(cursor.Substring(6));
                string outcome = v.Data.Value<string>("box");
                bool taken = outcome == "taken";
                int last = taken ? 4 : outcome == "peeked" ? 3 : 2;
                return new DialogueLine(lou, Say(s, "lou_box_" + outcome + "_" + i),
                    i < last ? "result" + (i + 1) : taken ? null : "gift",
                    taken && i == last ? () => BeginEnding(s, "lou_bombed") : null);
            }
            if (cursor == "gift")
                return new DialogueLine(lou, Say(s, "lou_box_gift"), null, () =>
                {
                    if (v.TryGet<ICounterBarter>(out var reward) && reward is ICounterBarterOffer offer) offer.InstantiateOffer();
                });
            if (cursor == "gift_taken") return Line("lou_box_gift_accept", "goodbye");
            if (cursor == "goodbye") return Line(v.Data.Value<string>("box") == "peeked" ? "lou_box_peeked_4" : "lou_box_see_you");
            if (cursor == "inspection") return new DialogueLine(s.Texts.Bind(v.Customer, "name"), Say(s, "sec_inspect_last_open"),
                null, null, new DialogueChoice(Say(s, "inspection_accept"), "accepted1"));
            if (cursor == "accepted1") return new DialogueLine(s.Texts.Bind(v.Customer, "name"), Say(s, "sec_inspect_choice_accept"), "accepted2");
            if (cursor == "accepted2") return new DialogueLine(s.Texts.Bind(v.Customer, "name"), Say(s, "shoot_ellipsis"), "unmask1");
            if (cursor.StartsWith("unmask") || cursor.StartsWith("refuse"))
            {
                int i = cursor[cursor.Length - 1] - '0';
                bool accept = cursor.StartsWith("unmask");
                return Line("lou_disguise_" + (accept ? "accept_" : "dismiss_") + i,
                    i == 2 ? "mask1" : accept ? "unmask2" : "refuse2", () => { v.Data["unmasked"] = true; v.DisplayName = lou; });
            }
            if (cursor.StartsWith("mask"))
            {
                int i = int.Parse(cursor.Substring(4));
                return Line("lou_disguise_" + i, i < 10 ? "mask" + (i + 1) : null,
                    i == 9 ? () => Stamp(s, "disguise") : null, Demand(s));
            }
            throw new ArgumentException("Invalid Lou conversation cursor: " + cursor);
        }
        switch (key)
        {
            case "wanted5": return Line(first[n-1], n < first.Length ? (n+1).ToString() : null);
            case "wanted5morning": return Sequence("wanted5morning_", n, 12);
            case "louBombVisit": return Sequence("lou_bomb_", n, 4);
            case "louBoxDrop": return Sequence("lou_box_drop_", n, 6, enter: n == 4 ? () => GiveToys(s) : null);
            case "louBoxCollect": return Sequence("lou_box_collect_", n, 2, "box_result",
                n == 2 ? () => v.Data["box"] = CollectToys(s) : null);
            case "louDisguise": return new DialogueLine(s.Texts.Bind(v.Customer, "name"), Say(s, "inspection_routine_" + n), n == 1 ? "2" : "inspection");
            case "louDemandCollect": return Sequence("lou_demand_", n, 3, "demand_wait", null, Demand(s));
            case "louOperativeIntro":
            case "louOperativeIntroShot":
                bool shot = key == "louOperativeIntroShot";
                var script = shot ? operativeShot : operative;
                return Line("lou_operative_" + script[n-1], n < script.Length ? (n+1).ToString() : null,
                    n == (shot ? 5 : 7) ? () =>
                    {
                        if (Day(s, "transmitter") >= 0) return;
                        Give(s, LouItems.Transmitter.Id);
                        Stamp(s, "transmitter");
                        if (shot) s.Player.Get<IPlayerWallet>().Add(750);
                    } : null, 750, 750);
            case "louOperativeQuestioning": return Line("lou_operative_" + questions[n-1], n<4 ? (n+1).ToString() : null);
            case "louOperativeReward":
            case "louOperativeTrapFailed":
                bool fail = key == "louOperativeTrapFailed";
                return Sequence(fail ? "lou_operative_fail_" : "lou_operative_reward_", n, fail ? 4 : 3, null,
                    n == (fail ? 3 : 2) ? () => { if (Day(s,"reward") < 0) { Stamp(s,"reward"); s.Player.Get<IPlayerWallet>().Add(750);
                        s.Player.Get<StoryFlags>().Set("arrested/" + LouItems.Notice.FullId, true); } } :
                    fail && n == 4 ? () =>
                    {
                        if (Day(s, "suspicion") >= 0) return;
                        Stamp(s, "suspicion");
                        s.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Security).Change(-12);
                    } : null, 750);
            default: throw new ArgumentException("Unknown Lou visit: " + key);
        }
    }
}
