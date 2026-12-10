using System;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class NativeShopSprites
{
    internal static bool TryPortrait(ResourceId id, out string sprite)
    {
        sprite = null;
        if (!id.Id.StartsWith("shop_visitor/", StringComparison.Ordinal)) return false;
        var parts = id.Id.Split('/');
        if (parts.Length != 5 || parts[3] is not ("male" or "female")) return false;
        bool augmented = parts[2] == "augmented";
        if (!augmented && parts[2] != "ordinary") return false;
        string group = parts[1] switch
        {
            "upper" => augmented ? "UL" : "Upper",
            "black_market" => "BM",
            "lower" => augmented ? "LL" : "Lower",
            "scavenger" => "Scav", "farmer" => "Farmer", "chef" => "Chef", "medic" => "Med",
            "engineer" => "Eng", "mercenary" => "Merc", "scientist" => "Sci", _ => null
        };
        if (group == null) return false;
        sprite = augmented ? "aug" + group + (parts[3] == "male" ? "Male" : "Female") + parts[4]
            : parts[3] + group + parts[4];
        return true;
    }

    internal static bool TryResolve(ResourceId id, out string atlas, out string sprite)
    {
        if (id.Source != ResourceId.VanillaSource || id.Kind != "sprite")
        {
            atlas = sprite = null;
            return false;
        }
        (atlas, sprite) = id.Id switch
        {
            "item/pack_condom" => ("Items/items_amenities", "pack_condom"),
            "item/c4" => ("Items/itematlas", "c4"),
            "item/smuggler_bay_mod" => ("Items/items_ship", "smuggler_bay_large"),
            "item/water_tank" => ("Items/items_tool2", "water_tank"),
            "item/moisture_farm" => ("Items/items_tool", "moisture_farm"),
            "item/moisture_farm/collecting" => ("Items/items_tool", "moisture_farm_w"),
            "item/sign_medical" => ("Items/items_sign", "medical_sign"),
            "item/sign_material" => ("Items/items_sign", "material_sign"),
            "item/sign_food" => ("Items/items_sign", "food_sign"),
            "item/sign_water" => ("Items/items_sign", "water_sign"),
            "item/sign_household" => ("Items/items_sign", "household_sign"),
            "item/sign_out_of_stock" => ("Items/items_sign", "out_of_stock_sign"),
            "item/joe_card" => ("Items/items_misc", "card_wild"),
            "item/intel_sec" => ("Items/items_misc", "intel_sec"),
            "item/exchange_directive" => ("Items/items_misc", "exchange_directive"),
            "item/ammo_display" => ("Items/items_mod", "special_mod"),
            "item/barrel" => ("Items/items_mod", "barrel_item"),
            "item/barrel/installed" => ("Items/items_mod", "barrel_view"),
            "item/bipod" => ("Items/items_mod", "bipod_item"),
            "item/bipod/installed" => ("Items/items_mod", "bipod_view"),
            "item/box_cutter" => ("Items/items_weapons_melee", "box_cutter"),
            "item/combat_knife" => ("Items/items_weapons_melee", "combat_knife_2"),
            "item/combat_machete" => ("Items/items_weapons_melee", "combat_machete"),
            "item/compensator" => ("Items/items_mod", "compensator_item"),
            "item/compensator/installed" => ("Items/items_mod", "compensator_view"),
            "item/gl" => ("Items/items_mod", "gl_item"),
            "item/gl/installed" => ("Items/items_mod", "gl_view"),
            "item/double_barrel_shotgun" => ("Items/items_weapons_ranged_antique", "double_barrel"),
            "item/decker_smg" => ("Items/items_weapons_ranged_antique", "handmade_heavy_smg"),
            "item/decker_smg_frame" => ("Items/items_weapons_ranged_antique", "handmade_heavy_smg_frame"),
            "item/stinger_smg" => ("Items/items_weapons_ranged_antique", "handmade_light_smg"),
            "item/stinger_smg_frame" => ("Items/items_weapons_ranged_antique", "handmade_light_smg_frame"),
            "item/scope_variable" => ("Items/items_mod2", "scope_item"),
            "item/scope_compact" => ("Items/items_mod2", "compact_scope_item"),
            "item/sight_ar_reflex" => ("Items/items_mod2", "ar_scope_item"),
            "item/grip_express" => ("Items/items_mod2", "express_grip_item"),
            "item/double_barrel_stock" => ("Items/items_mod2", "double_barrel_stock_item"),
            "item/double_barrel_pistol_grip" => ("Items/items_mod2", "double_barrel_pistol_grip_item"),
            "item/glass_shard_shiv" => ("Items/items_weapons_melee", "glass_shard_shiv"),
            "item/glock_receiver" => ("Items/items_weapons_ranged_energy", "glock_receiver"),
            "item/grip" => ("Items/items_mod", "grip_item"),
            "item/grip/installed" => ("Items/items_mod", "grip_view"),
            "item/grip_gel" => ("Items/items_mod", "special_mod"),
            "item/handmade_pistol" => ("Items/items_weapons_ranged_energy", "handmade_pistol"),
            "item/handmade_pistol_frame" => ("Items/items_weapons_ranged_energy", "handmade_pistol_frame"),
            "item/hatchet" => ("Items/items_weapons_melee", "hatchet"),
            "item/heavy_handmade_pistol" => ("Items/items_weapons_ranged_energy", "heavy_handmade_pistol"),
            "item/heavy_handmade_pistol_frame" => ("Items/items_weapons_ranged_energy", "heavy_handmade_pistol_frame"),
            "item/internal_springs" => ("Items/items_mod", "special_mod"),
            "item/internal_springs_improved" => ("Items/items_mod", "special_mod1"),
            "item/kitchen_cleaver" => ("Items/items_weapons_melee", "kitchen_cleaver"),
            "item/kitchen_knife" => ("Items/items_weapons_melee", "kitchen_knife"),
            "item/laser" => ("Items/items_mod", "laser_item"),
            "item/laser/installed" => ("Items/items_mod", "laser_view"),
            "item/laser2" => ("Items/items_mod", "laser2_item"),
            "item/laser2/installed" => ("Items/items_mod", "laser2_view"),
            "item/laser_toy" => ("Items/items_mod", "laser_toy_item"),
            "item/laser_toy/installed" => ("Items/items_mod", "laser_toy_view"),
            "item/mag_10mm" => ("Items/items_mod", "10mm_mag_item"),
            "item/mag_10mm/installed" => ("Items/items_mod", "10mm_mag_view"),
            "item/mag_10mm_ext" => ("Items/items_mod", "10mm_mag_ext_item"),
            "item/mag_10mm_ext/installed" => ("Items/items_mod", "10mm_mag_ext_view"),
            "item/mag_10mm_high" => ("Items/items_mod", "10mm_mag_high_item"),
            "item/mag_10mm_high/installed" => ("Items/items_mod", "10mm_mag_view"),
            "item/mag_10mm_smg" => ("Items/items_mod", "10mm_mag_smg_item"),
            "item/mag_10mm_smg/installed" => ("Items/items_mod", "10mm_mag_smg_view"),
            "item/mag_10mm_smg_box" => ("Items/items_mod", "10mm_mag_smg_box_item"),
            "item/mag_10mm_smg_box/installed" => ("Items/items_mod", "10mm_mag_smg_box_item"),
            "item/mag_10mm_smg_high" => ("Items/items_mod", "10mm_mag_smg_high_item"),
            "item/mag_10mm_smg_high/installed" => ("Items/items_mod", "10mm_mag_smg_high_view"),
            "item/mag_22" => ("Items/items_mod", "22_mag_item"),
            "item/mag_22/installed" => ("Items/items_mod", "22_mag_view"),
            "item/mag_22_ext" => ("Items/items_mod", "22_mag_ext_item"),
            "item/mag_22_ext/installed" => ("Items/items_mod", "22_mag_ext_view"),
            "item/mag_22_high" => ("Items/items_mod", "22_mag_high_item"),
            "item/mag_22_high/installed" => ("Items/items_mod", "22_mag_view"),
            "item/match_barrel" => ("Items/items_mod", "special_mod"),
            "item/pistol_switch" => ("Items/items_mod", "special_mod"),
            "item/printed_gun" => ("Items/items_weapons_ranged_energy", "printed_gun"),
            "item/rds" => ("Items/items_mod2", "rds_item"),
            "item/rds/installed" => ("Items/items_mod2", "rds_view"),
            "item/rds_makeshift" => ("Items/items_mod2", "makeshift_rds_item"),
            "item/rds_makeshift/installed" => ("Items/items_mod2", "makeshift_rds_view"),
            "item/revolver" => ("Items/items_weapons_ranged_energy", "revolver"),
            "item/short_stock" => ("Items/items_mod", "short_stock_item"),
            "item/short_stock/installed" => ("Items/items_mod", "short_stock_view"),
            "item/shotgun" => ("Items/items_weapons_ranged_antique", "shotgun"),
            "item/silencer" => ("Items/items_mod", "silencer_item"),
            "item/silencer/installed" => ("Items/items_mod", "silencer_view"),
            "item/silencer2" => ("Items/items_mod", "silencer2_item"),
            "item/silencer2/installed" => ("Items/items_mod", "silencer2_view"),
            "item/silencer_makeshift" => ("Items/items_mod", "bottle_item"),
            "item/silencer_makeshift/installed" => ("Items/items_mod", "bottle_view"),
            "item/smg" => ("Items/items_weapons_ranged_antique", "heavy_smg"),
            "item/stock" => ("Items/items_mod", "stock_item"),
            "item/stock/installed" => ("Items/items_mod", "stock_view"),
            "item/trigger_group" => ("Items/items_mod", "special_mod"),
            "item/business_permit" => ("Items/items_misc", "deed"),
            "item/armor_lining" => ("Items/items_armor", "armor_lining"),
            "item/aug_scanner" => ("Items/items_tool", "aug_scanner"),
            "item/debris_pile1" => ("Items/items_ship","debris_pile1"),
            "item/debris_pile3" => ("Items/items_ship","debris_pile3"),
            "item/security_alarm" => ("Items/items_tool","alarm_system"),
            "item/security_alarm/armed" => ("Items/items_tool","alarm_system_r"),
            "item/alarm_module_transmitter" => ("Items/items_module","farm_module_l7"),
            "item/deal_maker" => ("Items/items_tool", "dealmaker"),
            "item/mirage_projector" => ("Items/items_tool2", "projector"),
            "item/chem_finisher" => ("Items/items_tool2", "chem_finisher"),
            "item/chem_finisher/loaded" => ("Items/items_tool2", "chem_finisher_b"),
            "item/dream_dust" => ("Items/items_medical", "dream_dust"),
            "item/nightmare_dust" => ("Items/items_medical", "nightmare_dust"),
            "item/caffeine_pill" => ("Items/items_medical", "cafeine_pill"),
            "item/zyanide_pill" => ("Items/items_medical", "items_medical_12"),
            "item/birth_control_pill" => ("Items/items_medical", "items_medical_15"),
            "item/fanta_pill" => ("Items/items_medical", "oxycodone_pill"),
            "item/pink_alt_injector" => ("Items/items_medical", "injector_pink_alt"),
            "item/chem_scanner" => ("Items/items_amenities", "chem_scanner"),
            "item/energy_credit_hyp" => ("Items/items_tool2", "battery_hyp"),
            "item/evaporator" => ("Items/items_tool2", "evaporator"),
            "item/evaporator/loaded" => ("Items/items_tool2", "evaporator_b"),
            "item/evaporator_module_solvent_recovery" => ("Items/items_module", "long_module1"),
            "item/gamblers_coin" => ("Items/items_misc", "the_coin"),
            "item/heating_plate" => ("Items/items_tool2", "heating_plate"),
            "item/heating_plate/loaded" => ("Items/items_tool2", "heating_plate_b"),
            "item/hypertech_bay" => ("Items/items_tool2", "hypertech_bay"),
            "item/hypertech_electronic" => ("Items/items_material", "electronic3"),
            "item/lottery_info" => ("Items/items_misc", "guide0"),
            "item/lottery_ticket" => ("Items/items_amenities", "lottery"),
            "item/lottery_ticket/expired" => ("Items/items_amenities", "lottery_old"),
            "item/mind_reprogrammer" => ("Items/items_tool", "mind_reprogrammer"),
            "item/permit_gun_1" => ("Items/items_misc", "permit_gun_1"),
            "item/permit_gun_2" => ("Items/items_misc", "permit_gun_2"),
            "item/permit_gun_3" => ("Items/items_misc", "permit_gun_3"),
            "item/storage_bay" => ("Items/items_ship", "storage_bay"),
            "item/storage_bay_chem" => ("Items/items_ship", "storage_bay_chem"),
            "item/storage_bay_expansion_kit" => ("Items/items_tool2", "storage_bay_expansion_kit"),
            "item/storage_bay_gun" => ("Items/items_ship", "storage_bay_gun"),
            "item/storage_bay_large" => ("Items/items_ship", "storage_bay_large"),
            "item/system_uncapped_neural_core" => ("Items/items_module", "module_black_5"),
            "item/turbo_booster_adv" => ("Items/items_tool", "turbo_booster_adv"),
            "item/turbo_booster_adv/charging" => ("Items/items_tool", "turbo_booster_adv_charging"),
            "item/turbo_booster_adv/ready" => ("Items/items_tool", "turbo_booster_adv_ready"),
            "item/turbo_booster_hypertech" => ("Items/items_tool2", "turbo_booster_hypertech"),
            "item/vending_fountain/fill_0" => ("Items/items_vending", "fountain0"),
            "item/vending_fountain/fill_10" => ("Items/items_vending", "fountain10"),
            "item/vending_fountain/fill_100" => ("Items/items_vending", "fountain100"),
            "item/vending_fountain/fill_25" => ("Items/items_vending", "fountain25"),
            "item/vending_fountain/fill_50" => ("Items/items_vending", "fountain50"),
            "item/vending_fountain/fill_75" => ("Items/items_vending", "fountain75"),
            "item/vending_fountain/fill_90" => ("Items/items_vending", "fountain90"),
            "item/vending_fountain_core" => ("Items/items_module", "core"),
            "item/vending_machine/fill_0" => ("Items/items_vending", "vending0"),
            "item/vending_machine/fill_10" => ("Items/items_vending", "vending10"),
            "item/vending_machine/fill_100" => ("Items/items_vending", "vending100"),
            "item/vending_machine/fill_25" => ("Items/items_vending", "vending25"),
            "item/vending_machine/fill_50" => ("Items/items_vending", "vending50"),
            "item/vending_machine/fill_75" => ("Items/items_vending", "vending75"),
            "item/vending_machine/fill_90" => ("Items/items_vending", "vending90"),
            "item/vending_machine_core" => ("Items/items_module", "core"),
            "slot/laboratory_bottle" => ("Items/water_container4", "xl"),
            "equipment/firearm_sign" => ("Items/items_sign", "gun_sign"),
            "equipment/heavy_firearm_sign" => ("Items/items_sign", "gun_sign2"),
            "equipment/reactor" => ("Items/items_ship", "makeshift_reactor"),
            "equipment/toolbox" => ("Items/items_tool2", "toolbox_old"),
            "equipment/toolbox_expanded" => ("Items/items_tool2", "toolbox_new"),
            "equipment/screwdriver" => ("Items/items_tool", "screwdriver_s"),
            "equipment/hopper_intake" => ("Items/items_tool", "hopper_in"),
            "equipment/hopper_outlet" => ("Items/items_tool", "hopper_out"),
            _ => (null, null)
        };
        if (atlas != null) return true;
        const string dynamicAtlas = "atlas/";
        if (id.Id.StartsWith(dynamicAtlas, StringComparison.Ordinal))
        {
            string rest = id.Id.Substring(dynamicAtlas.Length);
            int slash = rest.LastIndexOf('/');
            if (slash > 0 && slash < rest.Length - 1)
            {
                atlas = rest.Substring(0, slash);
                sprite = rest.Substring(slash + 1);
                return true;
            }
        }
        const string intake = "equipment/hopper_intake_", outlet = "equipment/hopper_outlet_";
        bool incoming = id.Id.StartsWith(intake, StringComparison.Ordinal);
        if (!incoming && !id.Id.StartsWith(outlet, StringComparison.Ordinal)) return false;
        if (id.Id.Length != intake.Length+1 || id.Id[^1] < '1' || id.Id[^1] > '8') return false;
        atlas = "Items/items_tool3"; sprite = (incoming ? "hopper_in_" : "hopper_out_") + id.Id[^1]; return true;
    }
}
