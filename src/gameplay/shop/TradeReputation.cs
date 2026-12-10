using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public sealed class FactionTradeReputation : ITradeStandingForecast, ITradeReputation, ICustomerFaction
{
    public ResourceId Faction { get; }
    public ReputationStanding GetStanding(Player player) => player.Reputation.ForFaction(Faction);
    public double FactionFactor { get; }
    public double BuyFactor { get; set; } = 1;
    public double SellFactor { get; set; } = 1;
    public FactionTradeReputation(ResourceId faction, double factionFactor = 1)
    { Faction = faction; FactionFactor = factionFactor; }
    public (double Multiplier,double PerThousand) Estimate(Player player, IBargaining terms, TradeDirection direction, BargainOffer? offer, int percent)
    {
        double initial = direction == TradeDirection.PlayerSells ? SellFactor : BuyFactor;
        double multiplier = offer.HasValue && terms is IBargainForecast preview ? preview.PreviewReputation(direction,initial,offer.Value,percent)
            : terms?.ReputationFactor(direction,initial) ?? initial;
        double perThousand = multiplier * FactionFactor * 2.5;
        if (perThousand > 0 && player.Properties.TryGet(ShopPlayerProperties.TradeReputationBonus, out int bonus))
            perThousand *= 1 + bonus / 100d;
        return (multiplier, perThousand);
    }
    public void OnCompleted(Player player, TradeReceipt trade)
    {
        bool sold = ReferenceEquals(player, trade.Seller);
        double factor = sold ? SellFactor : BuyFactor;
        var participant = sold ? trade.Buyer : trade.Seller;
        var direction = sold ? TradeDirection.PlayerSells : TradeDirection.PlayerBuys;
        if (participant.TryGet<IBargaining>(out var terms)) factor = terms.ReputationFactor(direction,factor);
        if (sold && trade.Price != trade.QuotedPrice) factor++;
        long settledBasis = sold ? trade.QuotedPrice : trade.Price;
        double preBargain = settledBasis;
        if (terms != null)
        {
            decimal negotiated = terms.PriceFactor(direction);
            if (negotiated > 0 && negotiated != 1) preBargain = (double)decimal.Round(settledBasis / negotiated);
        }
        double amount = Math.Round(preBargain * factor);
        if (!sold) amount = Math.Round(amount * (1 + TradeRestrictions.StolenBand(trade.Item) / 2.0));
        int restriction = sold ? 0 : trade.Item.LevelFor(player);
        if (restriction >= 2) amount = Math.Round(amount * (1 + restriction / 2.0));
        amount = Math.Round(amount * FactionFactor);
        if (amount > 0 && player.Properties.TryGet(ShopPlayerProperties.TradeReputationBonus, out int percent))
            amount = Math.Round(amount * (1 + percent / 100.0));
        player.Reputation.ForFaction(Faction).Change(amount / 400.0);
    }
    // REV13 tourists have a faction and a buying premium, but no reputation account.
    private sealed class TouristFaction : ICustomerFaction
    {
        public ResourceId Faction { get; } = new("ps","faction","tourist");
        public ReputationStanding GetStanding(Player player) => null;
    }

    private static readonly TouristFaction SharedTourist = new();

    internal static void Attach(ShopVisit visit, ResourceId factionId, double customerFactor = 1)
    {
        if (visit == null || factionId.Source == null) return;
        if (string.Equals(factionId.Id, "tourist", StringComparison.Ordinal))
        {
            visit.Set<ICustomerFaction>(SharedTourist);
            return;
        }
        double factor = factionId.Id switch
        {
            "lower_level" => .66,
            "upper_level" => 1.2000000476837158,
            _ => 1
        };
        var standing = new FactionTradeReputation(factionId, factor) { BuyFactor = customerFactor, SellFactor = customerFactor };
        visit.Set<ICustomerFaction>(standing);
        visit.Set<ITradeReputation>(standing);
        visit.Set<ITradeStandingForecast>(standing);
    }
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.Customers, w =>
        {
            void Refuse(string members, Func<ShopSession,int> chance)
            {
                foreach (var key in members.Split(' '))
                    if (w.Shop.TryGetCustomer(new ResourceId("ps", "customer", key), out var customer) && customer.Trade?.BuysItems == true)
                        w.Edit(customer.RefuseContrabandChance).RegAfter((ref FunctionCall<ShopSession, int?> call) =>
                            call.Result ??= chance(call.Arguments));
            }
            Refuse("OldScav1 addictBarter addictBarterBlood addictGeneralBarter brokenMachineIntro foodBuyer food_scav_story food_scav_story2 food_scav_story3 georgio1 georgio1_1 georgio2 georgio3 georgio4 georgioLoan georgioLoanPayback georgioSerpicoLetter georgio_assistance georgio_backpack georgio_luck_intro georgio_luck_sale georgio_nuclear_waste greytide junker lover luckyScavStory machine_scrapper normalFoodBarter peatMinorClient retired_junker retired_junker_intro scavAppraisal scavBarter scavBlood scavCrate scavGeneral scavHaul scavInspectable scavStamp scavWaterMinor scavWaterShopper scavenger scavengerHousehold scrap_byer sickChildCaretaker storyFoodBarter story_cigarette_vendor story_cigarette_vendor2 story_scrap_seller story_water_buyer story_water_buyer2 waterHishonestSellerScav waterScavenger waterSellerScav",
                shop => 25 - (int)shop.Player.Reputation.ForFaction(FactionRanks.Lower).Amount / 4);
            Refuse("blackmailer blackmailer_intro businessPermitOfficial caseEnjoyer clinicVolunteer corporateBuyer farmerSeedBuyer foodBankBuyer foreman generic_water_buyer grandpa_cheng_2 grandpa_cheng_3 grandpa_cheng_ill grandpa_cheng_intro grandpa_cheng_referral iceMiner landlord_wholesale ll_gun_buyer ll_gun_seller lotteryRep lowerLevelChemistBarter lowerLevelCitizenMaintenanceBuying lowerLevelCitizenPowerBuying lower_level_flexi_buyer lunCriminel lynching_citizen merc_gun_buyer merc_gun_seller nellis1 nellis2 nellis3 nellis4 panicBuyer panickedShopkeeperWeaponBuyer pharmacist radioactiveWasteCustomer retired_aquafarmer retired_chemist retired_farmer retired_gunsmith retired_rancher retired_water_merchant retired_winemaker sawyer_grandpa_cheng serpico6 serpico7 shadyFarmer supplier supplierIntro waterCompany waterSpace2", _ => 35);
            Refuse("caseEnjoyerReturning conspiracyMinor desperateAddict officerLunBackOnDuty officerLunShot", _ => 0);
            void Group(string faction, double factor, string members, double customerFactor = 1)
            {
                var id = new ResourceId("ps", "faction", faction);
                foreach (string key in members.Split(' '))
                    if (w.Shop.TryGetCustomer(new ResourceId("ps", "customer", key), out var customer))
                        customer.Extend(v => {
                            if (v.TryGet<IEquipmentOrder>(out var order) && order.IsFactionOrder) return;
                            var standing = new FactionTradeReputation(id,factor) { BuyFactor = customerFactor, SellFactor = customerFactor };
                            v.Set<ICustomerFaction>(standing);
                            v.Set<ITradeReputation>(standing);
                            v.Set<ITradeStandingForecast>(standing);
                        });
            }
            Group("lower_level", .66, "spacerMedical sickChildCaretaker lowLevelDoctor clinicNurse scavenger selfDefenseEnthusiast wornOutSpacer merchant spacerFood junker scavCrate scavInspectable scavBlood normalFoodBarter addictGeneralBarter scavGenericFoodSeller scavGenericMaterialSeller scavGenericMedSeller scavGenericHouseholdSeller");
            Group("upper_level", 1.2000000476837158, "hospitalAdmin privateSecurityContractor upperLevelHedonist brokeUpperLevel");
            Group("black_market", 1, "shadyMerchant thiefGenericFoodSeller thiefGenericMaterialSeller thiefGenericMedSeller thiefGenericHouseholdSeller janitorUEIntroduction janitorUEIntroductionFence");
            Group("upper_level", 1.2000000476837158, "eleanor4", 2);
            Group("upper_level", 1.2000000476837158, "ulDiscerningShopper upperLevelCharity upperLowerVisitor upperLowerVisitorLuxury shadyPharma privateChef upperMaid ul_gun_buyer eleanorWarned eleanor7 eleanor8 eleanor9 waterStockpiler");
            Group("lower_level", .66, "ll_gun_buyer merc_gun_buyer lower_level_gunsmith rareLowerLevelChemist lower_level_rare_merchant junker2 farmer_standard scavStamp inventor lowerLevelChemist miner scavGeneral lower_level_flexi_buyer scavAppraisal addictBarter storyFoodBarter food_scav_story food_scav_story2 food_scav_story3 story_scrap_seller story_cigarette_vendor lucky_scavenger retired_gunsmith story_cigarette_vendor2 spacerFoodStory spacerFoodStory2 inventorIntro spacerFoodI hungrySpacer spacerChef expeditionSupplier lowerRepairman scrap_byer maintenanceWorker lowerInventor stationEngineer spacerHouseholdItem youngSpacerHousehold familyMother citizenHousehold georgio1 georgio1_1 georgio_backpack georgio_assistance georgio2 georgio3 georgio4 georgio_luck_intro georgio_luck_sale georgio_nuclear_waste eleanor5 eleanor6 eleanorScav lunCriminel");
            Group("lower_level", .66, "stationEngineerMinor minerMinor nurseMinor2 scavWaterMinor scavHaul minorMerc annoyedEngineer salvagePilot sickLowers lowerLevelElder OldScav1 lover farmerMinor lotteryWinnerMinor peatMinorClient conspiracyMinor wanted1 wanted1_return wanted2 wanted2_return wanted6 wanted6_supply wanted6_finale wanted7 wanted8 wanted8_weekly wanted8_return wanted8_vandal wanted9");
            Group("upper_level", 1.2000000476837158, "upperLevelVisitorMinor upperLevelCitizenPowerBuying");
            Group("lower_level", .66, "foodBankBuyer", 3);
            Group("lower_level", .66, "supplier supplierIntro");
            Group("lower_level", .66, "iceMiner foreman scavengerHousehold panicBuyer corporateBuyer generic_water_buyer foodBuyer pharmacist farmerSeedBuyer lynching_citizen lowerLevelCitizenPowerBuying lowerLevelCitizenMaintenanceBuying panickedShopkeeperWeaponBuyer clinicVolunteer desperateAddict shadyFarmer nellis1 nellis2 nellis3 nellis4 caseEnjoyer caseEnjoyerReturning retired_water_merchant waterSpace2 thirstySpacer scavWaterShopper");
            Group("lower_level", .66, "food_shortage_client food_surplus_client medical_shortage_client medical_surplus_client substance_shortage_client substance_surplus_client material_shortage_client material_surplus_client weapon_armor_shortage_client weapon_armor_surplus_client");
            var tourist = new TouristFaction();
            foreach (var key in new[] { "cluelessTouristBuyer","touristWeaponSouvenirBuyer","touristJunkSouvenirBuyer","foodieTourist","foodieTouristReturning" })
                if (w.Shop.TryGetCustomer(new ResourceId("ps","customer",key),out var customer))
                {
                    customer.Extend(v => v.Set<ICustomerFaction>(tourist));
                    w.ReplaceMain(customer.BidAdjustmentPercent, (_, _) => 15);
                    if (customer.Trade != null) customer.Trade.BidAdjustmentLabel = Trading.TradePriceReasons.Tourist;
                }
            Group("security", 1, "patrolOfficer");
            Group("black_market", 1, "woundedMan sawyerButcherOffer");
            Group("security", 1, "secSurplusMerchant secRequisitionOfficer", 2);
            Group("security", 1, "officerLunSurplus officerLunVisit officerLunBackOnDuty");
            Group("cartel", 1, "cartelWoundedSoldier", 3);
            Group("black_market", 1, "street_dealer thief pettyThief foodThief shadyCustomerInformation criminalBuyerThief criminalBuyerMerc scalper poisonBuyer");
            Group("revolution", 1, "revolutionaryBuyer revQuartermaster revRaider wanted3 wanted4 wanted4Normal");
        });
    }
}
