using ProbablyOverhaul.Players;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

public static class ShopPlayerProperties
{
    public static readonly PlayerPropertyKey<int> NetworkFavor = new("ps::player_property/network_favor");
    public static readonly PlayerPropertyKey<int> NetworkPricePercent = new("ps::player_property/network_price_percent");
    public static readonly PlayerPropertyKey<int> InsurancePricePercent = new("ps::player_property/insurance_price_percent");
    public static readonly PlayerPropertyKey<bool> Alert = new("ps::player_property/burglary_alert");
    public static readonly PlayerPropertyKey<int> StartingStorageWidth = new("ps::player_property/starting_storage_width");
    public static readonly PlayerPropertyKey<int> UpperBudgetBonus = new("ps::player_property/upper_budget_bonus");
    public static readonly PlayerPropertyKey<int> TradeReputationBonus = new("ps::player_property/trade_reputation_bonus");
    public static readonly PlayerPropertyKey<int> EvidencePercent = new("ps::player_property/evidence_percent");
    public static readonly PlayerPropertyKey<bool> AllowsNegotiation = new("ps::player_property/allows_negotiation");
    public static readonly PlayerPropertyKey<bool> CartelAccess = new("ps::player_property/cartel_access");
    public static readonly PlayerPropertyKey<decimal> SaleMultiplier = new("ps::player_property/sale_multiplier");
    public static readonly PlayerPropertyKey<int> VisitorAdjustment = new("ps::player_property/visitor_adjustment");
    internal static decimal SaleMultiplierFor(IComponentHost seller) =>
        seller != null && seller.TryGet<PlayerProperties>(out var properties) && properties.TryGet(SaleMultiplier, out decimal value) ? value : 1m;

    public static readonly PlayerPropertyKey<int> TradePenaltyPercent = new("ps::player_property/trade_penalty_percent");
    internal static int TradePenaltyFor(IComponentHost party) =>
        party != null && party.TryGet<PlayerProperties>(out var properties) && properties.TryGet(TradePenaltyPercent,out int value) ? value : 0;
    internal static void SetAlcoholDays(Player player, int days) => SetWithdrawal(player, DaysSinceAlcoholUse, days);

    public static readonly PlayerPropertyKey<bool> NicotineDependence = new("ps::player_property/nicotine_dependence");
    public static readonly PlayerPropertyKey<int> DaysSinceNicotineUse = new("ps::player_property/days_since_nicotine_use");
    public static readonly PlayerPropertyKey<int> DaysSinceNarcoticRelief = new("ps::player_property/days_since_narcotic_relief");
    public static readonly PlayerPropertyKey<bool> Sentinel = new("ps::player_property/sentinel");
    public static readonly PlayerPropertyKey<int> DaysSinceInjection = new("ps::player_property/days_since_injection");
    public static readonly PlayerPropertyKey<int> SentinelDamage = new("ps::player_property/sentinel_damage");
    internal static void SetWithdrawal(Player player, PlayerPropertyKey<int> key, int days)
    {
        player.Properties.Set(key, days);
        bool narcotic = key == DaysSinceNarcoticUse || key == DaysSinceNarcoticRelief;
        int effective = narcotic ? System.Math.Min(player.Properties.Get(DaysSinceNarcoticUse), player.Properties.Get(DaysSinceNarcoticRelief)) : days;
        var source = narcotic ? DaysSinceNarcoticUse : key;
        if (effective >= 3) player.Properties.SetModifier(TradePenaltyPercent, source, 8);
        else player.Properties.RemoveModifier(TradePenaltyPercent, source);
    }

    public static readonly PlayerPropertyKey<int> AppraisalEnrollmentCost = new("ps::player_property/appraisal_enrollment_cost");
    public static readonly PlayerPropertyKey<bool> NewspaperDelivery = new("ps::player_property/newspaper_delivery");
    public static readonly PlayerPropertyKey<int> OutingRestNights = new("ps::player_property/outing_rest_nights");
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
