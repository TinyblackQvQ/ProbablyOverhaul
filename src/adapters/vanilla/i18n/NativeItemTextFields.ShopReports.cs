using System.Collections.Generic;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static partial class NativeItemTextFields
{
    private static void AddShopReportFields(List<Binding> fields)
    {
        void Mechanic(string key, string target) => fields.Add(new("Mechanic", key, target));
        Mechanic("health_wound_stabilized", "night_report/wounds:stabilized");
        Mechanic("health_wound_healed", "night_report/wounds:healed");
        Mechanic("health_wound_mobility_regained", "night_report/wounds:mobility_regained");
        Mechanic("health_wound_minor_healing", "night_report/wounds:healing");
        Mechanic("health_wound_major_lost_mobility", "night_report/wounds:mobility_lost");
        Mechanic("health_wound_major_worsened", "night_report/wounds:major_worsening");
        Mechanic("health_wound_minor_worsened", "night_report/wounds:minor_worsening");
        Mechanic("mech_nightlog_agoraphobia_ready", "night_report/outing:ready");
        fields.Add(new("PerkTable","perk_agoraphobia_rest_desc","perk/agoraphobia:description"));
        Mechanic("mech_nightlog_afterhour_debuff", "night_report/outing:attendance_penalty");
        foreach (var (id,native) in new[] { ("death","dead"), ("revolution","rev"), ("security","sec") })
        {
            Mechanic("event_serpico_" + native + "_news", "market_event/serpico_" + id + ":title");
            Mechanic("event_serpico_" + native + "_desc", "market_event/serpico_" + id + ":description");
        }
        Mechanic("mech_notify_serpico_food_enough", "outside_destination/dumping_ground:food_enough");
        Mechanic("mech_nightlog_serpico_food", "outside_destination/dumping_ground:food_delivered");
        Mechanic("mech_nightlog_serpico_food_extra_day", "outside_destination/dumping_ground:food_extra_night");
        Mechanic("event_normal_nutrifruit_harvest_display","market_event/nutrifruitHarvest:title");
        Mechanic("event_normal_nutrifruit_harvest_news","market_event/nutrifruitHarvest:news_title");
        Mechanic("event_normal_nutrifruit_harvest_desc","market_event/nutrifruitHarvest:description");
        Mechanic("event_normal_nutrifruit_harvest_desc","market_event/nutrifruitHarvest:news_body");
        foreach (string topic in new[] { "basic_trading","food","wholesale","events","barter","contraband","inspection","display_case",
            "visual_inspection","afterhours","stolen","upgrades","commissary","labels","stamp","shotgun" })
            foreach (string field in new[] { "title","body" })
                fields.Add(new("UI","intel_mentor_note_" + topic + "_" + field,"mentor_note/" + topic + ":" + field));
        fields.Add(new("UI","intel_mentor_signature","mentor_note/signature:text"));
        Mechanic("mech_nightlog_promo_offer","night_report/exchange:promotions");
        AddOccasionalVisitorFields(fields);
        foreach (string kind in new[] { "alcohol", "nicotine", "narcotic" })
        {
            Mechanic("health_addiction_overcome_" + kind, "night_report/" + kind + ":recovery");
            Mechanic("health_addiction_withdrawal_" + kind, "night_report/" + kind + ":withdrawal");
        }
        foreach (string stage in new[] { "mild", "moderate", "severe", "critical",
            "collapse_light", "collapse_advanced", "collapse_final", "collapse_lethal" })
            Mechanic("health_sentinel_" + stage, "night_report/sentinel:" + stage);

        foreach (string supplier in new[] { "brewer", "chemist", "pharma", "miner" })
        {
            string native = supplier.ToUpperInvariant();
            fields.Add(new("NetworkUpgrade", "network_" + native + "_title", "network_upgrade/" + supplier + ":title"));
            fields.Add(new("NetworkUpgrade", "network_" + native + "_SHAREHOLDER_title", "network_upgrade/" + supplier + "_shareholder:title"));
            Mechanic("mech_nightlog_dividend", "network_upgrade/" + supplier + "_shareholder:dividend_report");
        }
        fields.Add(new("NetworkUpgrade", "network_JACKSON_SPECIAL_STOCK_title", "network_upgrade/jackson_special_stock:title"));
        foreach (var (id, native) in new[] { ("fresh_dump", "fresh_dump"), ("georgio_assistance", "georgio"),
            ("jackson_closed", "jackson_closed"), ("special_stock", "special_stock"), ("jackson_discount", "discount"),
            ("commissary_burglary", "burglary"), ("fresh_restock", "fresh_restock") })
        {
            Mechanic("mech_afterhour_event_" + native + "_title", "outing_event/" + id + ":title");
            if (id is "fresh_dump" or "georgio_assistance" or "jackson_closed" or "commissary_burglary")
                Mechanic("mech_afterhour_event_" + native + "_desc","outing_event/" + id + ":description");
        }
        Mechanic("mech_afterhour_event_today_only", "window/transit:today");
        Mechanic("mech_afterhour_event_days_left", "window/transit:days_left");
        foreach (var (native,target) in new[] { ("junk_less","fresh_dump:junk_chance"), ("injury_more","fresh_dump:injury_chance"),
            ("no_injuries","georgio_assistance:injury_immunity"), ("extra_attempts","georgio_assistance:scav_attempts"),
            ("rare_stock","special_stock:rare_stock"), ("prices_higher","special_stock:inventor_sell_price"),
            ("prices_lower","jackson_discount:inventor_sell_price"), ("reduced_stock","commissary_burglary:reduced_stock"),
            ("restock_percent","fresh_restock:commissary_restock_percent_of_max") })
            Mechanic("mech_afterhour_effect_" + native,"outing_event/" + target);
    }
}
