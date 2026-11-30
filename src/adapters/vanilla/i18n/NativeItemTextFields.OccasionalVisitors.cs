using System.Collections.Generic;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static partial class NativeItemTextFields
{
    private static void AddOccasionalVisitorFields(List<Binding> fields)
    {
        void Guest(string id, string name, string prefix, int lines)
        {
            fields.Add(new("ClientName",name,"customer/" + id + ":name"));
            for (int i=1;i<=lines;i++) fields.Add(new("Dialogue",prefix+i,"customer/" + id + ":line_" + i));
        }
        Guest("stationEngineerMinor", "name_station_engineer", "dialog_minor_engineer_", 7);
        Guest("minerMinor", "name_miner", "dialog_minor_miner_", 5);
        Guest("nurseMinor", "name_mid_level_nurse", "dialog_minor_nurse1_", 4);
        Guest("nurseMinor2", "name_lower_level_nurse", "dialog_minor_nurse2_", 7);
        Guest("scavWaterMinor", "name_sick_scav", "dialog_minor_scav_water_", 6);
        Guest("scavHaul", "name_scav", "dialog_minor_scav_haul_", 9);
        Guest("patrolOfficer", "name_security_officer", "dialog_minor_patrol_", 7);
        Guest("woundedMan", "name_wounded_man", "dialog_minor_wounded_", 6);
        Guest("upperLevelVisitorMinor", "name_upper_level_citizen", "dialog_minor_ul_visitor_", 11);
        Guest("minorMerc", "name_mercenary", "dialog_minor_merc_", 7);
        Guest("annoyedEngineer", "name_annoyed_engineer", "dialog_minor_annoyed_eng_", 7);
        Guest("salvagePilot", "name_salvage_ship_pilot", "dialog_minor_salvage_pilot_", 6);
        Guest("sickLowers", "name_sick_lower_levels_citizen", "dialog_minor_sick_lowers_", 8);
        Guest("lowerLevelElder", "name_lower_levels_elder", "dialog_minor_elder_", 7);
        Guest("OldScav1", "name_old_scav", "dialog_minor_old_scav_", 12);
        Guest("lover", "name_desperate_lover", "dialog_minor_lover_", 9);
        Guest("farmerMinor", "name_hydroponic_farmer", "dialog_minor_farmer_", 4);
        Guest("lotteryWinnerMinor", "name_upper_level_citizen", "dialog_minor_lottery_", 6);
        Guest("peatMinorClient", "name_scavenger", "dialog_minor_peat_", 6);
        Guest("conspiracyMinor", "name_conspiracy_theorist", "dialog_minor_conspiracy_", 12);
        Guest("radioactiveWasteCustomer", "name_corporate_waste_manager", "dialog_minor_nuclear_", 2);
        Guest("wanted1", "name_lower_levels_citizen", "dialog_wanted1_", 3);
        Guest("wanted2", "name_lower_levels_citizen", "dialog_wanted2_", 3);
        Guest("wanted6", "name_li_bei_wen", "dialog_wanted6_", 8);
        Guest("wanted7", "name_lower_levels_worker", "dialog_wanted7_", 2);
        Guest("wanted8", "name_john_smith", "dialog_wanted8_", 6);
        Guest("wanted9", "name_security_officer", "dialog_wanted9_vip_", 3);
        fields.Add(new("Dialogue","dialog_wanted9_vip_last_open","customer/wanted9:tell_prompt"));
        fields.Add(new("Dialogue","dialog_minor_old_scav_player","customer/OldScav1:reply"));
        Guest("wanted1_return","name_lower_levels_citizen","dialog_wanted1_return_",3);
        Guest("wanted6_supply","name_li_bei_wen","dialog_wanted6_supply_",6);
        Guest("wanted6_finale","name_li_bei_wen","dialog_wanted6_finale_",4);
        fields.Add(new("Dialogue","dialog_wanted6_thanks","customer/wanted6:thanks"));
        foreach (string key in new[] { "none","enough","leave" })
            fields.Add(new("Dialogue","dialog_wanted6_supply_" + key,"customer/wanted6_supply:" + key));
        fields.Add(new("UI","ui_nego_donate_items","window/trade:donate"));
        fields.Add(new("Item","item_li_formula_name","wanted_notice/wanted6:formula_name"));
        for (int n = 1; n <= 5; n++)
        {
            fields.Add(new(n <= 3 ? "UI" : "Mechanic", n <= 3 ? "book_chem_p2_s" + n + "_title" : "note_li_formula_s" + n + "_title",
                "wanted_notice/wanted6:heading_" + n));
            fields.Add(new("Mechanic", "note_li_formula_s" + n + "_body", "wanted_notice/wanted6:body_" + n));
        }
        fields.Add(new("Mechanic","note_li_formula_s4_note","wanted_notice/wanted6:appendix_4"));
        Guest("wanted2_return","name_lower_levels_citizen","dialog_wanted2_return_",1);
        Guest("wanted8_weekly","name_john_smith","dialog_spacer_food_",2);
        Guest("wanted8_return","name_john_smith","dialog_wanted8_return_",5);
        Guest("wanted8_vandal","name_john_smith","dialog_wanted8_vandal_",3);
        Guest("sawyerButcherOffer","name_sawyer","dialog_sawyer_butcher_",4);
        fields.Add(new("Dialogue","dialog_wanted7_plea_thanks","customer/wanted7:thanks"));
        fields.Add(new("Dialogue","dialog_wanted7_return_2","customer/wanted7:return_2"));
        foreach (string id in new[] { "wanted1","wanted2","wanted6","wanted7" })
            for (int n=1;n<=(id is "wanted6" or "wanted7" ? 2 : 3);n++)
                fields.Add(new("Dialogue","dialog_"+id+(id=="wanted2"?"_warning_":"_plea_")+n,"customer/"+id+":warning_"+n));
        foreach (string id in new[] { "wanted1","wanted1_return","wanted2","wanted2_return","wanted6","wanted6_supply","wanted6_finale","wanted8","wanted8_weekly","wanted8_return","wanted8_vandal","wanted9" })
        {
            string poster=id.Split('_')[0];
            string client=id is "wanted8_vandal" or "wanted8_return"?id:poster;
            fields.Add(new("Dialogue","dialog_"+client+"_arrest_client","customer/"+id+":arrest_client"));
            if (id is "wanted1" or "wanted1_return" or "wanted9")
                for(int n=1;n<=2;n++) fields.Add(new("Dialogue","dialog_"+poster+"_arrest_sec_"+n,"customer/"+id+":arrest_sec_"+n));
            else fields.Add(new("Dialogue","dialog_"+(id=="wanted8_vandal"?id:poster)+"_arrest_sec","customer/"+id+":arrest_sec"));
        }
        fields.Add(new("Mechanic","mech_nightlog_vandalized_john_smith","wanted_notice/wanted8:vandalism"));
        fields.Add(new("Mechanic","mech_nightlog_vandalism_butcher","wanted_notice/wanted2:vandalism"));
        fields.Add(new("Item","item_scav_journal_name","wanted_notice/wanted2:journal_title"));
        fields.Add(new("Item","item_scav_journal_flavor","wanted_notice/wanted2:journal_text"));
        for(int n=1;n<=3;n++) fields.Add(new("Mechanic","note_butcher_cleaver_body_"+n,"wanted_notice/wanted2:note_"+n));
        fields.Add(new("Dialogue","dialog_minor_nuclear_offer","customer/radioactiveWasteCustomer:offer"));
        foreach (int n in new[] { 1,3,5 }) fields.Add(new("Dialogue","dialog_minor_nuclear_choice_"+n,"customer/radioactiveWasteCustomer:choice_"+n));
        fields.Add(new("Dialogue","dialog_info_shady_done","customer/shadyCustomerInformation:done"));
        fields.Add(new("Mechanic","mech_intel_slip_name","customer/shadyCustomerInformation:slip_name"));
        fields.Add(new("Mechanic","mech_intel_slip_body_today","customer/shadyCustomerInformation:slip_today"));
        fields.Add(new("Mechanic","mech_intel_slip_body_days","customer/shadyCustomerInformation:slip_days"));
        fields.Add(new("ClientName","name_shady_customer","customer/shadyCustomerInformation:name"));
        for (int line=1;line<=3;line++)
            for (int variant=1;variant<=(line==1?3:4);variant++)
                fields.Add(new("Dialogue","dialog_info_shady_line"+line+"_"+variant,"customer/shadyCustomerInformation:intro_"+line+"_"+variant));
        foreach (var topic in new[] { "harvest","bad_harvest","med","storeroom","mining","water_breakdown","ice_miner" })
            foreach (var field in InformantLines(topic))
                fields.Add(new("Dialogue","dialog_info_" + topic + "_" + field,"customer/shadyCustomerInformation:" + topic + "_" + field));
    }
    private static IEnumerable<string> InformantLines(string topic)
    {
        switch (topic)
        {
            case "harvest": return "intro_1 intro_2 intro_3 mid_1 mid_2 mid_3 outcome_1 outcome_2 outcome_3 conclusion_1 conclusion_2 conclusion_3 listen".Split(' ');
            case "bad_harvest": return "1 listen mid last".Split(' ');
            case "med": return "intro_1 intro_2 intro_3 mid_1 mid_2 mid_3 conclusion_1 conclusion_2 conclusion_3 scoop".Split(' ');
            case "storeroom": return "intro_1 intro_2 intro_3 intro_4 mid_1 mid_2 mid_3 mid_4 outcome_1 outcome_2 outcome_3 outcome_4 conclusion_1 conclusion_2 conclusion_3 conclusion_4 tomorrow".Split(' ');
            case "mining": return "intro_1 intro_2 intro_3 mid_1 mid_2 mid_3 mid_4 outcome_1 outcome_2 outcome_3 outcome_4 conclusion_1 conclusion_2 conclusion_3 conclusion_4 timer".Split(' ');
            case "water_breakdown": return "listen 1 2 3 last".Split(' ');
            case "ice_miner": return "1 2 3 4 last".Split(' ');
            default: return System.Array.Empty<string>();
        }
    }
}
