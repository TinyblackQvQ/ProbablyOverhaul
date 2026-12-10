using ProbablyOverhaul.Agriculture;
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Gameplay.StockItem;

namespace ProbablyOverhaul.Story.Content;

internal static class OpeningVisitors
{
    internal static void Register(RegistrationPlan plan)
    {
        OpeningGoods.Register(plan);
        OpeningSuppliers.Configure(plan);
        GeorgioVisits.Register(plan);
        CharacterConclusions.Register(plan);
        FactionVisitors.Register(plan);
        new StoryVisit("opening/wanted_notice", "wanted_intro", "Officer Lun", null,
            StoryVisit.Lines("name_officer_lun", "dialog_sec_wanted_intro_", 12, (line, shop, _) =>
            {
                if (line == 5) shop.GiveCounterItem(Item("wanted_paper"), ShopArea.FrontCounter, nearCenter: true);
            })).Register(plan, CustomerPortraits.Fixed("officer_lun"));
        new StoryVisit("opening/odin", "wanted4", "Odin", null,
            StoryVisit.Lines("name_odin", "dialog_wanted4_", 8),
            onEnd: (shop, _) =>
            {
                shop.GiveCounterItem(Item("card_rev"), ShopArea.FrontCounter, nearCenter: true);
                shop.Player.Get<StoryFlags>().Set("odin.available", true);
            }, dismissable: true, assemble: visit => WantedEncounters.Odin(visit,300))
            .Register(plan, CustomerPortraits.Fixed("wanted4"));
        Seller("junker2", "Junker", "name_junker", "dialog_junker_sell_", 3, 33,
            "scrap_metal", "scrap_metal", "scrap_metal", "common_electronic", "wire", "wire");
        Seller("food_scav_story2", "Scavenger", "name_scavenger", "dialog_story_food_seller2_", 2, 15,
            "processed_meat", "processed_meat", "processed_meat", "processed_meat", "processed_meat", "processed_meat");
        Mentor("mentorAfterhours", "name_mentor", "dialog_mentor_afterhours_", 7, "afterhours", "tutorial.afterhoursIntroduced",
            "topical_bandage_item", "fanny_pack");
        Mentor("mentor_visual_inspection", "name_the_mentor", "dialog_mentor_visual_", 11, "visual_inspection", "tutorial.visualInspectionIntroduced",
            "cigarette_guide", "cigarette_color", "magnifier");
        new StoryVisit("opening/cigarette_vendor", "story_cigarette_vendor", "Scavenger", null,
            StoryVisit.Lines("name_scavenger", "dialog_story_cig_vendor_", 3, (line, shop, _) =>
            {
                if (line == 3) shop.OfferCounterItem(Item("packet_red_cigarette"), it => it.Get<ICigaretteMarkings>().SetMarks(1, 2, 0, 0, true), nearCenter: true);
            }), trade: new CustomerTrade(), dismissable: true).Register(plan, CustomerPortraits.Scavenger);

        IItemRegistry items = null;
        IItemFactory factory = null;
        IItemLootTable packedFood = null;
        plan.OnRegister(BuiltInFlows.StoryEvents, (writer, results) =>
        {
            factory = writer.Registration.ItemFactory;
            items = results.Get(BuiltInFlows.Items);
            packedFood = results.Get(ShopLoot.Tables)[ShopLoot.PackedFood];
        });
        new StoryVisit("opening/general_scavenger", "scavGeneral", "Scavenger", null, (shop, _, key) =>
        {
            var data = shop.CurrentVisit.Data;
            var who = StoryVisit.Name("name_scavenger");
            if (key == "1") return new DialogueLine(who, StoryVisit.Text("dialog_scav_greet_" + data["greeting"]), "2");
            return new DialogueLine(who, StoryVisit.Text("dialog_scav_offer_" + data["offer"]), leave: () => OfferScavengerStock(shop, items, factory, packedFood));
        }, trade: new CustomerTrade(), dismissable: true, recurring: true, assemble: visit =>
        {
            var data = visit.Data;
            data["greeting"] ??= GameplayRandom.Current.Next(1, 11);
            data["offer"] ??= GameplayRandom.Current.Next(1, 11);
            data["discount"] ??= GameplayRandom.Current.Next(15, 26);
            visit.Set<IWholesaleOffer>(new WholesaleOffer((int)data["discount"]));
        }).Register(plan, CustomerPortraits.Scavenger);

        void Seller(string id, string label, string speaker, string prefix, int count, int discount, params string[] stock)
        {
            new StoryVisit("opening/" + id, id, label, null, StoryVisit.Lines(speaker, prefix, count, (line, shop, _) =>
            {
                if (line == count) foreach (var name in stock) shop.OfferCounterItem(Item(name));
            }), trade: new CustomerTrade(), dismissable: true,
                assemble: visit => visit.Set<IWholesaleOffer>(new WholesaleOffer(discount))).Register(plan, CustomerPortraits.Scavenger);
        }

        void Mentor(string id, string speaker, string prefix, int count, string topic, string flag, params string[] gifts)
        {
            new StoryVisit("opening/" + id, id, "Mentor", null, StoryVisit.Lines(speaker, prefix, count), onEnd: (shop, _) =>
            {
                if (flag != "tutorial.visualInspectionIntroduced" || Perks.SpecialistRules.CanInspectVisually(shop))
                    shop.Player.Get<StoryFlags>().Set(flag, true);
                ShopStoryContent.GiveMentorPage(shop, topic);
                foreach (var name in gifts) shop.GiveCounterItem(Item(name), ShopArea.FrontCounter);
            }).Register(plan, CustomerPortraits.Fixed("mentor"));
        }
    }

    // Each entry in the REV13 assortment rolls independently, including repeats.
    // Suppliers only offer usable definitions from the published item registry.
    private static readonly (string Item, int Chance, int Rolls)[] Goods = {
        ("processed_cheese", 8, 1), ("screwdriver", 20, 1), ("welder", 10, 1), ("crowbar", 10, 1), ("wire_cutter", 15, 1),
        ("printer_plastic", 15, 3), ("glass_cullet", 15, 3), ("water_ration_small", 15, 2), ("kotton_fabric", 15, 1),
        ("pink_injector", 20, 1), ("flux_agent", 10, 1), ("common_electronic", 80, 1), ("wire", 15, 2),
        ("toilet_paper", 15, 1), ("toothpaste", 15, 1), ("shampoo", 15, 1), ("birth_control_pill", 5, 3),
        ("box_tampon", 5, 1), ("water_pitcher", 10, 1), ("nudka", 5, 1), ("common_medical", 25, 1),
        ("common_chemical", 25, 2), ("scratcher", 20, 1), ("pure_white_injector", 10, 1), ("rubbing_alcohol", 10, 1),
        ("smelling_salt", 10, 1), ("hemostatic_bandage_item", 40, 1), ("surgery_tool", 5, 1)
    };
    internal static void OfferScavengerStock(ShopSession shop, IItemRegistry items, IItemFactory factory, IItemLootTable packedFood)
    {
        bool any = false;
        void Roll(string id, int chance, int count = 1, Action<IGameItem> prepare = null)
        {
            var key = Item(id);
            if (!items.TryGet(key, out _)) return;
            for (int i = 0; i < count; i++)
                if (GameplayRandom.Current.Next(100) < chance)
                    any |= shop.OfferCounterItem(key, prepare);
        }
        for (int i = 0; i < 4; i++)
        {
            if (GameplayRandom.Current.Next(100) >= (i == 3 ? 25 : 15)) continue;
            var food = packedFood.Roll(new ItemLootContext(factory, GameplayRandom.Current, shop.Day, shop.SkipIntro, shop.Player.Properties.Get(ShopPlayerProperties.Luck)));
            if (food == null) continue;
            try { any |= shop.OfferCounterItem(food); }
            finally { if (food.Lifecycle == ItemLifecycle.Alive && !food.IsHeld()) food.Destroy(); }
        }
        foreach (var entry in Goods) Roll(entry.Item, entry.Chance, entry.Rolls);
        var flags = shop.Player.Get<StoryFlags>();
        if (!OutOfStockSign.IsInspectableKindTurnedAway(shop, OutOfStockSign.InspectableCigarette))
            Roll("packet_red_cigarette", 15, 2, it => RandomPacket(it.Get<ICigaretteMarkings>(), flags.Get<bool>("tutorial.visualInspectionIntroduced")));
        if (flags.Get<bool>(InspectionSupplies.InjectorsIntroduced) &&
            !OutOfStockSign.IsInspectableKindTurnedAway(shop, OutOfStockSign.InspectableInjector))
            Roll("large_purple_injector",20,prepare:Immunivax.RandomOffer);
        Roll("water_test_container", 20, prepare: it => Fill(factory, it.Get<IItemStorageAccess>(), "water_test_strip", 10));
        Roll("water_tablet_container", 20, prepare: it => Fill(factory, it.Get<IItemStorageAccess>(), "water_tablet", 9));
        if (shop.Day >= 7)
        {
            Roll("kitchen_knife", 8); Roll("combat_knife", 5); Roll("box_cutter", 8);
            Roll("kitchen_cleaver", 5); Roll("pipe_weapon", 12); Roll("hatchet", 8);
        }
        if (shop.Day >= 10)
        {
            Roll("system_module_corrupt", 15, 2);
            Roll("system_module_performance", 5); Roll("system_module_efficiancy", 5); Roll("system_module_quality", 5);
            Roll("system_module_ruined", 15); Roll("module_extractor", 10);
        }
        Roll("energy_credit", 25, prepare: it => it.Get<IItemPower>().TrySupply(100 - GameplayRandom.Current.Next(20, 81)));
        Roll("water_filter", 15);
        Roll("water_filter", 15, prepare: it =>
        {
            if (it.TryGet<IWaterFilterWear>(out var filter)) filter.SetRemaining(GameplayRandom.Current.Next(50, 101));
        });
        Roll("portable_water_purifier", 8, prepare: it => it.Get<IPortablePurifier>().SetRemaining(GameplayRandom.Current.Next(15, 51)));
        bool farmer = shop.Offers(static access => access.Crops.Value), winemaker = shop.Offers(static access => access.Wine.Value);
        if (farmer && GameplayRandom.Current.Next(100) < 15)
        {
            Roll("kotton_seed", 100, 2); Roll("kotton_seed", 50);
            Roll("nutrifruit_seed_packet", 15, prepare: it => Fill(factory, it.Storage, "nutrifruit_seed", 9));
        }
        if (farmer && winemaker && GameplayRandom.Current.Next(100) < 15) Roll("bloomberry_seed", 100, 2);
        if (winemaker) { Roll("wine_bottle", 50, 2); Roll("wine_yeast", 50, 2); }
        if (!any) shop.OfferCounterItem(Item("nutrifruit"));
    }

    internal static void RandomPacket(ICigaretteMarkings packet, bool introduced)
    {
        var rng = GameplayRandom.Current;
        int roll = rng.Next(101);
        bool genuine = introduced ? roll > 60 : roll <= 30;
        bool claim = introduced ? roll > 20 && roll <= 90 : genuine;
        int seal = 0, logo = 0, lettering = 0, box = 0;
        while (!genuine && (seal | logo | lettering | box) == 0)
        {
            if (rng.Next(100) < 10) seal = rng.Next(2) == 0 ? 1 : -1;
            if (rng.Next(100) < 20) { logo = rng.Next(5); if (logo == 0) logo = -1; }
            if (rng.Next(100) < 30) { lettering = rng.Next(8); if (lettering == 0) lettering = -1; }
            if (rng.Next(100) < 20) box = rng.Next(1, 5);
        }
        packet.SetMarks(seal, logo, lettering, box, claim);
    }
}
