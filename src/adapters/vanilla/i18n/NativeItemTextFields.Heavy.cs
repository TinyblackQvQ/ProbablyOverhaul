using System.Collections.Generic;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static partial class NativeItemTextFields
{
    static partial void AddHeavyFields(List<Binding> fields)
    {
        foreach (var (supplier, name) in new[] { ("ll_gun_seller", "name_lower_level_citizen"), ("merc_gun_seller", "name_mercenary"), ("ul_gun_seller", "name_upper_level_citizen") })
        {
            fields.Add(new("ClientName", name, "customer/" + supplier + ":name"));
            for (int i = 1; i <= 6; i++)
                fields.Add(new("Dialogue", "dialog_gun_sell_" + i, "customer/" + supplier + ":greeting_" + i));
        }
        fields.Add(new("Item", "item_sign_generic_desc", "item/sign_firearm:description", "FIREARM"));
        fields.Add(new("Item", "item_sign_generic_desc", "item/sign_firearm_heavy:description", "FIREARM"));
        fields.AddRange(new Binding[]
        {
            new("Mechanic", "mech_reactor_tooltip_integrity", "item/makeshift_reactor:integrity"),
            new("Mechanic", "mech_reactor_tooltip_decay", "item/makeshift_reactor:decay"),
            new("Mechanic", "mech_reactor_tooltip_upgrades", "item/makeshift_reactor:upgrades"),
            new("Mechanic", "mech_reactor_tooltip_charge", "item/makeshift_reactor:charge"),
            new("Mechanic", "mech_nightlog_reactor_no_power", "item/makeshift_reactor:no_power"),
            new("Mechanic", "mech_nightlog_reactor_critical", "item/makeshift_reactor:critical"),
            new("Mechanic", "mech_toolbox_label_slot", "item/toolbox:slot"),
            new("Mechanic", "mech_toolbox_label_locked", "item/toolbox:locked"),
            new("Mechanic", "mech_toolbox_tooltip_slots", "item/toolbox:slots"),
            new("Mechanic", "mech_toolbox_tooltip_upgrade", "item/toolbox:upgrade"),
            new("Mechanic", "mech_hopper_btn_transfer_now", "item/intake_hopper:transfer"),
            new("Mechanic", "mech_hopper_btn_unlink", "item/intake_hopper:unlink"),
            new("Mechanic", "mech_hopper_toggle_on_add", "item/intake_hopper:on_add"),
            new("Mechanic", "mech_hopper_toggle_on_move", "item/intake_hopper:on_move"),
            new("Mechanic", "mech_hopper_run_order", "item/intake_hopper:order"),
            new("Mechanic", "mech_hopper_keep", "item/intake_hopper:keep"),
            new("Mechanic", "mech_hopper_filter_all", "item/intake_hopper:all"),
            new("Mechanic", "mech_hopper_filter_allow", "item/intake_hopper:allow"),
            new("Mechanic", "mech_hopper_filter_block", "item/intake_hopper:block"),
            new("Mechanic", "mech_hopper_label_color", "item/intake_hopper:color"),
            new("Mechanic", "mech_hopper_linked_to", "item/intake_hopper:linked"),
            new("Mechanic", "mech_hopper_unlinked", "item/intake_hopper:unlinked"),
            new("Mechanic", "mech_hopper_label_filter", "item/intake_hopper:filter"),
            new("Mechanic", "mech_auto_butcher_btn_copy", "item/intake_hopper:copy"),
            new("Mechanic", "mech_auto_butcher_btn_paste", "item/intake_hopper:paste"),
            new("Mechanic", "mech_hopper_btn_add_items", "item/intake_hopper:add"),
            new("Mechanic", "mech_hopper_window_before_machines", "item/intake_hopper:before"),
            new("Mechanic", "mech_hopper_window_after_machines", "item/intake_hopper:after_machines"),
            new("Mechanic", "mech_hopper_window_after_everything", "item/intake_hopper:after_all"),
            new("PerkTable", "perk_makeshift_reactor_name", "perk/makeshift_reactor:title"),
            new("PerkTable", "perk_makeshift_reactor_desc", "perk/makeshift_reactor:description"),
            new("PerkTable", "perk_handy_name", "perk/handy:title"),
            new("PerkTable", "perk_handy_desc", "perk/handy:description"),
            new("Mechanic", "mech_end_reactor_reason", "ending/reactor:reason"),
            new("Item", "item_makeshift_reactor_desc", "item/makeshift_reactor:description", null, 25, 60, 30, 5)
        });
    }
}
