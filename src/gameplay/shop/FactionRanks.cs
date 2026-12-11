using ProbablyOverhaul.Content;
using System;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.I18n;
using static ProbablyOverhaul.Shop.ShopReputationProperties;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public static class FactionRanks
{
    public static readonly ResourceId Lower = new("ps","faction","lower_level"), Upper = new("ps","faction","upper_level"),
        Security = new("ps","faction","security"), Market = new("ps","faction","black_market"),
        Revolution = new("ps","faction","revolution"), Cartel = new("ps","faction","cartel");

    public static long Budget(ShopSession shop, ShopVisit visit, long basis)
    {
        var properties = shop.Player.Get<PlayerProperties>();
        decimal total = basis;
        void Add(int pct) => total += decimal.Round(basis * (decimal)pct / 100);
        Add(properties.GetOrDefault(ReviewBudgetPercent));
        Add(properties.GetOrDefault(VendorBudgetPercent));
        if (visit.TryGet<ICustomerFaction>(out var faction) && faction.Faction.Equals(Upper) &&
            shop.Player.Get<PlayerProperties>().TryGet(ShopPlayerProperties.UpperBudgetBonus, out int bonus)) Add(bonus);
        if (shop.TryGet<ShopPromotion>(out var promotion)) Add(promotion.EndorsementBudgetPercent.Value);
        Add(shop.Get<ShopAttraction>().Attractiveness switch { >= 900 => 100, >= 750 => 75, >= 600 => 50, >= 450 => 25, >= 300 => 10, _ => 0 });
        return (long)Math.Clamp(total, 0, long.MaxValue);
    }

    internal static FactionDefinition.Rank[] For(FunctionWriter writer, string faction, TextCatalog texts)
    {
        FactionDefinition.Rank Rank(string name, int threshold, Action<PlayerEffectBinding> bind = null, params object[] args)
        {
            var id = new ResourceId(ResourceId.VanillaSource, "faction_rank", name);
            return new FactionDefinition.Rank(writer, id, threshold, texts.Bind(id, "name"), texts.Bind(id, "description"),
                texts.Bind(id, "flavor"), bind, args);
        }
        return faction switch
        {
            "lower_level" => new[] {
                Rank("llreferal", 20, b => b.Modify(ShopPlayerProperties.VisitorAdjustment, 1), 100, 1),
                Rank("lltips", 60, b => { b.Modify(LowerMarketIntelligence, true); b.Modify(MarketRumorChance, 4); }),
                Rank("llraregood", 40, b => b.Modify(RareMerchantVisits, true)),
                Rank("lltightlips", 80, b => b.Modify(LowerTradeEvidenceDiscount, 50), 0.5f),
                Rank("llpillar", 100, b => { b.Modify(NetworkDiscountPercent, 15); b.Modify(InventorMarkupDiscount, 15); }, 15),
                Rank("llpoorreviews", -20, b => b.Modify(ShopPlayerProperties.VisitorAdjustment, -1), 100, 1),
                Rank("lldistrusted", -40, b => b.Modify(LowerContrabandRefused, true)),
                Rank("lllynch", -100, b => b.Modify(MobLeaderSummons, true)),
                Rank("lltarget", -60, b => { b.Modify(ShopPlayerProperties.InsurancePricePercent, 200); b.Modify(BurglaryChanceAdjustment, 33); }, 2),
                Rank("llavoided", -80, b => b.Modify(SupplierBoycott, true)),
            },
            "upper_level" => new[] {
                Rank("ul_touristtrap", -40, b => b.Modify(UpperVisitorChanceAdjustment, -3)),
                Rank("ul_petition", -60, b => { b.Modify(PetitionEvidenceBonus, 50); b.Own(b.Player.Get<PlayerReputation>().ForFaction(Security).AddLossMultiplier(2)); }, 2f, 1.5f),
                Rank("ul_discerning_taste", 0, b => b.Modify(LuxuryShopperVisits, true)),
                Rank("ul_tips", 20, b => b.Modify(UpperBidBonus, 15), 15),
                Rank("ul_charity", 40, b => b.Modify(CharityVisits, true)),
                Rank("ul_gossip", 60, b => b.Modify(UpperMarketIntelligence, true)),
                Rank("ul_household_name", 80, b => b.Modify(UpperGuestChance, 20), 20, 1),
                Rank("ul_top_review", 100, b => b.Modify(ReviewBudgetPercent, 25), 25),
                // ul_hitman is defined in REV13 source but omitted from StoreReputation.CreatePerks("FACTION_UPPER_LEVEL").
            },
            "security" => new[] {
                Rank("sec_requisition", 0, b => b.Modify(RequisitionVisits, true)),
                Rank("sec_alarm_ignored", -40, b => b.Modify(ReportsIgnored, true)),
                Rank("sec_immediate_arrest", -100, b => b.Modify(ArrestSummons, true)),
                Rank("sec_thorough_inspection", -80, b => b.Modify(ThoroughInspections, true)),
                Rank("sec_watchlist", -20, b => b.Modify(InvestigationPriorityBonus, 20), 1.2f),
                Rank("sec_priority", -60, b => b.Modify(InvestigationPriorityBonus, 50), 1.5f),
                Rank("sec_protection", 40, b => b.Modify(BurglaryChanceAdjustment, -16)),
                Rank("sec_surplus", 20, b => b.Modify(SurplusMerchantVisits, true)),
                Rank("sec_vip", 100, b => { b.Modify(BurglaryExemption, true); b.Modify(InspectionExemption, true); }),
                Rank("sec_trusted", 60, b => { b.Modify(SecurityMarketIntelligence, true); b.Modify(InvestigationDiscount, 50); b.Modify(ExtendedInspectionInterval, true); }),
                Rank("sec_reliable_vendor", 80, b => { b.Modify(VendorBudgetPercent, 50); b.Modify(GuaranteedSurplusStock, true); }, 50),
            },
            "black_market" => new[] {
                Rank("bm_distrusted", -40, b => { b.Modify(MarketContrabandRefused, true); b.Modify(JanitorialSurcharge, 100); }),
                Rank("bm_uninsurable", -60, b => b.Modify(InsuranceRefused, true)),
                Rank("bm_small_time_broker", 20),
                Rank("bm_honor", 0, null, 1.5f),
                Rank("bm_reliable", 40, b => { b.Modify(ThiefVisits, true); b.Modify(GuaranteedThiefCrate, true); }),
                Rank("bm_network", 60, b => b.Modify(BlackMarketIntelligence, true)),
            },
            "revolution" => new[] {
                Rank("rev_blacklisted", -40, b => b.Modify(RevolutionBuyerBoycott, true)),
                Rank("rev_raid_loot", 80, b => b.Modify(RaiderVisits, true)),
                Rank("rev_friend", 60, b => b.Modify(RevolutionMarketIntelligence, true)),
                Rank("rev_hit", -100, b => b.Modify(RevolutionHitOrdered, true)),
                Rank("rev_quartermaster", 40, b => b.Modify(QuartermasterVisits, true)),
                Rank("rev_request", 20, b => b.Modify(RevolutionRequests, true)),
            },
            "cartel" => new[] {
                Rank("cartel_retired", -100, b => b.Modify(CartelRetirementSummons, true)),
                Rank("cartel_increased_stipend", 25, b => b.Modify(CartelStipendPerStanding, 4)),
                Rank("cartel_reliable_chemist", 50, b => b.Modify(DiscountedCartelMaterials, true), 50),
                Rank("cartel_authorized_exit", 100, b => b.Modify(CartelExitNegotiation, true)),
            },
            _ => System.Array.Empty<FactionDefinition.Rank>()
        };
    }
}
