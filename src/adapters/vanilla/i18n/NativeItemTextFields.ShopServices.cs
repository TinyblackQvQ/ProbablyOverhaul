using System.Collections.Generic;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static partial class NativeItemTextFields
{
    private static void AddShopServicesFields(List<Binding> fields)
    {
        fields.Add(new("Mechanic", "mech_end_buyout_mortgage_reason", "ending/buyout_mortgage:reason"));
        fields.Add(new("Mechanic", "mech_end_repo_reason", "ending/repo:reason"));
        foreach (var (id, greeting, prompt) in new[] {
            ("brewer", "red_imp_rep2", "red_imp_rep3"), ("chemist", "ashish_regular1", "ashish_regular2"),
            ("miner", "caulson_regular1", "caulson_regular2"), ("pharma", "dale_regular1", "dale_regular3") })
        {
            fields.Add(new("PhoneDialogue", greeting, "phone_contact/" + id + ":greeting"));
            fields.Add(new("PhoneDialogue", prompt, "phone_contact/" + id + ":prompt"));
        }
        fields.Add(new("PhoneDialogue", "dale_regular2", "phone_contact/pharma:greeting2"));
        foreach (string upgrade in new[] { "endorsement1", "endorsement2", "endorsement3", "renovation1", "renovation2", "renovation3",
            "dossier_upgrade", "trashcan_upgrade", "showcase_i", "showcase_ii" })
            fields.Add(new("NetworkUpgrade", "network_" + upgrade.ToUpperInvariant() + "_title", "network_upgrade/" + upgrade + ":title"));

        foreach (var (id, native) in new[] { ("buyer_referral","buy_referal"),("seller_referral","sell_referal"),
            ("criminal_network","criminel_network"),("inspection_informant","inspection_informant"),("wild_fixer","wild_fixer"),
            ("wild_fixer2","wild_fixer2"),("wild_fixer3","wild_fixer3") })
            fields.Add(new("NetworkUpgrade", "network_" + native.ToUpperInvariant() + "_title", "network_upgrade/" + id + ":title"));
        foreach (var (id, native) in new[] { ("security_informant","inspection"),("buyer_referral","buy_referal"),
            ("seller_referral","sell_referal"),("criminal_network","criminel_network"),("wild_fixer","wild_fixer"),
            ("cartel_protection","cartel"),("butcher_hunt","butcher_hunting"),("debris_removal","debris_removal") })
            fields.Add(new("Mechanic", "service_" + native, "store_service/" + id + ":name"));
        void Service(string key, string field, string native) => fields.Add(new("Mechanic", native, "store_service/" + key + ":" + field));
        Service("cartel_protection", "protected", "mech_nightlog_cartel_protection");
        Service("insurance", "grace", "mech_nightlog_burglary_grace");
        Service("insurance", "stopped", "mech_nightlog_burglary_alarm_stopped");
        Service("insurance", "alarm_failed", "mech_nightlog_burglary_alarm_failed");
        Service("security_informant", "two_days", "mech_nightlog_inspection_2days");
        Service("security_informant", "tomorrow", "mech_nightlog_inspection_tomorrow");
        Service("security_informant", "imminent", "mech_nightlog_inspection_imminent");
        Service("wild_fixer", "used", "mech_nightlog_fixer_used");
        Service("butcher_hunt", "completed", "mech_nightlog_butcher_hunted");
        Service("janitorial", "graffiti_cleaned", "mech_nightlog_vandalism_cleaned");
        Service("janitorial", "graffiti", "mech_nightlog_store_vandalized");
        foreach (string faction in new[] { "lower_level", "upper_level", "revolution", "security", "cartel", "generic" })
            Service("janitorial", faction, "mech_nightlog_vandalized_" + faction.Replace("_level", ""));
        Service("debris_removal", "progress", "mech_machinery_progress"); Service("debris_removal", "fixed", "mech_debris_tooltip_fixed");
        Service("debris_removal", "crew", "mech_nightlog_debris_crew_progress"); Service("debris_removal", "rest", "mech_nightlog_debris_rest_progress");
        Service("debris_removal", "cleared", "mech_nightlog_debris_cleared");
        foreach (var (pile, type) in new[] { ("debris_pile1", "rest"), ("debris_pile3", "service") })
        {
            fields.Add(new("Item", "item_debris_pile_name", "item/" + pile + ":name"));
            fields.Add(new("Item", "item_debris_pile_" + type + "_desc", "item/" + pile + ":description"));
        }
        fields.Add(new("Mechanic", "mech_alarm_theft_prevention_rate", "item/security_alarm:chance"));
        fields.Add(new("Mechanic", "mech_nightlog_alarm_no_power", "item/security_alarm:no_power"));
        void Visitor(string id, string name, params (string Key, int Count)[] parts)
        {
            string prefix = "customer/" + id + ":";
            fields.Add(new("ClientName", name, prefix + "name"));
            for (int i = 0; i < parts.Length; i++)
                for (int n = 1; n <= parts[i].Count; n++)
                    fields.Add(new("Dialogue", parts[i].Key + (parts[i].Count == 1 ? "" : n.ToString()), prefix + "line_" + (i + 1) + "_" + n));
        }
        Visitor("criminalBuyerThief", "name_shopping_thief", ("dialog_criminal_thief_1", 1), ("dialog_criminal_thief_2", 1), ("dialog_criminal_thief_3", 1));
        Visitor("criminalBuyerMerc", "name_shopping_mercenary", ("dialog_criminal_merc_1", 1), ("dialog_criminal_merc_2", 1), ("dialog_criminal_merc_3", 1));
        Visitor("iceMiner", "name_ice_miner", ("dialog_ice_miner_greeting_", 5), ("dialog_ice_miner_offer_", 5));
        Visitor("foreman", "name_foreman", ("dialog_foreman_greeting_", 5), ("dialog_foreman_deal_", 4));
        Visitor("scavengerHousehold", "name_scavenger", ("dialog_scav_household_greeting_", 5), ("dialog_scav_household_offer_", 5));
        Visitor("panicBuyer", "name_spacer", ("dialog_panic_buyer_greeting_", 5), ("dialog_panic_buyer_offer_", 5));
        Visitor("corporateBuyer", "name_corporate_representative", ("dialog_corporate_buyer_1", 1), ("dialog_corporate_buyer_offer_", 2));
        Visitor("generic_water_buyer", "name_lower_level_citizen", ("dialog_generic_water_buyer_1", 1), ("dialog_generic_water_buyer_2", 1));
        Visitor("foodBuyer", "name_food_buyer", ("dialog_food_buyer_greeting_", 5), ("dialog_food_buyer_offer_", 5));
        Visitor("pharmacist", "name_pharmacist", ("dialog_pharmacist_greeting_", 5));
        Visitor("farmerSeedBuyer", "name_farmer", ("dialog_farmer_seed_", 4));
        Visitor("lynching_citizen", "name_angry_citizen", ("dialog_lynching_greeting_", 3), ("dialog_lynching_deal_", 3));
        Visitor("lowerLevelCitizenPowerBuying", "name_lower_level_citizen", ("dialog_power_ll_greeting_", 5), ("dialog_power_ll_deal_", 3));
        Visitor("lowerLevelCitizenMaintenanceBuying", "name_lower_level_citizen", ("dialog_power_maint_greeting_", 2), ("dialog_power_maint_deal_", 3));
        Visitor("upperLevelCitizenPowerBuying", "name_upper_level_resident", ("dialog_power_ul_greeting_", 3), ("dialog_power_ul_deal_", 2));
        Visitor("panickedShopkeeperWeaponBuyer", "name_panicked_shopkeeper", ("dialog_panicked_shop_intro", 1), ("dialog_panicked_shop_greeting_", 3), ("dialog_panicked_shop_deal_", 3));
        Visitor("clinicVolunteer", "name_clinic_volunteer", ("dialog_clinic_volunteer_1", 1), ("dialog_clinic_volunteer_2", 1), ("dialog_clinic_volunteer_3", 1));
        Visitor("cluelessTouristBuyer", "name_tourist", ("dialog_tourist_greet_", 6), ("dialog_tourist_deal_", 6));
        Visitor("touristWeaponSouvenirBuyer", "name_station_tourist", ("dialog_tourist_weapon_greet_", 3), ("dialog_tourist_weapon_deal_", 5));
        Visitor("touristJunkSouvenirBuyer", "name_station_tourist", ("dialog_tourist_junk_greet_", 4), ("dialog_tourist_junk_deal_", 4), ("dialog_tourist_junk_variety", 1));
        Visitor("desperateAddict", "name_desperate_addict", ("dialog_desperate_addict_greeting_", 3), ("dialog_desperate_addict_request_", 3), ("dialog_desperate_addict_budget_", 3));
        fields.Add(new("Mechanic", "event_mortgage_payment", "interface/calendar:mortgage"));
        fields.Add(new("Mechanic", "event_cartel_visit", "interface/calendar:cartel"));
        fields.Add(new("Mechanic", "mech_rent_loan_shark", "interface/calendar:installment"));
        fields.Add(new("Mechanic", "mech_commissary_token", "interface/calendar:tokens"));
        fields.Add(new("Mechanic", "mech_contact_ready", "interface/phone_book:ready"));
        fields.Add(new("Mechanic", "mech_contact_cooldown_1", "interface/phone_book:tomorrow"));
        fields.Add(new("Mechanic", "mech_contact_cooldown_n", "interface/phone_book:cooldown"));
        void Loan(string field, string native) => fields.Add(new("Dialogue", native, "customer/loan_shark:" + field));
        fields.Add(new("ClientName", "name_loan_shark", "customer/loan_shark:name"));
        fields.Add(new("Mechanic", "mech_nightlog_burglary_insured", "store_service/insurance:insured_loss"));
        for (int i = 1; i <= 10; i++) Loan("intro_" + i, "dialog_loan_shark_intro_" + i);
        for (int i = 1; i <= 8; i++) Loan("offer_" + i, "dialog_loan_shark2_intro_" + i + (i == 7 ? "_rate" : i == 8 ? "_weeks" : ""));
        Loan("offer_choice", "dialog_loan_shark2_last_line");
        Loan("agree", "dialog_loan_shark2_player_agree"); Loan("decline", "dialog_loan_shark2_player_decline"); Loan("later", "dialog_loan_shark2_player_soon");
        Loan("pay", "dialog_loan_shark_collect_player_pay"); Loan("no_pay", "dialog_loan_shark_collect_player_no");
        foreach (var (field, key, count) in new[] { ("yes","2_yes",4),("no","2_no",2),("soon","2_soon",1),
            ("collect_","_collect",2),("regular","_collect_reg",3),("last","_collect_last",5),
            ("repo","_collect_repo",4),("loss","_collect_gameover",5) })
            for (int i = 1; i <= count; i++) Loan(field + i, "dialog_loan_shark" + key + "_" + i);
        string[] names = { "james_bailey", "the_butcher", "arthur_lafleur", "odin", "lou", "li_bei_wen", "juan", "john_smith", "leroy" };
        for (int i = 0; i < names.Length; i++)
            fields.Add(new("ClientName", "name_" + names[i], "wanted_notice/wanted" + (i + 1) + ":name"));
        foreach (string faction in new[] { "lower_level", "upper_level", "security", "black_market", "revolution", "cartel" })
            fields.Add(new("ClientName", "faction_name_" + faction, "faction/" + faction + ":name"));

        fields.AddRange(new Binding[]
        {
            new("ClientName", "name_joe_assistant", "phone_contact/wild:name"),
            new("PhoneDialogue", "wild1", "phone_contact/wild:greeting"),
            new("PhoneDialogue", "wild2", "phone_contact/wild:prompt"),
            new("PhoneDialogue", "browse_wild_service", "phone_contact/wild:browse"),
            new("PhoneDialogue", "end_call", "phone_contact/wild:end_call"),
            new("PhoneDialogue", "wild3", "phone_contact/wild:services"),
            new("PhoneDialogue", "goodbye", "phone_contact/wild:goodbye"),
            new("UI", "ui_transit_dumping_ground", "outside_destination/dumping_ground:title"),
            new("UI", "commissary_title", "outside_destination/commissary:title"),
            new("ClientName", "name_dr._jackson", "outside_destination/dr_jackson:title"),
            new("UI", "afterhour_scavenge_action", "outside_destination/dumping_ground:action"),
            new("Mechanic", "afterhour_attempts_wounded", "outside_destination/dumping_ground:wounded"),
            new("Mechanic", "afterhour_attempts_remaining", "outside_destination/dumping_ground:remaining"),
            new("Mechanic", "afterhour_minor_wound_chance", "outside_destination/dumping_ground:minor_chance"),
            new("Mechanic", "afterhour_major_wound_chance", "outside_destination/dumping_ground:major_chance"),
            new("Mechanic", "health_wound_minor_received", "outside_destination/dumping_ground:minor_wound"),
            new("Mechanic", "health_wound_major_received", "outside_destination/dumping_ground:major_wound"),
            new("Mechanic", "mech_scav_luck_saved", "outside_destination/dumping_ground:luck_saved"),
            new("Mechanic", "mech_scav_success", "outside_destination/dumping_ground:success"),
            new("Mechanic", "mech_scav_bad_luck_empty", "outside_destination/dumping_ground:empty"),
            new("Mechanic", "service_power", "store_service/power:name"),
            new("Mechanic", "service_current_converter", "store_service/current_converter:name"),
            new("Mechanic", "service_janitorial", "store_service/janitorial:name"),
            new("Mechanic", "service_insurance", "store_service/insurance:name"),
            new("Mechanic", "mech_nightlog_power_on", "store_service/power:on"),
            new("Mechanic", "mech_nightlog_power_off", "store_service/power:off"),
            new("Mechanic", "mech_nightlog_storefront_clean", "store_service/janitorial:cleaned"),
            new("Mechanic", "mech_nightlog_storefront_not_cleaned", "store_service/janitorial:neglected"),
            new("Mechanic", "mech_nightlog_garbage_clean", "store_service/janitorial:tidy"),
            new("Mechanic", "mech_nightlog_garbage_some", "store_service/janitorial:some_waste"),
            new("Mechanic", "mech_nightlog_garbage_lot", "store_service/janitorial:much_waste"),
            new("Mechanic", "mech_nightlog_garbage_extreme", "store_service/janitorial:extreme_waste"),
            new("Mechanic", "mech_nightlog_insurance_paid", "store_service/insurance:paid"),
            new("Mechanic", "mech_nightlog_insurance_unpaid", "store_service/insurance:unpaid"),
            new("Mechanic", "mech_nightlog_burglary_no_alarm", "store_service/insurance:burglary")
        });
    }
}
