using System;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static partial class OccasionalVisitors
{
    private delegate void Declare(string key, Action<ShopVisit> portrait, int lines, int low = 0, int high = 0,
        string buys = "", string sells = "", int discountPercent = 0, int bounty = 0);

    private static void AddVisitors(Declare add)
    {
        add("stationEngineerMinor", CustomerPortraits.Engineer, 7, low: 250, high: 500, buys: "material module node tool");
        add("minerMinor", CustomerPortraits.Miner, 5, low: 100, high: 125, buys: "narcotic");
        add("nurseMinor", CustomerPortraits.Scientist, 4, sells: "pink_injector*2 birth_control_pill*4 common_medical", discountPercent: 33);
        add("nurseMinor2", CustomerPortraits.Scientist, 7, low: 125, high: 125, buys: "medical");
        add("scavWaterMinor", CustomerPortraits.Scavenger, 6, low: 175, high: 175, buys: "water water_ration", sells: "bottled_water");
        add("scavHaul", CustomerPortraits.Scavenger, 9, sells: "common_electronic wire*2 scrap_metal*4", discountPercent: 25);
        add("patrolOfficer", CustomerPortraits.Security, 7, low: 75, high: 75, buys: "treat cigarette_tag");
        add("woundedMan", CustomerPortraits.BlackMarket, 6, low: 100, high: 100, buys: "medical");
        add("upperLevelVisitorMinor", CustomerPortraits.Upper, 11, low: 500, high: 500, buys: "makeshift lowtech processed_food narcotic substance");
        add("minorMerc", CustomerPortraits.Mercenary, 7, low: 300, high: 300, buys: "weapon armor ammunition");
        add("annoyedEngineer", CustomerPortraits.Engineer, 7, low: 80, high: 80, buys: "food water water_ration");
        add("salvagePilot", CustomerPortraits.Pilot, 6, sells: "common_electronic*3 wire*2 scrap_metal*2", discountPercent: 33);
        add("sickLowers", CustomerPortraits.Citizen, 8, low: 100, high: 100, buys: "medical");
        add("lowerLevelElder", CustomerPortraits.Fixed("scavElder"), 7, low: 125, high: 125, buys: "food");
        add("OldScav1", CustomerPortraits.Fixed("scavElder"), 12, low: 0, high: 0, buys: "food brevage household_good water water_ration", sells: "heavy_pistol_ammo*2 heavy_pistol_ammo_p heavy_handmade_pistol");
        add("lover", CustomerPortraits.Scavenger, 9, low: 150, high: 150, buys: "tool weapon medical");
        add("farmerMinor", CustomerPortraits.Farmer, 4, sells: "nutrifruit*8", discountPercent: 25);
        add("lotteryWinnerMinor", CustomerPortraits.Upper, 6, low: 300, high: 300, buys: "food");
        add("peatMinorClient", CustomerPortraits.Scavenger, 6, sells: "processed_meat*6", discountPercent: 25);
        add("conspiracyMinor", CustomerPortraits.Scavenger, 12, low: 88, high: 88, buys: "substance", sells: "glass_shard_shiv*3 pipe_weapon*2", discountPercent: 33);
        add("radioactiveWasteCustomer", CustomerPortraits.Citizen, 2, sells: "nuclear_waste*5");
        add("wanted1", CustomerPortraits.Fixed("wanted1"), 3, sells: "stun_baton glock_receiver sec_keycard", discountPercent: 33, bounty: 300);
        add("wanted2", CustomerPortraits.Fixed("wanted2"), 3, sells: "crowbar raw_meat small_raw_meat*2 fat_meat satchel", discountPercent: 25, bounty: 450);
        add("wanted6", CustomerPortraits.Fixed("wanted6"), 8, sells: "pink_alt_injector*8", discountPercent: 50, bounty: 400);
        add("wanted7", CustomerPortraits.Fixed("wanted7"), 2, sells: "processed_meat*5 processed_milk*5 processed_juice*5", discountPercent: 20, bounty: 125);
        add("wanted8", CustomerPortraits.Fixed("wanted8"), 6, low: 125, high: 175, buys: "food", bounty: 125);
        add("wanted9", CustomerPortraits.Fixed("wanted9"), 3, bounty: 300);
    }
}
