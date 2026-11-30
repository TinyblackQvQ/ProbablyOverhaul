using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Adapters.Vanilla;

// REV13 factory assignments that share a source, use a different field or require formatting.
internal static partial class NativeItemTextFields
{
    private sealed class Binding
    {
        internal readonly string Table, Key, Target, TypeArgument;
        internal readonly object[] Arguments;
        internal Binding(string table, string key, string target, string typeArgument = null, params object[] arguments)
        { Table = table; Key = key; Target = target; TypeArgument = typeArgument; Arguments = arguments; }
    }

    private static readonly Binding[] ItemFields =
    {
        new("Mechanic", "handler_btn_pin", "interface/item_menu:pin"),
        new("Mechanic", "handler_btn_unpin", "interface/item_menu:unpin"),
        new("Mechanic", "handler_btn_sort_undo", "interface/item_menu:sort_undo"),
        new("Mechanic", "handler_btn_read", "interface/item_menu:read"),
        new("Mechanic", "handler_btn_open", "interface/item_menu:open"),
        new("Mechanic", "handler_btn_use", "interface/item_menu:use"),
        new("Mechanic", "handler_btn_equip", "interface/item_menu:equip"),
        new("Mechanic", "handler_btn_activate", "interface/item_menu:activate"),
        new("Mechanic", "handler_btn_unload", "interface/item_menu:unload"),
        new("Mechanic", "handler_btn_consume", "interface/item_menu:consume"),
        new("Mechanic", "handler_btn_toggle", "interface/item_menu:toggle"),
        new("Mechanic", "handler_btn_unpack", "interface/item_menu:unpack"),
        new("Mechanic", "mech_chemical_supplies_unpack_warning", "interface/chemical_supplies:unpack_warning"),
        new("MainMenu", "yes", "interface/confirmation:yes"),
        new("MainMenu", "no", "interface/confirmation:no"),
        new("Mechanic", "mech_dna_disk_uses_remaining", "item/plant_dna_disk:uses"),
        new("Mechanic", "mech_dna_disk_blank_tooltip", "item/plant_dna_disk:blank"),
        new("Mechanic", "mech_dna_success_chance", "item/plant_dna_manipulator:chance"),
        new("Mechanic", "mech_dna_eject_on", "item/plant_dna_manipulator:eject"),
        new("Mechanic", "mech_dna_eject_off", "item/plant_dna_manipulator:keep"),
        new("Mechanic", "mech_ingester_concentration", "item/rat:concentration"),
        new("Mechanic", "mech_desequencer_status_progress", "item/desequencer:progress"),
        new("Mechanic", "mech_desequencer_progress", "item/desequencer:cardProgress"),
        new("Item", "item_modified_access_card_name", "item/desequencer:modifiedCardName"),
        new("Mechanic", "mech_desequencer_status_ready", "item/desequencer:ready"),
        new("Mechanic", "mech_dna_status_ready", "item/plant_dna_manipulator:ready"),
        new("Mechanic", "mech_desequencer_status_progress", "item/plant_dna_manipulator:progress"),
        new("Item", "item_dna_disk_name", "item/plant_dna_disk:name"),
        new("Item", "item_dna_disk_desc", "item/plant_dna_disk:description"),
        new("Item", "item_dna_manipulator_name", "item/plant_dna_manipulator:name"),
        new("Item", "item_dna_manipulator_desc", "item/plant_dna_manipulator:description"),
        new("Item", "item_dna_module_stabilizer_name", "item/dna_manipulator_module_stabilizer:name"),
        new("Item", "item_dna_module_stabilizer_desc", "item/dna_manipulator_module_stabilizer:description"),
        new("Item", "item_dna_module_negative_filter_name", "item/dna_manipulator_module_negative_filter:name"),
        new("Item", "item_dna_module_negative_filter_desc", "item/dna_manipulator_module_negative_filter:description"),
        new("Item", "item_dna_module_positive_filter_name", "item/dna_manipulator_module_positive_filter:name"),
        new("Item", "item_dna_module_positive_filter_desc", "item/dna_manipulator_module_positive_filter:description"),
        new("Item", "item_dna_module_precision_name", "item/dna_manipulator_module_precision:name"),
        new("Item", "item_dna_module_precision_desc", "item/dna_manipulator_module_precision:description"),
        new("Mechanic", "liquid_livestock_steroid", "item/serum_red:name"),
        new("Item", "husbandry_serum_red_desc", "item/serum_red:description"),
        new("Mechanic", "liquid_livestock_immunity", "item/serum_green:name"),
        new("Item", "husbandry_serum_green_desc", "item/serum_green:description"),
        new("Mechanic", "item_feature_chilled", "item/fridge:chilled"),
        new("Mechanic", "item_feature_frozen", "item/fridge:frozen"),
        new("Mechanic", "item_feature_ice_cold", "item/fridge:iceCold"),
        new("Mechanic", "mech_current_converter_status_on", "item/current_converter:status_on"),
        new("Mechanic", "mech_current_converter_status_off", "item/current_converter:status_off"),
        new("Mechanic", "mech_current_converter_rate", "item/current_converter:rate"),
        new("Mechanic", "mech_fridge_tooltip_upgrade_header", "item/fridge:upgrades"),
        new("Mechanic", "mech_fridge_tooltip_upgrade_storage", "item/fridge:storage"),
        new("Mechanic", "mech_fridge_tooltip_upgrade_efficiency", "item/fridge:efficiency"),
        new("Mechanic", "mech_marking_pen_color_red", "item/marking_pen:red"),
        new("Mechanic", "mech_marking_pen_color_purple", "item/marking_pen:purple"),
        new("Mechanic", "mech_marking_pen_color_green", "item/marking_pen:green"),
        new("Mechanic", "mech_marking_pen_color_blue", "item/marking_pen:blue"),
        new("Mechanic", "mech_marking_pen_color_orange", "item/marking_pen:orange"),
        new("Mechanic", "mech_marking_pen_eraser", "item/marking_pen:eraser"),
        new("Mechanic", "mech_marking_pen_tooltip_ink", "item/marking_pen:ink"),
        new("Mechanic", "husbandry_tooltip_header", "item/rat:header"),
        new("Mechanic", "husbandry_sex_male", "item/rat:sex_male"),
        new("Mechanic", "husbandry_sex_female", "item/rat:sex_female"),
        new("Mechanic", "husbandry_stage_infant", "item/rat:stage_infant"),
        new("Mechanic", "husbandry_stage_juvenile", "item/rat:stage_juvenile"),
        new("Mechanic", "husbandry_stage_adolescent", "item/rat:stage_adolescent"),
        new("Mechanic", "husbandry_stage_adult", "item/rat:stage_adult"),
        new("Mechanic", "husbandry_stage_elder", "item/rat:stage_elder"),
        new("Mechanic", "husbandry_tooltip_age", "item/rat:age"),
        new("Mechanic", "husbandry_tooltip_health", "item/rat:health"),
        new("Mechanic", "husbandry_tooltip_hunger", "item/rat:hunger"),
        new("Mechanic", "husbandry_tooltip_fertility", "item/rat:fertility"),
        new("Mechanic", "husbandry_tooltip_fertility_mod", "item/rat:fertility_mod"),
        new("Mechanic", "husbandry_stat_growth_rate", "item/rat:stat_growth"),
        new("Mechanic", "husbandry_stat_litter_size", "item/rat:stat_litter"),
        new("Mechanic", "husbandry_stat_immunity", "item/rat:stat_immunity"),
        new("Mechanic", "husbandry_stat_max_health", "item/rat:stat_max_health"),
        new("Mechanic", "husbandry_stat_longevity", "item/rat:stat_longevity"),
        new("Mechanic", "husbandry_stat_hunger_rate", "item/rat:stat_hunger_rate"),
        new("Mechanic", "husbandry_tooltip_pregnancy", "item/rat:pregnancy"),
        new("Mechanic", "husbandry_tooltip_pregnancy_days", "item/rat:pregnancy_days"),
        new("Mechanic", "husbandry_status_dead", "item/rat:status_dead"),
        new("Mechanic", "husbandry_status_starving", "item/rat:status_starving"),
        new("Mechanic", "husbandry_status_pregnant", "item/rat:status_pregnant"),
        new("Mechanic", "husbandry_status_miscarried", "item/rat:status_miscarried"),
        new("Mechanic", "husbandry_status_neutered", "item/rat:status_neutered"),
        new("Mechanic", "husbandry_status_diseased", "item/rat:status_diseased"),
        new("Mechanic", "husbandry_status_prion", "item/rat:status_prion"),
        new("Mechanic", "husbandry_status_scratch_mark", "item/rat:status_scratch"),
        new("Mechanic", "husbandry_status_mature", "item/rat:status_mature"),
        new("Mechanic", "husbandry_status_strong_immunity", "item/rat:strong_immunity"),
        new("Mechanic", "husbandry_status_immunocomp", "item/rat:weak_immunity"),
        new("Mechanic", "husbandry_status_overcrowding", "item/rat:crowding"),
        new("Mechanic", "mech_feed_dispenser_stored", "item/livestock_feed_dispenser:stored"),
        new("Mechanic", "mech_feed_dispenser_species_meat", "item/livestock_feed_dispenser:species_meat"),
        new("Mechanic", "mech_feed_dispenser_mystery_meat", "item/livestock_feed_dispenser:mystery_meat"),
        new("Mechanic", "mech_feed_dispenser_other_food", "item/livestock_feed_dispenser:other"),
        new("Mechanic", "mech_feed_dispenser_pellet", "item/livestock_feed_dispenser:pellet"),
        new("Mechanic", "mech_feed_dispenser_industrial", "item/livestock_feed_dispenser:industrial"),
        new("Mechanic", "mech_feed_dispenser_feed_up_to", "item/livestock_feed_dispenser:feed_up_to"),
        new("Mechanic", "mech_feed_dispenser_auto_blend_on", "item/livestock_feed_dispenser:auto_on"),
        new("Mechanic", "mech_feed_dispenser_auto_blend_off", "item/livestock_feed_dispenser:auto_off"),
        new("Mechanic", "mech_ras_no_water_tank", "item/ras:no_water_tank"),
        new("Mechanic", "mech_ras_water", "item/ras:water"),
        new("Mechanic", "mech_ras_waste", "item/ras:waste"),
        new("Mechanic", "mech_ras_stock", "item/ras:stock"),
        new("Mechanic", "mech_ras_stock_dead", "item/ras:stock_dead"),
        new("Mechanic", "mech_ras_eel_power", "item/ras:eel_power"),
        new("Mechanic", "mech_fridge_tooltip_upgrade_header", "item/ras:upgrades"),
        new("Mechanic", "mech_fridge_tooltip_upgrade_storage", "item/ras:storage_upgrade"),
        new("Mechanic", "mech_fridge_tooltip_upgrade_efficiency", "item/ras:efficiency_upgrade"),
        new("Item", "husbandry_feces_large_name", "item/feces_large:name"),
        new("Item", "husbandry_feces_medium_name", "item/feces_medium:name"),
        new("Item", "husbandry_feces_small_name", "item/feces_small:name"),
        new("Item", "husbandry_mouse_trap_flavor", "item/mouse_trap:flavor"),
        new("Item", "husbandry_mouse_trap_name", "item/mouse_trap:name"),
        new("Item", "husbandry_rat_name", "item/rat:name"),
        new("Item", "husbandry_serum_green_desc", "item/serum_green:description"),
        new("Item", "husbandry_serum_red_desc", "item/serum_red:description"),
        new("Item", "husbandry_vacuum_robot_desc", "item/vacuum_robot:description"),
        new("Item", "husbandry_vacuum_robot_name", "item/vacuum_robot:name"),
        new("Item", "item_3d_printer_desc", "item/printer:description"),
        new("Item", "item_3d_printer_name", "item/printer:name"),
        new("Item", "item_wine_bloomberry_name", "item/wine_bottle:bloomberryName"),
        new("Item", "item_wine_gloomberry_name", "item/wine_bottle:gloomberryName"),
        new("Item", "item_wine_bloomberry_desc", "item/wine_bottle:bloomberryDescription"),
        new("Item", "item_wine_gloomberry_desc", "item/wine_bottle:gloomberryDescription"),
        new("Item", "item_age_well_desc", "item/wine_rack:description"),
        new("Item", "item_age_well_name", "item/wine_rack:name"),
        new("Item", "item_appraisal_cert_flavor", "item/cert2:flavor"),
        new("Item", "item_appraisal_cert_flavor", "item/cert3:flavor"),
        new("Item", "item_appraisal_cert_flavor", "item/cert4:flavor"),
        new("Item", "item_bandage_desc", "item/bandage_item:description"),
        new("Item", "item_bandage_name", "item/bandage_item:name"),
        new("Item", "item_beer_case_name", "item/beerCase:name"),
        new("Item", "item_cassette_prefix", "item/cassette1:prefix"),
        new("Item", "item_cassette_pristine", "item/cassette1:condition"),
        new("Item", "item_cassette_track_perseverance", "item/cassette1:track"),
        new("Item", "item_cassette_prefix", "item/cassette2:prefix"),
        new("Item", "item_cassette_pristine", "item/cassette2:condition"),
        new("Item", "item_cassette_track_datasphere", "item/cassette2:track"),
        new("Item", "item_cassette_prefix", "item/cassette3:prefix"),
        new("Item", "item_cassette_pristine", "item/cassette3:condition"),
        new("Item", "item_cassette_track_high_stakes", "item/cassette3:track"),
        new("Item", "item_cassette_prefix", "item/cassette4:prefix"),
        new("Item", "item_cassette_pristine", "item/cassette4:condition"),
        new("Item", "item_cassette_track_stardust", "item/cassette4:track"),
        new("Item", "item_cassette_prefix", "item/cassette5:prefix"),
        new("Item", "item_cassette_pristine", "item/cassette5:condition"),
        new("Item", "item_cassette_track_afterglow", "item/cassette5:track"),
        new("Item", "item_cassette_prefix", "item/cassette6:prefix"),
        new("Item", "item_cassette_pristine", "item/cassette6:condition"),
        new("Item", "item_cassette_track_spaceflight", "item/cassette6:track"),
        new("Item", "item_cassette_prefix", "item/cassette7:prefix"),
        new("Item", "item_cassette_pristine", "item/cassette7:condition"),
        new("Item", "item_cassette_track_dark_matter", "item/cassette7:track"),
        new("Item", "item_cassette_corrupted", "item/cassette3d:condition"),
        new("Item", "item_cassette_corrupted", "item/cassette4d:condition"),
        new("Item", "item_cassette_corrupted", "item/cassette5d:condition"),
        new("Item", "item_cassette_corrupted", "item/cassette6d:condition"),
        new("Item", "item_cassette_prefix", "item/cassette3d:prefix"),
        new("Item", "item_cassette_prefix", "item/cassette4d:prefix"),
        new("Item", "item_cassette_prefix", "item/cassette5d:prefix"),
        new("Item", "item_cassette_prefix", "item/cassette6d:prefix"),
        new("Item", "item_cassette_track_afterglow", "item/cassette5d:track"),
        new("Item", "item_cassette_track_high_stakes", "item/cassette3d:track"),
        new("Item", "item_cassette_track_spaceflight", "item/cassette6d:track"),
        new("Item", "item_cassette_track_stardust", "item/cassette4d:track"),
        new("Item", "item_cert1_desc", "item/cert1:description"),
        new("Item", "item_cert1_desc", "item/cert2:description"),
        new("Item", "item_cert1_desc", "item/cert3:description"),
        new("Item", "item_cert1_desc", "item/cert4:description"),
        new("Item", "item_debris_pile_name", "item/debris_pile1:name"),
        new("Item", "item_debris_pile_name", "item/debris_pile2:name"),
        new("Item", "item_debris_pile_name", "item/debris_pile3:name"),
        new("Item", "item_debris_pile_rest_desc", "item/debris_pile1:description"),
        new("Item", "item_debris_pile_service_desc", "item/debris_pile3:description"),
        new("Item", "item_debris_pile_tool_desc", "item/debris_pile2:description"),
        new("Item", "item_eel_fillet_flavor", "item/eel_fillet:flavor"),
        new("Item", "item_eel_fillet_flavor", "item/small_eel_fillet:flavor"),
        new("Item", "item_furnace_module_blast_desc", "item/furnace_module_blast:description", null, 3, 2),
        new("Item", "item_genetic_scanner_desc", "item/gene_scanner:description"),
        new("Item", "item_genetic_scanner_name", "item/gene_scanner:name"),
        new("UI", "book_hand_name", "item/hand_guide:name"),
        new("Item", "item_hand", "item/hand:name"),
        new("Item", "item_hemostatic_bandage_desc", "item/hemostatic_bandage_item:description"),
        new("Item", "item_hemostatic_bandage_name", "item/hemostatic_bandage_item:name"),
        new("Item", "item_hydroponic_nutrient_tablet_desc", "item/nutrient_tablet:description"),
        new("Item", "item_hydroponic_nutrient_tablet_flavor", "item/nutrient_tablet:flavor"),
        new("Item", "item_hydroponic_nutrient_tablet_name", "item/nutrient_tablet:name"),
        new("Item", "item_hypertech_power_cell_desc", "item/energy_credit_hyp:description"),
        new("Item", "item_hypertech_power_cell_name", "item/energy_credit_hyp:name"),
        new("Item", "item_lou_bomb_armed_desc", "item/lou_bomb:description"),
        new("Item", "item_lou_bomb_armed_name", "item/lou_bomb:name"),
        new("Item", "item_makeshift_reactor_desc", "item/makeshift_reactor:description", null, 25, 60, 30, 5),
        new("Item", "item_module_extractor_desc", "item/module_extractor:description", null, 6),
        new("Item", "item_node_desc", "item/node_medium:description"),
        new("Item", "item_node_desc", "item/node_small:description"),
        new("Item", "item_printer_chip_10_mag_ext_name", "item/printer_chip_10_mag_ext:name", null, 1),
        new("Item", "item_printer_chip_10_mag_high_name", "item/printer_chip_10_mag_high:name", null, 1),
        new("Item", "item_printer_chip_10_mag_name", "item/printer_chip_10_mag:name", null, 2),
        new("Item", "item_printer_chip_22_mag_ext_name", "item/printer_chip_22_mag_ext:name", null, 2),
        new("Item", "item_printer_chip_22_mag_high_name", "item/printer_chip_22_mag_high:name", null, 2),
        new("Item", "item_printer_chip_22_mag_name", "item/printer_chip_22_mag:name", null, 2),
        new("Item", "item_printer_chip_combat_knife_name", "item/printer_chip_combat_knife:name", null, 5),
        new("Item", "item_printer_chip_combat_machete_name", "item/printer_chip_combat_machete:name", null, 3),
        new("Item", "item_printer_chip_desc", "item/printer_chip_10_mag:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_10_mag_ext:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_10_mag_high:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_22_mag:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_22_mag_ext:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_22_mag_high:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_combat_knife:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_combat_machete:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_gun_part:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_handmade_pistol_frame:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_heavy_handmade_pistol_frame:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_internal_springs_improved:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_laser_sight:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_makeshift_rds:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_makeshift_toy_laser:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_pistol:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_pistol_double:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_rds:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_silencer:description"),
        new("Item", "item_printer_chip_desc", "item/printer_chip_small_bottle:description"),
        new("Item", "item_printer_chip_gun_part_name", "item/printer_chip_gun_part:name", null, 3),
        new("Item", "item_printer_chip_handmade_pistol_frame_name", "item/printer_chip_handmade_pistol_frame:name", null, 1),
        new("Item", "item_printer_chip_heavy_handmade_pistol_frame_name", "item/printer_chip_heavy_handmade_pistol_frame:name", null, 1),
        new("Item", "item_printer_chip_internal_springs_improved_name", "item/printer_chip_internal_springs_improved:name", null, 4),
        new("Item", "item_printer_chip_laser_sight_name", "item/printer_chip_laser_sight:name", null, 2),
        new("Item", "item_printer_chip_makeshift_rds_name", "item/printer_chip_makeshift_rds:name", null, 4),
        new("Item", "item_printer_chip_makeshift_toy_laser_name", "item/printer_chip_makeshift_toy_laser:name", null, 4),
        new("Item", "item_printer_chip_pistol_double_name", "item/printer_chip_pistol_double:name", null, 2),
        new("Item", "item_printer_chip_rds_name", "item/printer_chip_rds:name", null, 2),
        new("Item", "item_printer_chip_silencer_name", "item/printer_chip_silencer:name", null, 2),
        new("Item", "item_printer_chip_small_bottle_name", "item/printer_chip_small_bottle:name", null, 6),
        new("Item", "item_processed_juice_desc", "item/processed_juice:flavor"),
        new("Item", "item_processed_meat_desc", "item/processed_meat:flavor"),
        new("Item", "item_self_refilling_perfume_desc", "item/self_refilling_neuroactive_perfume:description"),
        new("Item", "item_self_refilling_perfume_flavor", "item/self_refilling_neuroactive_perfume:flavor"),
        new("Item", "item_self_refilling_perfume_name", "item/self_refilling_neuroactive_perfume:name"),
        new("Item", "item_sign_generic_desc", "item/sign_firearm:description", "firearm"),
        new("Item", "item_sign_generic_desc", "item/sign_firearm_heavy:description", "firearm"),
        new("Item", "item_sign_generic_desc", "item/sign_food:description", "food"),
        new("Item", "item_sign_generic_desc", "item/sign_household:description", "household_good"),
        new("Item", "item_sign_generic_desc", "item/sign_material:description", "material"),
        new("Item", "item_sign_generic_desc", "item/sign_medical:description", "medical"),
        new("Item", "item_sign_generic_desc", "item/sign_water:description", "water"),
        new("Item", "item_topical_bandage_desc", "item/topical_bandage_item:description"),
        new("Item", "item_topical_bandage_name", "item/topical_bandage_item:name"),
        new("Item", "item_used_water_testing_strip_desc", "item/water_test_strip:usedDescription"),
        new("Item", "item_used_water_testing_strip_name", "item/water_test_strip:usedName"),
        new("Item", "livestock_feed_dispenser_desc", "item/livestock_feed_dispenser:description"),
        new("Item", "livestock_feed_dispenser_name", "item/livestock_feed_dispenser:name"),
        new("Mechanic", "mech_vacuum_upgrade_hint", "item/vacuum_robot:upgrade_hint"),
        new("Mechanic", "mech_vacuum_incinerator_on", "item/vacuum_robot:incinerator_on"),
        new("Mechanic", "mech_vacuum_incinerator_off", "item/vacuum_robot:incinerator_off"),
        new("Mechanic", "mech_vacuum_incinerator_desc", "item/vacuum_robot:incinerator_description"),
        new("Mechanic", "mech_scav_scanner_upgrade", "item/metal_scanner:upgrade_hint"),
        new("Mechanic", "mech_scav_scanner_chance", "item/metal_scanner:extra_drop_chance"),
        new("Mechanic", "husbandry_cage_desc", "item/animal_cage:description"),
        new("Mechanic", "husbandry_cage_name", "item/animal_cage:name"),
        new("Mechanic", "liquid_livestock_immunity", "item/serum_green:name"),
        new("Mechanic", "liquid_livestock_steroid", "item/serum_red:name"),
    };

    private static readonly Dictionary<(string, string), string> inputKeys = new();
    private static readonly HashSet<string> assignedFields = new(StringComparer.Ordinal);

    private static readonly List<Binding> Fields;
    static partial void AddFacilitiesFields(List<Binding> fields);
    static partial void AddHeavyFields(List<Binding> fields);
    static partial void AddChemAugFields(List<Binding> fields);

    static NativeItemTextFields()
    {
        Fields = new List<Binding>(ItemFields);
        AddMarketFields(Fields);
        AddFacilitiesFields(Fields);
        AddHeavyFields(Fields);
        AddChemAugFields(Fields);
        AddShopReportFields(Fields);
        AddStoryMarketFields(Fields);
        AddSecurityFields(Fields);
        AddShopServicesFields(Fields);
        foreach (var field in Fields)
        {
            bool template = field.TypeArgument != null || field.Arguments.Length > 0;
            inputKeys.TryAdd((field.Table, field.Key), template ? RawKey(field.Table, field.Key) : field.Target);
            assignedFields.Add(field.Target);
        }
    }

    private static string RawKey(string table, string key) => "localization/" + table + ":" + key;

    internal static string CategoryId(string nativeTag)
    {
        var key = nativeTag.ToLowerInvariant();
        return key == "backpack_tag" ? "backpack" : key;
    }

    internal static string CanonicalKey(string table, string key, Func<string, bool> hasItem)
    {
        if (inputKeys.TryGetValue((table, key), out var mapped)) return mapped;
        if (table == "RepPerkTable" && key.StartsWith("rep_perk_", StringComparison.Ordinal))
        {
            int split = key.LastIndexOf('_');
            if (split > 9)
            {
                string field = key.Substring(split + 1);
                if (field is "name" or "desc" or "flavor")
                    return "faction_rank/" + key.Substring(9, split - 9).ToLowerInvariant() + ":" + (field == "desc" ? "description" : field);
            }
        }
        if (table == "Mechanic" && key.StartsWith("plant_trait_",StringComparison.Ordinal) && key.EndsWith("_name",StringComparison.Ordinal) && key.Length > 17)
            return "plant_gene/" + key.Substring(12,key.Length-17) + ":name";
        if (table == "Mechanic" && key.StartsWith("plant_trait_",StringComparison.Ordinal) && key.EndsWith("_desc",StringComparison.Ordinal) && key.Length > 17)
            return "plant_gene/" + key.Substring(12,key.Length-17) + ":description";
        if (table == "Mechanic" && key.StartsWith("type_", StringComparison.Ordinal) && key.Length > 5)
        {
            string type = key.Substring(5);
            return "category/" + CategoryId(type) + ":name";
        }
        if (table == "Item" && key.StartsWith("item_", StringComparison.Ordinal))
        {
            int split = key.LastIndexOf('_');
            if (split > 5)
            {
                string field = key.Substring(split + 1);
                string id = key.Substring(5, split - 5);
                if ((field == "name" || field == "desc" || field == "flavor") && hasItem(id))
                {
                    string target = "item/" + id + ":" + (field == "desc" ? "description" : field);
                    if (!assignedFields.Contains(target)) return target;
                }
            }
        }
        return RawKey(table, key);
    }

    internal static IEnumerable<KeyValuePair<string, string>> Project(Func<string, string, object[], string> read)
    {
        var backpack = read("Item", "item_expedition_box_label_backpack", Array.Empty<object>());
        if (backpack != null) yield return new("category/backpack:name", backpack);
        foreach (var field in Fields)
        {
            var arguments = field.Arguments;
            if (field.TypeArgument != null)
            {
                string type = read("Mechanic", "type_" + field.TypeArgument, Array.Empty<object>());
                if (type == null) continue;
                arguments = new object[] { type };
            }
            string value = read(field.Table, field.Key, arguments);
            if (value != null) yield return new(field.Target, value);
        }
    }
}
