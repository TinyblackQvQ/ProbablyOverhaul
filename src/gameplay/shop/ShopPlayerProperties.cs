using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public static class ShopPlayerProperties
{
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
    public static readonly PlayerPropertyKey<int> BaseAttractivenessAdjustment = new("ps::player_property/base_attractiveness_adjustment");
    public static readonly PlayerPropertyKey<int> SupplierDeliveryDaysOffset = new("ps::player_property/supplier_delivery_days_offset");

    public static readonly PlayerPropertyKey<int> TradePenaltyPercent = new("ps::player_property/trade_penalty_percent");
    public static readonly PlayerPropertyKey<bool> NicotineDependence = new("ps::player_property/nicotine_dependence");
    public static readonly PlayerPropertyKey<int> DaysSinceNicotineUse = new("ps::player_property/days_since_nicotine_use");
    public static readonly PlayerPropertyKey<int> DaysSinceNarcoticRelief = new("ps::player_property/days_since_narcotic_relief");
    public static readonly PlayerPropertyKey<bool> Sentinel = new("ps::player_property/sentinel");
    public static readonly PlayerPropertyKey<int> DaysSinceInjection = new("ps::player_property/days_since_injection");
    public static readonly PlayerPropertyKey<int> SentinelDamage = new("ps::player_property/sentinel_damage");
    public static readonly PlayerPropertyKey<int> AppraisalEnrollmentCost = new("ps::player_property/appraisal_enrollment_cost");
    public static readonly PlayerPropertyKey<int> AppraisalJoinPricePercent = new("ps::player_property/appraisal_join_price_percent");
    public static readonly PlayerPropertyKey<bool> Specialist = new("ps::player_property/specialist");
    public static readonly PlayerPropertyKey<bool> NewspaperDelivery = new("ps::player_property/newspaper_delivery");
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
