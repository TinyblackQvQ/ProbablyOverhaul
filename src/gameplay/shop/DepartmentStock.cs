using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

// Stock shared by the departmental crate pools, story visitors and suppliers.
internal static class DepartmentStock
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            foreach (var category in new[] { "chemical_supplies", "munition", "midline", "medical_tool", "machine" }) w.RegisterCategory(category);
            w.RegisterCategory("airburst_ammo").ShowInTooltip = false;
        });
        plan.OnRegister(BuiltInFlows.Items, DepartmentStock.Register);
        plan.OnPostRegister(BuiltInFlows.Items, DepartmentStock.RegisterProvenance);
    }

    internal static void Register(ItemWriter writer)
    {
        var restricted = writer.Categories.Get(StockItem.Category("contraband"));
        void Good(string id, int price, string atlas, string sprite, string footprint, int restriction, params string[] categories)
        {
            var rows = footprint.Split('/');
            var shape = new ShapeGrid(rows[0].Length, rows.Length, rows.SelectMany(row => row.Select(cell => (byte)(cell - '0'))).ToArray());
            var art = new ShopSpriteReference(atlas, sprite);
            var document = System.Array.IndexOf(categories, "document") >= 0 ? new ReadableDocument(StockItem.Document(id)) : null;
            var def = new ItemDefinition(StockItem.Item(id), shape, b =>
            {
                b.Add<ShopSpriteReference>(art);
                if (document != null) b.Add<ReadableDocument>(document);
                if (id is "black_lamp" or "module_bay_expansion_kit")
                    ShabbyItemCondition.AttachTo(b);
            }) { DefaultName = id.Replace('_', ' '), DefaultUnitValue = price };
            foreach (var category in categories) def.AddCategory(writer.Categories.Get(StockItem.Category(category)));
            if (restriction > 0) Contraband.Mark(def, restricted, restriction);
            writer.Register(def);
            if (document != null) writer.SetWindowBuilder(def.Id, ItemDocumentWindow.FromItem);
        }
        Good("common_ore", 15, "Items/items_material", "ore1", "111/111", 0, "material", "basic_material");
        Good("advanced_flux_agent", 300, "Items/items_material", "flux_agent_advanced", "11/11", 0, "material");
        Good("black_lamp", 120, "Items/items_sign", "black_lamp", "11/11/11", 0, "protected_property");
        Good("blood_bag", 33, "Items/items_medical", "blood_bag", "11/11/11", 0, "medical");
        Good("blue_blood_bag", 250, "Items/items_medical", "blue_blood_bag", "11/11/11", 0, "medical", "luxury_item");
        Good("box_tampon", 100, "Items/items_amenities", "box_tampon", "111/111/111", 0, "household_good", "luxury_item");
        Good("chemistry_guide", 50, "Items/items_misc", "book2", "11/11/11", 0, "document", "protected_property", "dossier_item");
        Good("chemistry_guide_adv", 100, "Items/items_misc", "book2_2", "11/11/11", 0, "document", "protected_property", "dossier_item");
        Good("common_chemical", 50, "Items/items_material", "chemical1", "111/111", 0, "chemical_supplies");
        Good("common_medical", 40, "Items/items_material", "med1", "111/111", 0, "medical");
        Good("c4_set", 250, "Items/itematlas", "c4", "111/111/111", 3, "weapon", "munition");
        Good("lou_etched_round", 30, "Items/items_sec", "heavy_pistol_ammo", "1", 1, "ammunition");
        Good("flashbang_grenade", 85, "Items/itematlas", "small_flash", "1/1", 2, "weapon", "munition");
        Good("flashlight", 40, "Items/items_misc", "flashlight3", "111", 0, "tool");
        Good("furnace_module_blast", 150, "Items/items_module", "farm_module_l8", "1/1/1/1", 0, "module");
        Good("heavy_pistol_ammo", 30, "Items/items_sec", "heavy_pistol_ammo", "1", 1, "ammunition");
        Good("heavy_pistol_ammo_nl", 24, "Items/items_sec", "heavy_pistol_ammo_nl", "1", 0, "ammunition");
        Good("heavy_pistol_ammo_p", 36, "Items/items_sec", "heavy_pistol_ammo_p", "1", 2, "ammunition");
        Good("shotgun_ammo", 40, "Items/items_sec", "shotgun_ammo", "1/1", 1, "ammunition");
        Good("shotgun_ammo_nl", 34, "Items/items_sec", "shotgun_ammo_nl", "1/1", 0, "ammunition");
        Good("shotgun_ammo_p", 46, "Items/items_sec", "shotgun_ammo_p", "1/1", 2, "ammunition");
        Good("grenade_ammo", 80, "Items/items_sec", "grenade_ammo", "1/1/1", 2, "ammunition");
        Good("grenade_ammo_nl", 60, "Items/items_sec", "grenade_ammo_nl", "1/1/1", 1, "ammunition");
        Good("grenade_ammo_p", 100, "Items/items_sec", "grenade_ammo_p", "1/1/1", 3, "ammunition");
        Good("grenade_ammo_s", 120, "Items/items_sec", "grenade_ammo_s", "1/1/1", 3, "ammunition", "airburst_ammo");
        Good("liquid_luck", 100, "Items/items_misc", "liquid_luck_bottle", "1/1", 0, "water_ration");
        Good("module_bay_expansion_kit", 150, "Items/items_module", "hydro_upgrade_kit", "11/11", 0, "tool");
        Good("module_extractor_advanced", 350, "Items/items_module", "module_extractor_adv", "11/11/11", 0, "tool");
        Good("neuroactive_perfume", 150, "Items/items_amenities", "perfume1", "11/11", 0, "luxury_item");
        Good("nuclear_waste", 0, "Items/items_material", "nuclear_waste", "111/111/111/111", 0, "hazardous_waste");
        Good("phagimycin_pill", 25, "Items/items_medical", "pill1", "1", 0);
        Good("pheromone_perfume", 200, "Items/items_amenities", "perfume2", "11/11", 2, "luxury_item");
        Good("restricted_chemical", 100, "Items/items_material", "chemical2", "111/111", 2, "chemical_supplies");
        Good("rubbing_alcohol", 35, "Items/items_medical", "black_bottle", "1/1", 0, "medical");
        Good("self_refilling_neuroactive_perfume", 1000, "Items/items_misc", "eleanor_perfume", "11/11/11", 0, "luxury_item", "protected_property");
        Good("skincare_cream", 500, "Items/items_amenities", "skincare_cream", "11/11", 0, "luxury_item");
        Good("small_pistol_ammo", 20, "Items/items_sec", "light_pistol_ammo", "1", 1, "ammunition");
        Good("small_pistol_ammo_nl", 14, "Items/items_sec", "light_pistol_ammo_nl", "1", 0, "ammunition");
        Good("small_pistol_ammo_p", 26, "Items/items_sec", "light_pistol_ammo_p", "1", 2, "ammunition");
        Good("smelling_salt", 15, "Items/items_medical", "smelling_salt", "1", 0, "medical");
        Good("smoke_grenade", 60, "Items/itematlas", "small_smoke", "1/1", 2, "weapon", "munition");
        Good("stun_baton", 165, "Items/items_weapons_melee", "stun_baton", "111111", 1, "melee_weapon", "weapon");
        Good("stun_gun", 250, "Items/items_weapons_ranged_energy", "stun_gun", "1111/1111/1100", 0, "weapon", "midline", "gunsmith_supply");
        Good("surgery_tool", 200, "Items/items_tool", "surgery_toolkit", "1111/1111", 0, "medical", "medical_tool");
        Good("tazer", 100, "Items/items_sec", "tazer", "11/11/11", 0, "weapon", "melee_weapon", "gunsmith_supply");
        Good("unlicensed_phagimycin_pill", 5, "Items/items_medical", "pill2", "1", 2, "medical");
        Good("card_brewer", 0, "Items/items_misc", "card_brewer", "11", 0, "document", "protected_property", "dossier_item");
        Good("card_chem", 0, "Items/items_misc", "card_chem", "11", 0, "document", "protected_property", "dossier_item");
        Good("card_pharma", 0, "Items/items_misc", "card_pharma", "11", 0, "document", "protected_property", "dossier_item");
        Good("card_mining", 0, "Items/items_misc", "card_mining", "11", 0, "document", "protected_property", "dossier_item");
        writer.Items.Get(StockItem.Item("module_bay_expansion_kit")).Extend(b => b.Add<IItemTargetTool>(new Machines.ModuleBayKit()));
        writer.Items.Get(StockItem.Item("module_extractor_advanced")).Extend(b => b.Add<IItemTargetTool>(new Machines.AdvancedModuleExtractor()));
        BlackLamp.Attach(writer);
        Perfume.Attach(writer, "neuroactive_perfume", 1, false);
        Perfume.Attach(writer, "pheromone_perfume", 2, false);
        Perfume.Attach(writer, "self_refilling_neuroactive_perfume", 1, true);
    }

    internal static void RegisterProvenance(ItemWriter writer)
    {
        // These goods enter the shop as stolen stock from an authored supplier or loot pool.
        string[] traceable = {
            "birth_control_pill", "box_tampon", "shampoo", "toilet_paper", "toothpaste", "luxury_supply_crate",
            "skincare_cream", "neuroactive_perfume", "pheromone_perfume", "scratcher_stack", "large_purple_injector",
            "portable_water_purifier", "water_filter_adv", "crypto_module_sec", "crypto_module_cmd", "crypto_module_med", "crypto_module_eng", "crypto_module_ser",
            "energy_credit_dis", "energy_credit_breeder", "turbo_booster_adv", "module_programmer", "advanced_flux_agent", "module_extractor_advanced", "module_bay_expansion_kit",
            "system_module_performance", "system_module_efficiancy", "system_module_quality", "system_module_overclock", "system_module_eco",
            "system_module_fineness", "blue_blood_bag", "common_electronic", "small_raw_meat", "common_medical", "common_chemical",
            "restricted_chemical", "module_extractor", "caffeine_pill", "water_filter", "paper_towel", "water_test_container", "water_tablet_container",
            "bandage_item", "hemostatic_bandage_item", "topical_bandage_item", "wine_yeast_red", "galaxy_blend", "energy_drink", "soda_red",
            "nutrifruit", "cat_bar", "li_eat_snackbar", "red_beer", "processed_milk", "processed_juice", "processed_meat", "zerochew", "cup_noodle", "nudka", "beis_icecream",
            "aquascan", "blood_bag", "gun_part", "kitchen_cleaver", "pack_condom", "pink_injector", "raw_meat", "rubbing_alcohol", "salve", "surgery_tool", "wine_superyeast", "wine_yeast"
        };
        foreach (string id in traceable)
            writer.Items.Get(StockItem.Item(id)).Extend(b => b.Add<IStolenGoods>(new ItemProvenance()));
    }
}
