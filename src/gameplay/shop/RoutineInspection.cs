using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal static class RoutineInspection
{
    private static readonly ShopArea[] areas = { ShopArea.Storage, ShopArea.Counter, ShopArea.FrontCounter, ShopArea.DisplayCase, ShopArea.HiddenStash, ShopArea.Trash };
    private static readonly ResourceId hidden = StockItem.Category("inspection_concealed");
    private static readonly ResourceId Grace = new("ps","network_upgrade","security_grace");
    private static readonly ResourceId Inspector = new("ps","customer","securityInspector");
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, w => w.Register(new NetworkUpgradeDefinition(Grace,
            w.Texts.Bind(Grace, "title"), 250) { RenewalDays = 0, RenewalCostIncrease = 100 }));
        new StoryVisit("security/inspection", "securityInspector", "Security Inspector", null, Build, recurring: true)
            .Register(plan, CustomerPortraits.Security, (_, visit) => visit.DisplayName = InspectorName(visit.Data.Value<int>("personality")));
    }

    internal static void Schedule(GenerateShopCustomers day,int personality = 0,bool fromShowcase = false)
    {
        foreach (var prior in day.PendingVisits)
            if (prior.Customer.Equals(Inspector))
            {
                if (fromShowcase)
                {
                    prior.Data["fromShowcase"] = true;
                    prior.Data["personality"] = 0;
                    prior.DisplayName = InspectorName(0);
                }
                return;
            }
        day.Enqueue(new ShopVisit(Inspector,new JObject { ["personality"] = personality, ["fromShowcase"] = fromShowcase }));
    }

    private static DialogueText InspectorName(int personality) => StoryVisit.Name(personality switch
    {
        1 => "name_shady_security_inspector", 2 => "name_lazy_security_inspector", _ => "name_security_inspector"
    });

    private static DialogueLine Build(ShopSession shop, Story.StoryEventScope _, string line) => InspectionLine(shop,line);

    internal static DialogueLine InspectionLine(ShopSession shop, string line, DialogueText openingPrompt = null, bool impersonating = false)
    {
        var state = shop.CurrentVisit.Data;
        int personality = state.Value<int>("personality");
        var speaker = shop.CurrentCustomerName;
        if (line == "1" || line == "2") return new DialogueLine(speaker,
            shop.Texts.Bind(Inspector,(state.Value<bool>("fromShowcase") ? "showcase_" : "routine_") + line), line == "1" ? "2" : "choose");
        if (line == "choose")
        {
            var choices = new List<DialogueChoice> { new(StoryVisit.Text("sec_inspection_accept_label"), "inspect") };
            if (personality == 1)
            {
                int price = (int)Math.Clamp(100L + 2L * shop.Day - 2 * (long)shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Security).Amount, 40, 400);
                if (shop.Player.Get<IPlayerWallet>().Balance >= price) choices.Add(new DialogueChoice(StoryVisit.Text("sec_inspection_bribe_label", price), "bribed", () =>
                {
                    shop.Player.Get<IPlayerWallet>().Add(-price);
                    shop.Get<ShopInvestigation>().RecordBribe(price);
                    shop.RecordBusiness(BusinessStatEvent.InspectorBribe, price);
                }, () => shop.Player.Get<IPlayerWallet>().Balance >= price));
            }
            return new DialogueLine(speaker, openingPrompt ?? StoryVisit.Text("dialog_sec_inspect_last_open"), choices: choices.ToArray());
        }
        if (line == "bribed") return new DialogueLine(speaker, StoryVisit.Text("dialog_sec_inspect_bribe_accept"));
        if (line == "inspect") return new DialogueLine(speaker, StoryVisit.Text("dialog_sec_inspect_choice_accept"), "pause1");
        if (line == "pause1") return new DialogueLine(speaker, shop.Texts.Bind(Inspector,"pause"), "pause2");
        if (line == "pause2") return new DialogueLine(speaker, shop.Texts.Bind(Inspector,"pause"), "result/0", () => Inspect(shop,state,personality,impersonating));
        var result = (string)state["result"];
        int index = int.Parse(line.Substring("result/".Length));
        string[] steps = result switch {
            "cleared" => Cleared, "warning" => Warning, "seizure" => Seizure, "seizure_stolen" => Stolen,
            "arrest" => Arrest, "grace" => Pardoned, "fine" => Fine, "fine_grace" => FineGrace, "fine_arrest" => FineArrest,
            _ => throw new InvalidOperationException("Unknown inspection result.") };
        string key = steps[index];
        long fine = state.Value<long>("fine");
        string text = shop.Texts.Bind(Inspector,key).Format(fine);
        return new DialogueLine(key.EndsWith("_player", StringComparison.Ordinal) ? "PLAYER" : speaker, text,
            index + 1 < steps.Length ? "result/" + (index + 1) : null, index + 1 < steps.Length ? null : () =>
            {
                if (impersonating) shop.TryDismissCustomer();
                else if (result == "grace" || result == "fine_grace") shop.Get<NetworkAccount>().TryConsumeNetworkUpgrade(Grace);
                else if (result == "arrest" || result == "fine_arrest") shop.Get<RunOutcome>().FinishRun("arrest");
                else if (result == "fine")
                {
                    if (shop.Player.Get<IPlayerWallet>().Balance >= fine) shop.Player.Get<IPlayerWallet>().Add(-fine); else shop.Get<RunOutcome>().FinishRun("arrest");
                }
            });
    }
    private static readonly string[] Cleared = { "cleared_1","cleared_2" }, Warning = { "warning_1","warning_2","warning_3" },
        Seizure = { "seizure_1","seizure_2","seizure_3" }, Stolen = { "seizure_stolen_1","seizure_2","seizure_3" },
        Arrest = { "arrest_1","arrest_2" }, Pardoned = { "arrest_1","grace_1","grace_2","grace_3" },
        Fine = { "fine_contraband","fine_seized","fine_pay_now","fine_pay_player","fine_thanks" },
        FineArrest = { "fine_contraband","fine_amount","fine_no_money_player","fine_arrest" },
        FineGrace = { "fine_contraband","fine_amount","fine_no_money_player","grace_1","grace_2","grace_3" };

    private static void Inspect(ShopSession shop, JObject state, int personality, bool impersonating)
    {
        if (state["result"] != null) return;
        var found = new List<(IGameItem Item, int Level, bool Stolen)>();
        bool concealed = false;
        foreach (var area in areas)
        {
            if (personality == 2 && area == ShopArea.Trash) continue;
            foreach (var root in shop.GetGrid(area).Placed)
                if (!VisitTradeStock.Contains(shop.CurrentVisit, root.Item)) Visit(root.Item, area == ShopArea.HiddenStash && !shop.Get<ShopStorefront>().IsPosterRaised);
        }
        void Visit(IGameItem item, bool covered)
        {
            covered |= item.Categories.Contains(hidden) || item.Storage is ILockableStorage { IsLocked: true };
            int level = item.LevelFor(shop.Player);
            bool stolen = item.TryGet<IStolenGoods>(out var provenance) && provenance.IsStolen;
            if (level > 0 || stolen)
            {
                if (covered) concealed = true;
                else if (level > 0 || GameplayRandom.Current.Next(100) < provenance.Heat) found.Add((item, level, stolen));
            }
            if (item.Components.Contents != null)
                foreach (var child in item.Components.Contents.PhysicalChildren) Visit(child, covered);
        }
        if (found.Count != 0 && GameplayRandom.Current.Next(100) < shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck))
        {
            concealed = true;
            found.Clear();
        }
        int highest = 0, loss = 0;
        decimal value = 0;
        bool theft = false;
        foreach (var entry in found)
        {
            highest = Math.Max(highest, entry.Level);
            theft |= entry.Stolen;
            int heatLoss = entry.Stolen ? TradeValue.Of(entry.Item) switch { >= 140 => 4, >= 85 => 3, >= 50 => 2, > 17 => 1, _ => 0 } : 0;
            loss = Math.Min(25, loss + 1 + entry.Level + heatLoss);
            value += entry.Item.UnitValue;
        }
        state["fine"] = (long)Math.Clamp(value, 0, long.MaxValue);
        if (impersonating) highest = Math.Min(highest,2);
        bool grace = shop.Get<NetworkAccount>().HasNetworkUpgrade(Grace);
        string result = highest switch { >= 4 => grace ? "grace" : "arrest", 3 when shop.Player.Get<IPlayerWallet>().Balance < value => grace ? "fine_grace" : "fine_arrest",
            3 => "fine", 2 => "seizure", _ when theft => "seizure_stolen", 1 => "warning", _ => "cleared" };
        state["result"] = result;
        bool passed = highest <= 1 && !theft;
        long assessed = passed ? 0 : (long)Math.Min(long.MaxValue, found.Sum(entry => (decimal)shop.CurrentStockValue(entry.Item)));
        shop.RecordBusiness(BusinessStatEvent.Inspection, assessed, success: passed);
        var standing = shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Security);
        if (!impersonating)
        {
            if (result != "arrest" && found.Count > 0) standing.Change(-loss);
            else if (found.Count == 0 && !concealed && !state.Value<bool>("fromShowcase")) standing.Change(3);
        }
        var seized = found.Where(entry => entry.Level != 1).Select(entry => entry.Item).OrderByDescending(TradeValue.Of).ToArray();
        if (!impersonating && seized.Length > 0 && result != "arrest" && result != "fine_arrest")
        {
            string T(string field, params object[] args) => shop.Texts.Bind(IssuedDocuments.Slip, field).Format(args);
            string list = string.Join(T("separator"), seized.Take(3).Select(it => T("seized_line",it.DisplayName,TradeValue.Of(it))));
            if (seized.Length > 3) list = T("and_more",list,seized.Length-3);
            string body = seized.Length == 1 ? T("confiscated_one",list) : T("confiscated_many",seized.Length,list);
            if (result == "fine") body += " " + T("fine",state.Value<long>("fine")).Trim();
            shop.Get<ShopDocuments>().IssueDocument(IssuedDocuments.Slip,T("title"),body+"\n\n"+T("reputation"));
        }
        foreach (var entry in found)
            if (entry.Level != 1 && entry.Item.Lifecycle == ItemLifecycle.Alive) entry.Item.Destroy();
    }
}
