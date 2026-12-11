using ProbablyOverhaul.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>Evidence from shop transactions. Each incident contributes to one crime's outstanding value.</summary>
public sealed class ShopInvestigation : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "shop_investigation");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    private static ResourceId Crime(string id) => new("ps", "crime", id);
    private static readonly ResourceId Fencing = Crime("fencing"), Drugs = Crime("drug"), Arms = Crime("weapon"),
        Cards = Crime("card"), Contraband = Crime("contraband"), Other = Crime("other");
    internal static readonly ResourceId Bribery = Crime("bribery");
    private static readonly ResourceId substance = StockItem.Category("substance"), weapon = StockItem.Category("weapon"),
        accessCard = StockItem.Category("access_card");
    private readonly ShopSession ownerShop;
    private readonly Dictionary<ResourceId, long> crimes = new();
    private readonly Dictionary<ResourceId,long> totals = new();
    public IReadOnlyDictionary<ResourceId,long> HistoricalTotals { get; }
    public ShopInvestigation() : this(null) { }
    public long BribeTracker { get; private set; }
    public ShopInvestigation(ShopSession shop)
    {
        ownerShop = shop;
        HistoricalTotals = new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId,long>(totals);
    }
    public void RecordBribe(long paid)
    {
        if (paid < 0) throw new ArgumentOutOfRangeException(nameof(paid));
        BribeTracker = (long)Math.Min(long.MaxValue,(decimal)BribeTracker + paid);
    }
    public int Evidence { get; private set; }
    public int InspectionDaysRemaining => inspectionCountdown;
    /// <summary>Reduce each outstanding crime by its truncated percentage and then by a fixed amount.</summary>
    public void ReduceCrime(int percent, long flat)
    {
        if (percent is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        if (flat < 0) throw new ArgumentOutOfRangeException(nameof(flat));
        foreach (var id in new List<ResourceId>(crimes.Keys))
        {
            long old = crimes[id];
            long kept = old - (long)decimal.Truncate(old * (decimal)percent / 100);
            if (flat >= kept) crimes.Remove(id);
            else crimes[id] = kept - flat;
        }
    }
    /// <summary>Reduce investigation progress by at most the given amount.</summary>
    public int ReduceEvidence(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        int reduced = Math.Min(Evidence, amount);
        Evidence -= reduced;
        return reduced;
    }
    public long Outstanding
    {
        get { long total = 0; foreach (var value in crimes.Values) total = (long)Math.Min(long.MaxValue, (decimal)total + value); return total; }
    }
    public void Record(Player player, ResourceId crime, long value)
    {
        if (crime.Kind != "crime") throw new ArgumentException("Expected a crime ID.", nameof(crime));
        if (value <= 0) return;
        int percent = player.Properties.TryGet(ShopPlayerProperties.EvidencePercent, out int rate) ? rate : 100;
        decimal amount = decimal.Round(value * (decimal)percent / 100, MidpointRounding.ToEven);
        decimal crimeMult = ownerShop?.Difficulty?.CrimeGainMultiplier ?? 1m;
        if (crimeMult != 1m) amount = decimal.Round(amount * crimeMult, MidpointRounding.ToEven);
        crimes.TryGetValue(crime, out long previous);
        crimes[crime] = (long)Math.Clamp(previous + amount, 0, long.MaxValue);
        totals[crime] = (long)Math.Clamp(totals.GetValueOrDefault(crime) + amount, 0, long.MaxValue);
    }
    internal void RecordSale(ShopSession shop, ShopVisit visit, TradeReceipt receipt)
    {
        var player = shop.Player;
        var faction = visit.TryGet<ICustomerFaction>(out var group) ? group.Faction : default;
        if (faction.Equals(FactionRanks.Cartel)) return;
        long Adjust(long value) => faction.Equals(FactionRanks.Market) ? value / 2 : faction.Equals(FactionRanks.Revolution) ? value / 3 :
            faction.Equals(FactionRanks.Lower) ? (long)(value * Math.Clamp(100m -
                player.Properties.GetOrDefault(ShopReputationProperties.LowerTradeEvidenceDiscount), 0m, 100m) / 100) : value;
        void Sold(IGameItem item, long value)
        {
            if (item.TryGet<IStolenGoods>(out var stolen) && stolen.IsStolen)
                Record(player, Fencing, Adjust((long)Math.Min(long.MaxValue, decimal.Round(value * (decimal)stolen.Heat / 100))));
            if (item.LevelFor(player) > 0)
            {
                var crime = item.Categories.Contains(substance) ? Drugs :
                    item.Categories.Contains(weapon) ? Arms : item.Categories.Contains(accessCard) ? Cards : Contraband;
                Record(player, crime, Adjust(value));
            }
        }
        if (!visit.TryGet<IServiceSaleMaterials>(out var order) || !order.VisitServiceParts(receipt.Item,Sold)) Sold(receipt.Item,receipt.Price);
    }
    internal void Advance(ShopSession shop)
    {
        BribeTracker = Math.Max(0, BribeTracker - 5);
        if (BribeTracker >= 250) { BribeTracker -= 250; Record(shop.Player, Bribery, 250); }
        if (crimes.Count == 0) return;
        if (Evidence < 80)
            foreach (var kind in new List<ResourceId>(crimes.Keys))
                if (crimes[kind] <= 20) crimes.Remove(kind); else crimes[kind] -= 20;
        int gain = Outstanding switch { < 100 => 0, < 300 => 2, < 850 => 6, < 1200 => 9, < 1500 => 12, < 2500 => 20, _ => 33 };
        var properties = shop.Player.Properties;
        decimal retained = Math.Clamp(100m - properties.GetOrDefault(ShopReputationProperties.InvestigationDiscount), 0m, 100m);
        decimal adjusted = decimal.Truncate(gain * retained / 100);
        adjusted = decimal.Round(adjusted * (100m + properties.GetOrDefault(ShopReputationProperties.InvestigationPriorityBonus)) / 100);
        adjusted = decimal.Round(adjusted * (100m + properties.GetOrDefault(ShopReputationProperties.PetitionEvidenceBonus)) / 100);
        decimal evidenceMult = shop.Difficulty?.EvidenceGainMultiplier ?? 1m;
        if (evidenceMult != 1m) adjusted = decimal.Round(adjusted * evidenceMult, MidpointRounding.ToEven);
        Evidence = (int)Math.Clamp(Evidence + adjusted, 0m, 100m);
    }
    private int inspectionCountdown;
    internal IEnumerable<KeyValuePair<string,string>> RecordFields(ShopSession shop)
    {
        long total = Outstanding;
        var record = StockItem.Item("intel_sec");
        string T(string name) => shop.Texts.Bind(record,name).Value;
        KeyValuePair<string,string> Row(string field,string value) => new(field,value);
        var suspected = new System.Text.StringBuilder();
        decimal contraband = 0, fencing = 0;
        foreach (var pair in crimes)
        {
            if (pair.Value <= 0) continue;
            suspected.Append(shop.Texts.Bind(pair.Key,"name").Value).Append(" (").Append(pair.Value)
                .Append("<sprite name=\"c\" tint=1 >)\n");
            if (pair.Key.Equals(Fencing)) fencing += pair.Value;
            if (pair.Key.Equals(Drugs) || pair.Key.Equals(Arms) || pair.Key.Equals(Cards) || pair.Key.Equals(Contraband))
                contraband += pair.Value;
        }
        if (total > 0) suspected.Append(string.Format(T("total_display"),total));
        var actions = new List<string>();
        if (crimes.TryGetValue(Bribery,out var bribery) && bribery >= 500) actions.Add(T("action_reliable_inspector"));
        if (contraband + fencing >= 1000) actions.Add(T("action_additional_inspection"));
        if (contraband > 1000) actions.Add(T("action_sting"));
        yield return Row("note",string.Empty);
        yield return Row("crimes",suspected.ToString());
        yield return Row("officer",T(total switch { <=100 => "none", <300 => "officer_jeff", <850 => "officer_valentine",
            <1500 => "officer_huang", <2500 => "officer_page", _ => "officer_carlson" }));
        yield return Row("action",string.Join(",",actions));
        yield return Row("operation",T(total < 100 || Evidence < 0 ? "none" : Evidence < 90 ? "operation_investigation" :
            Evidence < 100 ? "operation_planning" : "operation_execute"));
        yield return Row("evidence",total < 100 || Evidence < 0 ? T("not_applicable") : Evidence + "/100");
        yield return Row("sentence",T(total switch { <100 => "not_applicable", <300 => "sentence_fine",
            <1500 => "sentence_incarceration", _ => "sentence_execution" }));
    }
    internal void ScheduleInspection(ShopSession shop, GenerateShopCustomers day)
    {
        crimes.TryGetValue(Bribery, out long bribery);
        decimal trafficking = 0;
        foreach (var pair in crimes)
            if (pair.Key.Equals(Fencing) || pair.Key.Equals(Drugs) || pair.Key.Equals(Arms) || pair.Key.Equals(Cards) || pair.Key.Equals(Contraband))
                trafficking += pair.Value;
        if (trafficking < 50 || shop.Player.Properties.GetOrDefault(ShopReputationProperties.InspectionExemption)) return;
        var (min, max) = trafficking switch
        {
            >= 750 => (1, 2), >= 600 => (2, 2), >= 450 => (2, 3),
            >= 300 => (3, 3), >= 150 => (3, 4), _ => (3, 5)
        };
        bool thorough = shop.Player.Properties.GetOrDefault(ShopReputationProperties.ThoroughInspections);
        if (shop.Player.Properties.GetOrDefault(ShopReputationProperties.ExtendedInspectionInterval)) { min += 2; max += 4; }
        if (thorough) { min = Math.Max(1, min - 1); max = Math.Max(2, max - 1); }
        if (inspectionCountdown > 0)
        {
            inspectionCountdown = Math.Min(inspectionCountdown, max) - 1;
            if (inspectionCountdown > 0) return;
            int personality = thorough || bribery >= 500 ? 0 : GameplayRandom.Current.Next(3);
            RoutineInspection.Schedule(day,personality);
        }
        inspectionCountdown = GameplayRandom.Current.Next(min, max + 1);
    }

    private string PrincipalCrime(ShopSession shop)
    {
        return string.Join(", ", crimes.Where(pair => pair.Value > 0).OrderByDescending(pair => pair.Value)
            .Take(3).Select(pair => shop.Texts.Bind(pair.Key,"name").Value).DefaultIfEmpty(shop.Texts.Bind(Other,"name").Value));
    }
    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var values = new JObject();
        foreach (var entry in crimes) values[entry.Key.FullId] = entry.Value;
        var history = new JObject();
        foreach (var entry in totals) history[entry.Key.FullId] = entry.Value;
        return new JObject { ["history"] = history, ["evidence"] = Evidence, ["inspectionCountdown"] = inspectionCountdown, ["bribe_tracker"] = BribeTracker, ["values"] = values };
    }
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        int nextCountdown = data?.Value<int>("inspectionCountdown") ?? 0;
        int nextEvidence = data?.Value<int>("evidence") ?? 0;
        long nextBribe = data?.Value<long>("bribe_tracker") ?? 0;
        if (nextBribe < 0) throw new ArgumentException("Invalid bribe tracker.");
        var nextCrimes = ReadAmounts(data?["values"]);
        var nextTotals = data?["history"] == null ? nextCrimes : ReadAmounts(data["history"]);
        inspectionCountdown = nextCountdown;
        Evidence = nextEvidence;
        BribeTracker = nextBribe;
        crimes.Clear();
        totals.Clear();
        foreach (var entry in nextCrimes) crimes.Add(entry.Key, entry.Value);
        foreach (var entry in nextTotals) totals.Add(entry.Key, entry.Value);
    }

    private static Dictionary<ResourceId,long> ReadAmounts(JToken token)
    {
        var result = new Dictionary<ResourceId,long>();
        if (token == null) return result;
        if (token is not JObject entries) throw new ArgumentException("Invalid investigation amounts.");
        foreach (var prop in entries.Properties())
        {
            var id = ResourceId.Parse(prop.Name);
            if (id.Kind != "crime" || prop.Value.Type != JTokenType.Integer || (long)prop.Value < 0)
                throw new ArgumentException("Invalid investigation entry.");
            result.Add(id, (long)prop.Value);
        }
        return result;
    }
    internal static void Register(RegistrationPlan plan)
    {
        var removal = new ResourceId("ps","network_upgrade","evidence_removal");
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, w => w.Register(new NetworkUpgradeDefinition(removal,
            w.Texts.Bind(removal,"title"),500,applyToShop:shop => shop.Get<ShopInvestigation>().Evidence = 0)
            { RenewalDays = 14, RenewalCostIncrease = 100, ConsumedOnPurchase = true }));
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            w.OnShopCreated(static shop => shop.Set(new ShopInvestigation(shop)));
            w.OnShopCreated(shop =>
            {
                shop.NightEnding += s => s.Get<ShopInvestigation>().Advance(s);
                shop.SaleSettled += (visit, receipt) =>
                {
                    if (shop.CurrentCustomer?.Trade?.RecordsSaleEvidence != false)
                        shop.Get<ShopInvestigation>().RecordSale(shop, visit, receipt);
                };
            });
        });
        RoutineInspection.Register(plan);
        void Ending(string id, string speaker, string lines, int length, string result, Action<ShopVisit> portrait) =>
            new StoryVisit("security/" + id, id, speaker, null, StoryVisit.Lines(speaker, lines, length),
                onEnd: (shop, _) => shop.FinishRun(result), recurring: true).Register(plan, portrait);
        Ending("morningMobLeader", "name_mob_leader", "dialog_morning_mob_", 4, "mob", CustomerPortraits.Citizen);
        Ending("morningSecLeader", "name_security_officer", "dialog_morning_sec_", 3, "sec", CustomerPortraits.Security);
        Ending("morningULHitman", "name_hitman", "dialog_morning_hitman_", 1, "hitman", CustomerPortraits.Mercenary);
        Ending("cartelRetired", "name_cartel_hitman", "dialog_morning_cartel_retired_", 1, "cartel_retired", CustomerPortraits.BlackMarket);
        new StoryVisit("security/sentence", "securityOfficer", "Security Officer", null, (shop, _, key) =>
        {
            var ledger = shop.Get<ShopInvestigation>();
            long amount = ledger.Outstanding;
            bool fine = amount < 300, arrest = amount < 1500;
            string prefix = "dialog_sec_" + (fine ? "fine" : arrest ? "arrest" : "exec") + "_";
            var officer = StoryVisit.Name("name_security_officer");
            if (key == "1") return new DialogueLine(officer, StoryVisit.Text(prefix + "intro"), "crime");
            if (key == "crime") return new DialogueLine(officer, StoryVisit.Text(prefix + "crime", ledger.PrincipalCrime(shop)), fine ? "amount" : "sentence");
            if (key == "amount") return new DialogueLine(officer, StoryVisit.Text(prefix + "amount", amount), "pay");
            if (key == "pay") return new DialogueLine(officer, StoryVisit.Text(prefix + "threat"), choices: new[] {
                new DialogueChoice(StoryVisit.Text(prefix + "choice_pay", amount), "paid", allowed: () => shop.Player.Credits >= amount),
                new DialogueChoice(StoryVisit.Text(prefix + "choice_refuse"), "refuse", allowed: () => shop.Player.Credits < amount) });
            if (key == "paid") return new DialogueLine(officer, StoryVisit.Text(prefix + "pay_1"), leave: () =>
            {
                shop.Player.AddCredits(-amount); shop.Player.Reputation.ForFaction(FactionRanks.Security).Change(-10);
                ledger.crimes.Clear(); ledger.Evidence = 0;
            });
            if (key == "refuse") return new DialogueLine(officer, StoryVisit.Text(prefix + "refuse_1"), "refused");
            if (key == "refused") return new DialogueLine(officer, StoryVisit.Text(prefix + "refuse_2"), leave: () => shop.FinishRun("arrest"));
            if (key == "sentence" && arrest) return new DialogueLine(officer, StoryVisit.Text(prefix + "1"), "last");
            return new DialogueLine(officer, StoryVisit.Text(prefix + (arrest ? "2" : "1")), leave: () => shop.FinishRun(arrest ? "arrest" : "execution"));
        }, recurring: true).Register(plan, CustomerPortraits.Security);
    }
}
