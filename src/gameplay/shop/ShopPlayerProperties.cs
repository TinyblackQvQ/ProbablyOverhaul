using ProbablyOverhaul.Players;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Dialogue;
using System.Collections.Generic;

namespace ProbablyOverhaul.Shop;

public static class ShopPlayerProperties
{
    internal static void RegisterTradePenalty(Content.RegistrationPlan plan) => plan.OnRegister(Content.BuiltInFlows.Customers, writer =>
        writer.Edit(writer.Shop.SupplierPlayerAdjustment).RegAfter(static (ref Content.FunctionCall<SupplierQuote, int> call) =>
            call.Result += TradePenaltyFor(call.Arguments.Shop.Player, call.Arguments.Explain)));

    public static readonly PlayerPropertyKey<int> NetworkFavor = new("ps::player_property/network_favor");
    public static readonly PlayerPropertyKey<int> NetworkPricePercent = new("ps::player_property/network_price_percent");
    public static readonly PlayerPropertyKey<int> InsurancePricePercent = new("ps::player_property/insurance_price_percent");
    public static readonly PlayerPropertyKey<bool> Alert = new("ps::player_property/burglary_alert");
    public static readonly PlayerPropertyKey<int> UpperBudgetBonus = new("ps::player_property/upper_budget_bonus");
    public static readonly PlayerPropertyKey<int> TradeReputationBonus = new("ps::player_property/trade_reputation_bonus");
    public static readonly PlayerPropertyKey<int> EvidencePercent = new("ps::player_property/evidence_percent");
    public static readonly PlayerPropertyKey<decimal> ReportRewardMultiplier = new("ps::player_property/report_reward_multiplier");
    public static readonly PlayerPropertyKey<bool> AllowsNegotiation = new("ps::player_property/allows_negotiation");
    public static readonly PlayerPropertyKey<bool> CartelAccess = new("ps::player_property/cartel_access");
    public static readonly PlayerPropertyKey<decimal> SaleMultiplier = new("ps::player_property/sale_multiplier");
    public static readonly PlayerPropertyKey<int> VisitorAdjustment = new("ps::player_property/visitor_adjustment");
    internal static decimal SaleMultiplierFor(IComponentHost seller) =>
        seller != null && seller.TryGet<PlayerProperties>(out var properties) && properties.TryGet(SaleMultiplier, out decimal value) ? value : 1m;

    public static readonly PlayerPropertyKey<int> TradePenaltyPercent = new("ps::player_property/trade_penalty_percent");
    internal static int TradePenaltyFor(IComponentHost party, System.Action<Trading.TradePriceLine> explain = null, int sign = 1)
    {
        if (party == null || !party.TryGet<PlayerProperties>(out var properties) || !properties.TryGet(TradePenaltyPercent, out int value)) return 0;
        if (explain != null) ExplainPenalty(properties, sign, explain);
        return value;
    }
    private static void ExplainPenalty(PlayerProperties properties, int sign, System.Action<Trading.TradePriceLine> explain)
    {
        var totals = new Dictionary<DialogueText, long>();
        properties.VisitContributions(TradePenaltyPercent, (source, amount) => {
            if (amount == 0) return;
            var label = source switch {
                TradePenaltyReason reason => reason.Label,
                DialogueText text => text,
                Resources.IContentDefinition definition => new DialogueText(definition.Id, "name", null),
                _ => Trading.TradeQuoteText.Player
            };
            totals.TryGetValue(label, out var previous);
            totals[label] = previous + amount;
        });
        foreach (var pair in totals) Trading.TradeQuoteText.Percent(explain, pair.Key, sign * pair.Value);
    }
    internal static void SetAlcoholDays(Player player, int days) => SetWithdrawal(player, DaysSinceAlcoholUse, days);

    public static readonly PlayerPropertyKey<bool> NicotineDependence = new("ps::player_property/nicotine_dependence");
    public static readonly PlayerPropertyKey<int> DaysSinceNicotineUse = new("ps::player_property/days_since_nicotine_use");
    public static readonly PlayerPropertyKey<int> DaysSinceNarcoticRelief = new("ps::player_property/days_since_narcotic_relief");
    public static readonly PlayerPropertyKey<bool> Sentinel = new("ps::player_property/sentinel");
    public static readonly PlayerPropertyKey<int> DaysSinceInjection = new("ps::player_property/days_since_injection");
    public static readonly PlayerPropertyKey<int> SentinelDamage = new("ps::player_property/sentinel_damage");
    private static readonly TradePenaltyReason nicotinePenalty = new(Trading.TradePriceReasons.Addiction),
        narcoticPenalty = new(Trading.TradePriceReasons.Addiction), alcoholPenalty = new(Trading.TradePriceReasons.Addiction);
    private static TradePenaltyReason WithdrawalSource(PlayerPropertyKey<int> key) =>
        key == DaysSinceNicotineUse ? nicotinePenalty :
        key == DaysSinceAlcoholUse ? alcoholPenalty :
        key == DaysSinceNarcoticUse || key == DaysSinceNarcoticRelief ? narcoticPenalty :
        throw new System.ArgumentException("Unknown withdrawal clock.", nameof(key));
    internal static void ClearWithdrawalPenalty(Player player, PlayerPropertyKey<int> key) =>
        player.Properties.RemoveModifier(TradePenaltyPercent, WithdrawalSource(key));
    internal static void SetWithdrawal(Player player, PlayerPropertyKey<int> key, int days)
    {
        player.Properties.Set(key, days);
        bool narcotic = key == DaysSinceNarcoticUse || key == DaysSinceNarcoticRelief;
        int effective = narcotic ? System.Math.Min(player.Properties.Get(DaysSinceNarcoticUse), player.Properties.Get(DaysSinceNarcoticRelief)) : days;
        var source = WithdrawalSource(key);
        if (effective >= 3) player.Properties.SetModifier(TradePenaltyPercent, source, 8);
        else player.Properties.RemoveModifier(TradePenaltyPercent, source);
    }

    public static readonly PlayerPropertyKey<int> AppraisalEnrollmentCost = new("ps::player_property/appraisal_enrollment_cost");
    public static readonly PlayerPropertyKey<bool> NewspaperDelivery = new("ps::player_property/newspaper_delivery");
    public static readonly PlayerPropertyKey<int> ExtraSearches = new("ps::player_property/extra_searches");
    public static readonly PlayerPropertyKey<bool> CarefulSearch = new("ps::player_property/careful_search");
    public static readonly PlayerPropertyKey<bool> DecliningMobility = new("ps::player_property/declining_mobility");
    public static readonly PlayerPropertyKey<bool> AlcoholDependence = new("ps::player_property/alcohol_dependence");
    public static readonly PlayerPropertyKey<int> DaysSinceAlcoholUse = new("ps::player_property/days_since_alcohol_use");
    public static readonly PlayerPropertyKey<int> Luck = new("ps::player_property/luck");
    public static readonly PlayerPropertyKey<bool> CanScavenge = new("ps::player_property/can_scavenge");
    public static readonly PlayerPropertyKey<bool> CommissaryAccess = new("ps::player_property/commissary_access");
    public static readonly PlayerPropertyKey<bool> PostedFugitivesVisit = new("ps::player_property/posted_fugitives_visit");
    public static readonly PlayerPropertyKey<bool> JanitorialMembership = new("ps::player_property/janitorial_membership");
    public static readonly PlayerPropertyKey<bool> NarcoticDependence = new("ps::player_property/narcotic_dependence");
    public static readonly PlayerPropertyKey<int> DaysSinceNarcoticUse = new("ps::player_property/days_since_narcotic_use");

    public static readonly PlayerPropertyKey<bool> WaiveOutingPenalty = new("ps::player_property/waive_outing_penalty");
}

/// <summary>Pass a separate source to SetModifier for each independent trade penalty.
/// Sources sharing the same label instance are grouped into one line on the quote.</summary>
public sealed class TradePenaltyReason
{
    public DialogueText Label { get; }
    public TradePenaltyReason(DialogueText label) => Label = label ?? throw new System.ArgumentNullException(nameof(label));
}
