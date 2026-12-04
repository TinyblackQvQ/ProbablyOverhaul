using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class CustomerReception
{
    // Resolved when building the customer definition. Each visit gets its own security and dialogue state.
    private sealed class Profile
    {
        internal bool Officer { get; set; }
        internal bool ImmuneToArrest { get; set; }
        internal bool NonShootable { get; set; }
        internal bool ForceShootable { get; set; }
        internal bool HolsterResumesDialogue { get; set; }
        internal bool ReportDuringDialogue { get; set; }
        internal bool Required { get; set; }
        internal bool FixedPrices { get; set; }
        internal bool ProtectFactionOnReport { get; set; }
        internal int ReportFactionChange { get; set; } = -6;
        internal string Speaker { get; set; }
        internal string AcceptLine { get; set; }
        internal CounterAimReaction AimReaction { get; set; } = ordinaryAim;
        internal bool Sells { get; set; }
        internal bool Buys { get; set; }
        internal bool BasicDialogue { get; set; }

        internal void Assemble(ShopVisit visit)
        {
            var subject = new CounterSecuritySubject
            {
                IsSecurityOfficer = Officer, Arrestable = !ImmuneToArrest, NonShootable = NonShootable,
                ForceShootable = ForceShootable, ReportDuringDialogue = ReportDuringDialogue, DegradeFactionOnGoodsReport = !ProtectFactionOnReport,
                HolsterResumesDialogue = HolsterResumesDialogue,
                ReportFactionChange = ProtectFactionOnReport ? 0 : ReportFactionChange
            };
            visit.Set<ICounterSecuritySubject>(subject);
            visit.Set<IArrestConversation>(subject);
            visit.Set<ICustomerIdentity>(subject);
            visit.Set(AimReaction);
            if (Speaker != null)
                visit.Set<ITradeConversation>(new TradeReplies(visit, Speaker, Sells, Buys, basicDialogue: BasicDialogue, acceptLine: AcceptLine));
        }
    }

    private static readonly ResourceId Arthur = OpeningSchedule.Customer("wanted3"), ArthurNotice = new("ps","wanted_notice","wanted3");
    private static readonly CounterAimReaction ordinaryAim = CounterAimReaction.RandomLines(false);
    private static readonly Profile ordinary = new();
    private static readonly Dictionary<ResourceId, Profile> profiles = Define();

    internal static void Configure(CustomerDefinition customer)
    {
        if (customer.Id.Equals(Arthur)) customer.RandomWarrant = ArthurNotice;
        if (!profiles.TryGetValue(customer.Id, out var profile)) profile = ordinary;
        customer.RequiresVisitBeforeClosing = profile.Required;
        if (profile.FixedPrices && customer.Trade != null) customer.Trade.AllowsBargaining = false;
        customer.Extend(profile.Assemble);
    }

    private static Dictionary<ResourceId, Profile> Define()
    {
        var result = new Dictionary<ResourceId, Profile>();
        void Set(Action<Profile> apply, params string[] customers)
        {
            foreach (var name in customers)
            {
                var id = OpeningSchedule.Customer(name);
                if (!result.TryGetValue(id, out var profile)) result.Add(id, profile = new Profile());
                apply(profile);
            }
        }
        void Replies(string speaker, bool sells, bool buys, params string[] customers) =>
            Set(p => { p.Speaker = speaker; p.Sells = sells; p.Buys = buys; p.BasicDialogue = true; }, customers);
        void ScriptedBuyer(string speaker, string acceptLine, params string[] customers) =>
            Set(p => { p.Speaker = speaker; p.Buys = true; p.AcceptLine = acceptLine; }, customers);
        void PausedConversation(string field,bool forceShootable,params string[] customers)
        {
            var reaction = new CounterAimReaction(shop => new[] { new Dialogue.DialogueLine(null,shop.Texts.Bind(CounterAimReaction.TextId,field)) });
            Set(p => { p.AimReaction = reaction; p.HolsterResumesDialogue = true; p.ForceShootable = forceShootable; },customers);
        }
        PausedConversation("eleanor",true,"eleanorIntro","eleanor2","eleanor3","eleanor4","eleanor5","eleanor6","eleanorScav",
            "eleanor7","eleanor8","eleanor9","eleanorWarned","eleanorFreed");
        PausedConversation("serpico",false,"serpico6","serpico7");

        Set(p => p.Officer = true, "securityInspector", "secSurplusMerchant", "secRequisitionOfficer",
            "patrolOfficer", "securityOfficer", "securityOfficerRevokePermit", "aug_all_clear",
            "offDutyOfficerStoryTreat", "offDutyOfficerStoryBeer", "billy3Officier");
        Set(p => p.FixedPrices = true, "inventor", "inventorIntro", "inventorStorage", "inventorModuleIntro");
        Set(p => p.ImmuneToArrest = true, "securityInspector", "wildMarketplaceIntro", "louBombVisit",
            "louDisguise");
        Set(p => p.NonShootable = true, "inventor", "inventorIntro", "insuranceIntroduction",
            "appraisalBoardIntro", "appraisalBoardIntro2", "appraisalBoardPromotion", "wild2", "loanClerk0",
            "loanClerk1", "loanClerk2");
        Set(p => p.ForceShootable = true, "mentor_display_case_reminder");
        Set(p => p.ReportFactionChange = 6, "wanted2", "wanted2_return");
        Set(p => p.ReportFactionChange = 0, "wanted9", "officerLunSurplus", "officerLunVisit");
        Set(p => p.ProtectFactionOnReport = true, "louOperativeIntroShot", "louOperativeIntro", "louOperativeReward", "louOperativeTrapFailed", "louOperativeQuestioning");
        Set(p => p.ProtectFactionOnReport = true, "wanted5", "wanted5morning", "louBombVisit", "louBoxDrop", "louBoxCollect", "louDemandCollect", "louDisguise", "eleanorUncle");
        Set(p => p.ReportDuringDialogue = true, "blackmailer", "blackmailer_intro", "eleanor4", "eleanor5");
        Set(p => p.Required = true, "morningMobLeader", "morningSecLeader", "cartelRetired", "securityOfficer",
            "cartelHandlerWeekly", "eleanor7", "eleanor8", "eleanor9", "eleanorBailOfficer", "eleanorFreed",
            "eleanorThreat", "eleanorUncle", "georgioLoanPayback", "insuranceIntroduction", "inventorIntro",
            "janitorIntroduction", "landlord", "mentor", "mentorAfterhours", "mentor_bargain", "mentor_shotgun",
            "mentor_display_case", "mentor_event_tip", "mentor_outro", "mentor_visual_inspection", "wanted4",
            "wanted_intro", "wanted_intro2", "wild2");

        Replies("name_eleanor_uncle", true, false, "eleanorUncle");
        Replies("name_supplier", true, false, "supplierIntro");
        Replies("name_supply_runner", true, false, "supplier");
        Replies("name_security_requisition_officer", false, true, "secRequisitionOfficer");
        Replies("name_security_requisition_officer", true, false, "secSurplusMerchant");
        Replies("name_revolution_quartermaster", true, false, "revQuartermaster");
        Replies("name_revolution_raider", true, false, "revRaider");
        Replies("name_pharmacist", true, true, "rareLowerLevelChemist");
        Replies("name_rare_merchant", true, false, "lower_level_rare_merchant");
        Replies("name_food_thief", true, false, "foodThief");
        Replies("name_petty_thief", true, false, "pettyThief");
        Replies("name_upper_level_visitor", false, true, "ulDiscerningShopper", "upperLowerVisitor", "upperLowerVisitorLuxury");
        Replies("name_hydroponic_farmer", true, true, "farmer_standard");
        Replies("name_scavenger", true, false, "food_scav_story", "food_scav_story2", "food_scav_story3", "scavGeneral", "story_cigarette_vendor", "story_cigarette_vendor2", "story_scrap_seller");
        Replies("name_junker", true, false, "junker2");
        Replies("name_lower_level_chemist", true, true, "lowerLevelChemist");
        Replies("name_lower_level_repairman", false, true, "lowerRepairman");
        Replies("name_lower_level_citizen", false, true, "lower_level_flexi_buyer");
        Replies("name_hungry_spacer", false, true, "hungrySpacer");
        Replies("name_spacer_cook", false, true, "spacerChef");
        Replies("name_expedition_supplier", false, true, "expeditionSupplier");
        Replies("name_upper_private_chef", false, true, "privateChef");
        Replies("name_scrap_buyer", false, true, "scrap_byer");
        Replies("name_lower_level_inventor", false, true, "lowerInventor");
        Replies("name_station_engineer", false, true, "stationEngineer");
        Replies("name_spacer", false, true, "spacerHouseholdItem", "spacerFoodVariety", "spacerAmenityVariety", "spacerFoodI", "spacerFoodStory", "spacerFoodStory2");
        Replies("name_young_spacer", false, true, "youngSpacerHousehold");
        Replies("name_lower_level_parent", false, true, "familyMother");
        Replies("name_citizen", false, true, "citizenHousehold");
        Replies("name_upper_level_servant", false, true, "upperMaid");
        Replies("name_maintenance_worker", false, true, "maintenanceWorker");
        Replies("name_off_duty_officer", false, true, "offDutyOfficerStoryTreat");
        Replies("name_lun", false, true, "officerLunVisit");
        Replies("name_scav", true, false, "scavStamp");
        Replies("name_mercenary", false, true, "mercenaryBuyer");
        Replies("name_thirsty_spacer", true, true, "thirstySpacer");
        Replies("name_scav", true, true, "scavWaterShopper");
        Replies("name_spacer", true, true, "waterSpace2");
        Replies("name_water_stockpiler", true, true, "waterStockpiler");
        Replies("name_georgio", true, false, "georgio1", "georgio1_1", "georgio_backpack", "georgio2", "georgio3", "georgio4", "georgio_luck_sale");
        Replies("name_eleanor", true, false, "eleanor5", "eleanor6", "eleanorScav", "eleanor3");
        Replies("name_eleanor", false, true, "eleanor9");
        Replies("name_lun", true, false, "officerLunSurplus");
        Replies("name_thief", true, false, "thief");
        Replies("name_revolutionary_fighter", false, true, "revolutionaryBuyer");
        Replies("name_lower_levels_citizen", false, true, "wanted3");
        ScriptedBuyer("name_lun", "dialog_lun_shot_accept", "officerLunShot");
        ScriptedBuyer("name_lun", "dialog_lun_duty_accept", "officerLunBackOnDuty");
        ScriptedBuyer("name_eleanor", null, "eleanorIntro", "eleanor2");
        ScriptedBuyer("name_serpico", null, "serpico1", "serpico3", "serpico4");
        return result;
    }
}
