using System.Collections.Generic;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static partial class NativeItemTextFields
{
    private static void AddSecurityFields(List<Binding> fields)
    {
        fields.Add(new("UI","ui_nego_tag_no_contraband","category/contraband:refusal"));
        foreach (string grade in new[]{"pharma_grade","near_pharma","street_standard","cut_product","junk_grade","starch_grade"})
            fields.Add(new("Dialogue","dialog_expose_chemical_"+grade,"dialogue/chemical_label_exposed:"+grade));
        fields.Add(new("Dialogue","dialog_expose_label_generic","dialogue/chemical_label_exposed:generic"));
        fields.Add(new("NetworkUpgrade","network_SEC_GRACE_title","network_upgrade/security_grace:title"));
        foreach (string key in new[] { "cleared_1","cleared_2","warning_1","warning_2","warning_3","seizure_1","seizure_2","seizure_3","seizure_stolen_1",
            "arrest_1","arrest_2","grace_1","grace_2","grace_3","fine_contraband","fine_amount","fine_no_money_player","fine_arrest","fine_seized","fine_pay_now","fine_pay_player","fine_thanks" })
            fields.Add(new("Dialogue","dialog_sec_inspect_"+key,"customer/securityInspector:"+key));
        fields.Add(new("Mechanic", "sec_data_crime_manslaughter", "crime/manslaughter:name"));
        fields.Add(new("Dialogue","sec_shoot_ellipsis","customer/securityInspector:pause"));
        foreach (var (native, field) in new[] { ("got_call","arrival"), ("check_aug","check"), ("ellipsis","pause"),
            ("good_0","aug_identified"), ("good_1","aug_reward"), ("good_2","aug_departure"), ("bad_0","no_aug"),
            ("bad_1","innocent"), ("arrest","arrest"), ("arrest2","sentence"), ("arrest3","departure"),
            ("wanted_1","recognition"), ("wanted_2","warning"), ("wanted_3","bounty") })
            fields.Add(new("Dialogue", "sec_shoot_" + native, "dialogue/security/shooting:" + field));
        foreach (string kind in new[] {"showcase","routine"})
            for (int n=1; n<=2; n++) fields.Add(new("Dialogue","dialog_inspection_"+kind+"_"+n,"customer/securityInspector:"+kind+"_"+n));
        foreach (string key in new[] {"title","seized_line","separator","and_more","confiscated_one","confiscated_many"})
            fields.Add(new("Mechanic","mech_inspection_slip_"+key,"item/sec_slip:"+key));
        fields.Add(new("Mechanic","mech_report_fine","item/sec_slip:fine"));
        fields.Add(new("Mechanic","mech_report_rep_decreased","item/sec_slip:reputation"));
        foreach (string key in new[] {"locked","locked_final","locked_last"})
            fields.Add(new("UI","ui_appraisal_items_"+key,"interface/appraisal:"+key));
        foreach (string key in new[] {"always_accepted","accepts","refuses","walks_out","deal_maker_bonus"})
            fields.Add(new("Mechanic","mech_bargain_"+key,"interface/bargaining:"+key));
        foreach (var (key,field) in new[] {("base_requirements","mandatory"),("bonus_requirements","bonus"),("market_price","market_price"),
            ("best_premium","premium"),("service_parts","parts")})
            fields.Add(new("UI","ui_nego_gun_"+key,"interface/equipment_order:"+field));
        fields.Add(new("UI","ui_nego_market","interface/equipment_order:market"));
        fields.Add(new("Mechanic","mech_container_tooltip","item/scratcher:open"));
        fields.Add(new("Mechanic","mech_tooltip_food_stamp","item/food_stamp:redeem_hint"));
        fields.Add(new("Mechanic","mech_power_self_recharge","item/energy_credit_breeder:recovery"));
        foreach (var item in new[]{"vending_machine","vending_fountain"})
        {
            string target="item/"+item+":";
            fields.Add(new("Mechanic","mech_vending_tooltip_markup",target+"markup"));
            fields.Add(new("Mechanic","mech_fridge_tooltip_upgrade_header",target+"upgrades"));
            fields.Add(new("Mechanic","mech_vending_tooltip_upgrade_attractiveness_count",target+"appeal_upgrades"));
            fields.Add(new("Mechanic",item=="vending_machine"?"mech_vending_tooltip_upgrade_power":"mech_fountain_tooltip_upgrade_power",target+"upgrade_power"));
        }
        fields.Add(new("Mechanic","mech_vending_tooltip_popular","item/vending_machine:popular"));
        fields.Add(new("Mechanic","mech_fridge_tooltip_upgrade_storage","item/vending_machine:capacity_upgrades"));
        foreach (var maker in new[]{"ashvins","blueshield","carmicheal","davre","eminence","frontier","meridian","mnsl","pastel","republic","republic_navy","solana","spacer","alison","harvey_bee","vision","georgio"})
            fields.Add(new("ClientName",maker=="georgio" ? "name_georgio" : "corpo_name_"+maker,"manufacturer/"+maker+":name"));
    }
}
