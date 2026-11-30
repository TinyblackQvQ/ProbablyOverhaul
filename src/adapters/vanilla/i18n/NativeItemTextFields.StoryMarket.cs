using System.Collections.Generic;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static partial class NativeItemTextFields
{
    private static void AddStoryMarketFields(List<Binding> fields)
    {
        void Text(string id, string field, string key) => fields.Add(new("Dialogue", key, "customer/" + id + ":" + field));
        void Name(string id, string key) => fields.Add(new("ClientName", "name_" + key, "customer/" + id + ":name"));
        void Fixed(string id, string name, string prefix, int n)
        {
            Name(id, name);
            for (int i = 1; i <= n; i++) Text(id, "line_" + i, "dialog_" + prefix + "_" + i);
        }
        fields.Add(new("UI","ui_exchange_perm","item/exchange_directive:regular"));
        fields.Add(new("UI","ui_exchange_promo","item/exchange_directive:weekly"));
        Fixed("janitorUEIntroduction", "sawyer", "janitor_ue", 11);
        Fixed("normalFoodBarter", "poor_scav", "barter_food_normal", 3);
        fields.Add(new("Mechanic","mech_condition_expired","item/large_purple_injector:expired"));
        fields.Add(new("Mechanic","mech_condition_genuine","item/large_purple_injector:genuine"));
        Fixed("addictGeneralBarter", "scav_addict", "barter_addict_gen", 4);
        Text("normalFoodBarter", "request", "dialog_barter_for");
        Text("addictGeneralBarter", "request", "dialog_barter_for");
        Text("normalFoodBarter", "accepted", "dialog_barter_food_normal_accept");
        Text("addictGeneralBarter", "accepted", "dialog_barter_addict_blood_yes");
        foreach (string field in new[] { "no_dust_1", "no_dust_2", "no_dust_3", "short_1", "short_2", "short_3", "met", "exceeded" })
            Text("cartelHandlerWeekly", field, "dialog_cartel_weekly_" + field);
        foreach (string field in new[] { "intro", "pause", "scam_1", "scam_2", "scam_3", "low_1", "low_2", "high_1", "high_2", "good" })
            Text("cartelHandlerWeekly", field is "intro" or "pause" ? "purity_" + field : field, "dialog_cartel_purity_" + field);
        for (int i = 1; i <= 5; i++) Text("cartelHandlerWeekly", i <= 3 ? "next_" + i : i == 4 ? "pay" : "bye", "dialog_cartel_next_week_" + i);
        for (int i = 1; i <= 6; i++) Text("cartelHandlerWeekly", "released_" + i, "dialog_cartel_exit_ok_" + i);
        for (int stage = 1; stage <= 4; stage++)
            for (int i = 1; i <= 3; i++) Text("cartelHandlerWeekly", "exit_stage_" + stage + "_" + i, "dialog_cartel_exit" + stage + "_" + i);
        for (int i = 1; i <= 3; i++)
        {
            Text("cartelHandlerCheckin", "unreliable_" + i, "dialog_cartel_checkin_unreliable_" + i);
            if (i <= 2) Text("cartelHandlerCheckin", "reliable_" + i, "dialog_cartel_checkin_reliable_" + i);
        }
        foreach (string type in new[] { "Food", "Material", "Med", "Household" })
        {
            string scav = "scavGeneric" + type + "Seller";
            Name(scav, "scavenger");
            for (int i = 1; i <= 10; i++)
            {
                Text(scav, "line_1_" + i, "dialog_scav_greet_" + i);
                Text(scav, "line_2_" + i, "dialog_scav_offer_" + i);
            }
            Fixed("thiefGeneric" + type + "Seller", "thief", "thief", 2);
        }
        Fixed("merchant", "merchant", "merchant", 6);
        Fixed("shadyMerchant", "shady_merchant", "shady_merchant", 5);
        Fixed("spacerFood", "spacer", "spacer_food", 2);
        Fixed("foodBankBuyer", "food_bank_supplier", "food_bank", 4);
        Fixed("junker", "junker", "junker", 3);
        Fixed("waterSeller", "water_trader", "water_seller", 2);
        Fixed("scavBlood", "pale_scav", "scav_blood", 3);
        foreach (string id in new[] { "scavCrate", "scavInspectable" })
        {
            Name(id, "scavenger");
            for (int i = 1; i <= 5; i++)
            {
                Text(id, "line_1_" + i, "dialog_scav_greet_" + i);
                Text(id, "line_2_" + i, "dialog_scav_offer_" + i);
            }
        }
        Name("brokeUpperLevel", "upper_level_citizen");
        for (int i = 1; i <= 2; i++)
        {
            Text("brokeUpperLevel", "line_1_" + i, "dialog_broke_upper_greet_" + i);
            Text("brokeUpperLevel", "line_2_" + i, "dialog_broke_upper_deal_" + i);
        }
        Fixed("spacerMedical", "injured_spacer", "injured_spacer", 2);
        Fixed("sickChildCaretaker", "sick_child_caretaker", "sick_child", 2);
        Fixed("lowLevelDoctor", "low_level_doctor", "low_doctor", 4);
        Text("lowLevelDoctor", "line_5", "dialog_low_doctor_no_scanner");
        Text("lowLevelDoctor", "line_5_scanner", "dialog_low_doctor_scanner");
        Fixed("clinicNurse", "mid_level_nurse", "clinic_nurse", 2);
        Text("clinicNurse", "line_3", "dialog_clinic_nurse_no_scanner");
        Text("clinicNurse", "line_3_scanner", "dialog_clinic_nurse_scanner");
        Fixed("hospitalAdmin", "upper_hospital_supplier", "hospital_admin", 4);
        foreach (var (id, name, prefix) in new[] {
            ("scavenger", "scavenger", "scavenger"), ("selfDefenseEnthusiast", "self_defense_enthusiast", "selfdefense"),
            ("privateSecurityContractor", "private_security_contractor", "privatesec"), ("wornOutSpacer", "worn_out_spacer", "worn_spacer"),
            ("upperLevelHedonist", "upper_level_hedonist", "upper_hedonist") })
        {
            Name(id, name);
            var stages = id == "scavenger" ? new[] { "greeting", "mid", "request", "budget" } : new[] { "greeting", "request", "budget" };
            for (int i = 0; i < stages.Length; i++)
                for (int j = 1; j <= 3; j++) Text(id, "line_" + (i + 1) + "_" + j, "dialog_" + prefix + "_" + stages[i] + "_" + j);
        }
        foreach (var (kind, buyer, seller) in new[] {
            ("food", "lower_level_citizen", "lower_levels_trader"), ("medical", "worried_resident", "lower_levels_vendor"),
            ("substance", "shady_addict", "shifty_dealer"), ("material", "scrap_dealer", "lower_levels_trader"),
            ("weapon_armor", "tense_local", "lower_level_weapon_trader") })
        {
            string shortage = kind + "_shortage_client", surplus = kind + "_surplus_client", native = kind == "weapon_armor" ? "weapon" : kind;
            Name(shortage, buyer); Name(surplus, seller);
            for (int i = 1; i <= 2; i++)
            {
                Text(shortage, "line_" + i, "dialog_shortage_" + native + "_sev1_" + i);
                Text(shortage, "line_" + i + "_severe", "dialog_shortage_" + native + "_sev2_" + i);
            }
            Text(surplus, "line_1", "dialog_surplus_" + native + "_normal");
            Text(surplus, "line_1_severe", "dialog_surplus_" + native + "_oversupply");
        }
        fields.Add(new("Mechanic", "mech_condition_second_hand", "item/self_refilling_neuroactive_perfume:second_hand"));
        Fixed("shadyFarmer", "shady_farmer", "shady_farmer", 2);
        Name("street_dealer", "dealer");
        foreach (var (phase, n) in new[] { ("first", 7), ("return", 4) })
            for (int i = 1; i <= n; i++) Text("street_dealer", phase + "_" + i, "dialog_dealer_" + phase + "_" + i);
        Name("janitorUEIntroductionFence", "sawyer");
        for (int i = 1; i <= 9; i++) Text("janitorUEIntroductionFence", "line_" + i, "dialog_janitor_ue_fence_" + i);
        Text("eleanor9", "farewell_0", "dialog_eleanor9_rev_bye");
        for (int i = 1; i <= 3; i++) Text("eleanor9", "farewell_" + i, "dialog_eleanor9_farewell_" + i);
        for (int i = 1; i <= 5; i++) Text("serpicoConclusion", "shot_" + i, "sec_shoot_serpico_" + i);
        for (int i = 1; i <= 3; i++)
        {
            Text("serpicoConclusion", "dispatch_" + i, "dialog_serpico6_arrest_sec_" + i);
            Text("serpicoConclusion", "rev_officer_" + i, "dialog_serpico_end_rev_arrest_sec_" + i);
            if (i <= 2)
            {
                Text("serpicoConclusion", "market_officer_" + i, "dialog_serpico_end_bm_arrest_sec_" + i);
                Text("serpicoConclusion", "rev_client_" + i, "dialog_serpico_end_rev_arrest_client_" + i);
            }
        }
        Text("serpicoConclusion", "market_client_1", "dialog_serpico_end_bm_arrest_client_1");
        foreach (string id in new[] { "georgio3", "georgio4" })
        {
            Text(id, "accepted", "dialog_" + id + "_accept");
            Text(id, "arrest_client", "dialog_" + id + "_arrest_client");
            for (int i = 1; i <= 2; i++)
            {
                Text(id, "complete_" + i, "dialog_" + id + "_done_" + i);
                Text(id, "arrest_officer_" + i, "dialog_" + id + "_arrest_sec_" + i);
            }
        }
        Text("serpicoConclusion", "reward_accepted", "dialog_serpico_end_bm_accept");
        Text("serpicoConclusion", "reward_complete", "dialog_serpico_end_bm_done");
    }
}
