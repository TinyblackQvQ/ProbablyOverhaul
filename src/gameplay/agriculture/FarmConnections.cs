using System;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story.Content;
using static ProbablyOverhaul.Gameplay.StockItem;

namespace ProbablyOverhaul.Agriculture;

internal static class FarmConnections
{
    private static ResourceId Upgrade(string name) => new("ps","network_upgrade",name);
    internal static readonly ResourceId Farmer = Upgrade("retired_farmer"), Rancher = Upgrade("retired_rancher"),
        Water = Upgrade("water_trader"), Aqua = Upgrade("aquaculture"), AquaII = Upgrade("aquaculture_ii"), Dna = Upgrade("plant_dna"),
        Winemaker = Upgrade("winemaker"), Jackson1 = Upgrade("jackson1"), Jackson2 = Upgrade("jackson2");

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NetworkUpgrades,w =>
        {
            void Add(ResourceId id, int cost, Action<NetworkUpgradeRewards> grant = null, params ResourceId[] required) =>
                w.Register(new NetworkUpgradeDefinition(id,new DialogueText("NetworkUpgrade","network_"+id.Id.ToUpperInvariant()+"_title"),cost,grant,required));
            Add(Winemaker,200,r =>
            {
                r.Add(Item("wine_yeast"),count:3);
                r.Add(Item("wine_bottle"),count:3);
                r.Add(Item("wine_berry"),berry => berry.Get<IBloomberryFruit>().SetGrade(1,0));
                r.Add(Item("wine_berry"),berry => berry.Get<IBloomberryFruit>().SetGrade(-1,2));
                r.Add(Item("water_ration")); r.Add(Item("magnifier")); r.Add(Item("wine_book"));
            });
            Add(Farmer,350,r =>
            {
                r.Add(Item("hydroponic"), it => OldHydroponic(r.Factory, it, r.Text));
                r.Add(Item("hydroponic_guide")); r.Add(Item("fillerweed_seed"),count:2); r.Add(Item("nutrifruit_seed"),count:3);
                r.Add(Item("nutrient_tablet"),count:2); r.Add(Item("water_ration_small"),count:2);
            });
            Add(Rancher,750,r =>
            {
                RanchStock(r.Factory,(id,prep) => r.Add(Item(id),prep),false);
                r.Add(Item("processed_meat"),count:3);
            });
            Add(Water,300,r =>
            {
                r.Add(Item("water_guide"));
                r.Add(Item("water_test_container"),it => Fill(r.Factory,it.Get<IItemStorageAccess>(),"water_test_strip",10));
                r.Add(Item("water_tablet_container"),it => Fill(r.Factory,it.Get<IItemStorageAccess>(),"water_tablet",9));
                r.Add(Item("water_pitcher")); r.Add(Item("water_filter")); r.Add(Item("sign_water"));
                r.Add(Item("portable_water_purifier"),it => it.Get<IPortablePurifier>().SetRemaining(75));
            });
            Add(Aqua,400,r =>
            {
                r.Add(Item("ras"),it => Install(r.Factory,it,"ras_water_tank"));
                r.Add(Item("tilapia_roe"),Fertilize); r.Add(Item("energy_credit"),HalfCharge);
                r.Add(Item("water_jug"),it => WaterStock.Fill(it,4,startingRust:true));
                r.Add(Item("industrial_fish_feed"),count:2); r.Add(Item("kitchen_knife")); r.Add(Item("marking_pen"));
            },Water);
            Add(AquaII,1200,r =>
            {
                foreach (bool female in new[] { false,true })
                    r.Add(Item("eel"), it =>
                    {
                        var fish = it.Get<FishStock>();
                        fish.State.Female = female; fish.State.Age = 0;
                        ((IItemValueOverride)it).CustomUnitValue = 100;
                    });
            },Aqua);
            Add(Dna,1250,r =>
            {
                r.Add(Item("plant_dna_manipulator"),it => InstallManual(r.Factory,it,"dna_manipulator",r.Text));
                r.Add(Item("plant_dna_disk"),count:4); r.Add(Item("gene_scanner"));
            },Farmer);
            Add(Chemist, 1000, rewards => ChemistryStock((id, prepare) => rewards.Add(Item(id), prepare), false));
            Add(Jackson1,400); Add(Jackson2,650,null,Jackson1);
        });

        Supplier(Winemaker,"retired_winemaker","Retired Winemaker",5,shop =>
        {
            Stock(shop,"wine_bottle",4); Stock(shop,"wine_yeast",2);
            for (int i = 0; i < 2; i++) Stock(shop, GameplayRandom.Current.Next(100) < 25 ? "wine_superyeast" : "wine_yeast");
            if (GameplayRandom.Current.Next(100) < 5) Stock(shop,"wine_yeast_infinite");
            Stock(shop,"water_ration",2); Stock(shop,"wine_berry",8);
        }, nextDay:false);
        Supplier(Chemist, "retired_chemist", "Retired Chemist", 2, shop =>
        {
            Stock(shop, "blender", "heating_plate", "evaporator", "chem_finisher", "common_chemical", "chem_module");
            foreach (var id in new[] { "storage_bay_chem", "restricted_chemical", "chem_scanner", "1ml_dropper", "5ml_dropper", "25ml_cylinder",
                "50ml_cylinder", "100ml_cylinder", "module_extractor", "water_filter", "water_filter", "water_pitcher", "chem_module" })
                if (GameplayRandom.Current.Next(2) == 0) Stock(shop, id);
            foreach (var id in new[] { "evaporator_module_solvent_recovery", "kotton_fabric", "water_filter" })
                if (GameplayRandom.Current.Next(4) != 0) Stock(shop, id);
        });
        Supplier(Farmer,"retired_farmer","Retired Farmer",5,shop =>
        {
            Stock(shop,"hydroponic","hydroponic_guide","plant_analyser","aquascan","water_filter");
            Stock(shop,"dream_cap_seed",3); Stock(shop,"kotton_seed",3); Stock(shop,"coffee_bean",2);
            Stock(shop,"nutrient_tablet",3); Stock(shop,"fillerweed_seed",2); Stock(shop,"hydroreed_seed",2); Stock(shop,"bloomberry_seed",2);
        });
        Supplier(Rancher,"retired_rancher","Retired Rancher",5,shop =>
        {
            Stock(shop,"animal_cage","livestock_feed_dispenser","auto_butcher","marking_pen","kitchen_cleaver","labeler_blue","vacuum_robot","serum_red","serum_green","gene_scanner");
            foreach (var sex in new[] { false,true }) shop.OfferCounterItem(Item("rat"),it => { it.Get<Rat>().PrepareStock(5,sex,false); ((IItemValueOverride)it).CustomUnitValue = 120; });
        });
        Supplier(Aqua,"retired_aquafarmer","Retired Aquafarmer",2,shop =>
        {
            bool StockEquipment() => !shop.Get<NetworkAccount>().HasNetworkUpgrade(AquaII) || GameplayRandom.Current.Next(100) < 25;
            if (StockEquipment()) shop.OfferCounterItem(Item("ras"),it => Install(shop.ItemFactory,it,"ras_water_tank"));
            foreach (var id in new[] { "livestock_feed_dispenser","auto_butcher","marking_pen" })
                if (StockEquipment()) Stock(shop,id);
            Stock(shop,"water_filter","industrial_fish_feed");
            shop.OfferCounterItem(Item("tilapia_roe"),Fertilize);
        });
        void Supplier(ResourceId upgrade,string id,string title,int weekday,Action<ShopSession> stock,bool nextDay = true)
        {
            new StoryVisit("supplier/"+id,id,title,(shop,_) => shop.Get<NetworkAccount>().HasNetworkUpgrade(upgrade) &&
                (nextDay && shop.Get<NetworkAccount>().PurchasedYesterday(upgrade) || shop.Day > 0 && shop.Day%7 == weekday),
                (shop,_,_) => new DialogueLine(StoryVisit.Name("name_"+id),StoryVisit.Text("dialog_retired_generic_1"),null,() => stock(shop)),
                trade:new CustomerTrade { SupplierMarkupPercent = s => s.Difficulty?.RetiredSupplierMarkup ?? 15 },dismissable:true,recurring:true,
                assemble:visit => visit.Set<IWholesaleOffer>(new WholesaleOffer(15)))
                .Register(plan,id is "retired_rancher" or "retired_winemaker" ? CustomerPortraits.Farmer : CustomerPortraits.Fixed(id));
        }
        new StoryVisit("supplier/thief","thief","Thief",null,StoryVisit.Lines("name_thief","dialog_thief_",2,(line,shop,_) =>
        {
            if (line != 2) return;
            bool stolenIntroduced = shop.Player.Get<ProbablyOverhaul.Story.StoryFlags>().Get<bool>("tutorial.stolenIntroduced");
            double reputation = shop.Player.Reputation.ForFaction(new ResourceId("ps","faction","black_market")).Amount;
            double multiplier = reputation >= 100 ? 2.5 : reputation >= 80 ? 1.75 : reputation >= 60 ? 1.5 : reputation >= 40 ? 1.25 : 1;
            void OfferStolen(string id,int chance)
            {
                if (GameplayRandom.Current.NextDouble() * 100 < chance * multiplier)
                    shop.OfferCounterItem(Item(id),it => {
                        if (stolenIntroduced) it.Get<IStolenGoods>().SetStolen(true);
                        if (it.TryGet<IPlayerItemUse>(out var use) && use is WeeklyLotteryContent.ScratchTicketStack stack)
                            stack.SpawnLuck = shop.Player.Properties.Get(ShopPlayerProperties.Luck);
                    });
            }
            OfferStolen("bottled_water_premium",5); OfferStolen("skincare_cream",5);
            OfferStolen("neuroactive_perfume",6); OfferStolen("pheromone_perfume",4);
            OfferStolen("turbo_booster_adv",5); OfferStolen("cmd_keycard",5); OfferStolen("scratcher_stack",15);
            OfferStolen("sec_keycard",10); OfferStolen("med_keycard",15); OfferStolen("eng_keycard",15); OfferStolen("ser_keycard",20);
            OfferStolen("system_module_performance",12); OfferStolen("system_module_efficiancy",12); OfferStolen("system_module_quality",12);
            OfferStolen("system_module_overclock",8); OfferStolen("system_module_eco",8); OfferStolen("system_module_fineness",8);
            OfferStolen("portable_water_purifier",12); OfferStolen("water_filter_adv",12); OfferStolen("large_purple_injector",20);
            if (shop.Player.Properties.GetOrDefault(ShopReputationProperties.GuaranteedThiefCrate) || GameplayRandom.Current.NextDouble() * 100 < 30 * multiplier)
            {
                int roll = GameplayRandom.Current.Next(101);
                CrateLoot.Offer(shop, roll switch { <= 20 => "evidence", <= 40 => "medical", <= 60 => "engineering", <= 75 => "security", _ => "service" }, stolenIntroduced);
            }
            OfferStolen("crypto_module_sec",5); OfferStolen("crypto_module_cmd",2); OfferStolen("crypto_module_med",7);
            OfferStolen("crypto_module_eng",7); OfferStolen("crypto_module_ser",10);
            if (!shop.CustomerStock.Any())
            {
                var common = Item(GameplayRandom.Current.Next(2) == 0 ? "common_chemical" : "common_medical");
                for (int i = 0; i < 3; i++) shop.OfferCounterItem(common, it => { if (stolenIntroduced) it.Get<IStolenGoods>().SetStolen(true); });
            }
        }),trade:new CustomerTrade(),dismissable:true,recurring:true).Register(plan,CustomerPortraits.BlackMarket, revisitDays: 2);
    }

    internal static void OfferManipulator(ShopSession shop) =>
        shop.OfferCounterItem(Item("plant_dna_manipulator"),it => InstallManual(shop.ItemFactory,it,"dna_manipulator",shop.Text));

    private static void OldHydroponic(IItemFactory factory, IGameItem it, Func<string,string,string> text)
    {
        it.CustomName = text("Mechanic","mech_item_old_hydroponic");
        InstallManual(factory,it,"hydroponic",text);
        Install(factory,it,"energy_credit");
        Install(factory,it,"large_bottled_water",b => WaterStock.Fill(b,3));
        Fill(factory,it.Get<IWorkstationAccess>(),"system_module_corrupt",3,module =>
        {
            module.CustomName = text("Mechanic","mech_item_glitched_module");
            module.Get<IConfigurableModuleStats>().SetBaseStats(new ModuleStats(15,-15,0));
            module.Get<IModuleFastening>().Stuck = true;
        });
        Install(factory,it,"system_module_ruined",module => module.Get<IModuleFastening>().Stuck = true);
    }

    internal static void StartHydroponics(GameRun run, IItemFactory factory)
    {
        run.Player.AddCredits(-150);
        run.Shop.GetLease().AdjustWeeklyRent(40);
        void Give(string id, Action<IGameItem> prepare = null) => run.Shop.AddStartingItem(Item(id), prepare: prepare);
        Give("hydroponic_guide");
        Give("hydroponic", it =>
        {
            OldHydroponic(factory, it, run.Shop.Text);
            it.Get<IItemCondition>().SetShabby(true);
        });
        Give("hydroponic", it =>
        {
            it.Get<IItemCondition>().SetShabby(true);
            it.CustomName = run.Shop.Text("Mod", "hydroponic_decrepit");
            InstallManual(factory, it, "hydroponic", run.Shop.Text);
            Install(factory, it, "energy_credit");
            Install(factory, it, "large_bottled_water", water => WaterStock.Fill(water, 3));
            foreach (var id in new[] { "system_module_eco", "system_module_eco", "system_module_ruined", "system_module_ruined" })
                Install(factory, it, id, module => module.Get<IModuleFastening>().Stuck = true);
        });
        for (int i = 0; i < 2; i++) { Give("water_ration_small"); Give("nutrifruit_seed"); Give("fillerweed_seed"); }
        Give("nutrient_tablet_container", box => Fill(factory, box.Storage, "nutrient_tablet", 9));
        run.Shop.Get<NetworkAccount>().GrantNetworkAccess(Farmer);
    }

    internal static readonly ResourceId Chemist = Upgrade("retired_chemist");
    internal static void ChemistryStock(Action<string,Action<IGameItem>> give, bool opening)
    {
        void Shabby(IGameItem item) => item.Get<IItemCondition>().SetShabby(true);
        foreach (var machine in new[] { "blender", "heating_plate", "evaporator", "chem_finisher", "chem_scanner" }) give(machine, Shabby);
        if (opening) { give("smuggler_bay_mini", Shabby); give("50ml_cylinder", null); }
        else give("common_chemical", null);
        foreach (var id in new[] { "1ml_dropper", "5ml_dropper", "25ml_cylinder", "100ml_cylinder", "bottled_water", "bottled_water",
            "coffee_bean", "water_pitcher", "kotton_fabric", "chemistry_guide" }) give(id, null);
    }

    internal static void StartRanch(GameRun run,IItemFactory factory)
    {
        RanchStock(factory,(id,prepare) => run.Shop.AddStartingItem(Item(id),prepare:prepare),true);
        run.Shop.AddStartingItem(Item("serum_green"),prepare:it => it.Get<ILivestockSerum>().SetDoses(2));
        run.Shop.Get<NetworkAccount>().GrantNetworkAccess(Rancher);
    }
    private static void RanchStock(IItemFactory factory,Action<string,Action<IGameItem>> give,bool starting)
    {
        give("animal_cage",it =>
        {
            if (starting) it.Get<IItemCondition>().SetShabby(true);
            Install(factory,it,"livestock_feed_dispenser");
        });
        foreach (int age in new[] { 5,3,1 })
            foreach (bool female in new[] { false,true })
                give("rat",it => it.Get<Rat>().PrepareStock(age,female,starting));
        give("kitchen_cleaver",null); give("labeler_blue",null); give("marking_pen",null);
        for (int i = 0; i < 6; i++) give("nutrifruit",it => it.Get<ISizedProduce>().SetSize(ProduceSize.Small));
    }

    internal static void StartAquaculture(GameRun run,IItemFactory factory)
    {
        run.Player.AddCredits(-450); run.Shop.GetLease()?.AdjustWeeklyRent(40);
        void Give(string id,Action<IGameItem> prepare = null) => run.Shop.AddStartingItem(Item(id),prepare:prepare);
        for (int i = 0; i < 2; i++)
            Give("ras",it =>
            {
                it.Get<IItemCondition>().SetShabby(true);
                Install(factory,it,"ras_water_tank"); Install(factory,it,"energy_credit",HalfCharge);
            });
        foreach (bool female in new[] { false,true })
            Give("tilapia",it =>
            {
                var fish = it.Get<FishStock>();
                fish.State.Female = female; fish.State.Age = fish.Species.Days[4];
                ((IAnimalGrowthShape)it.Shape).CommitStage(4);
            });
        Give("tilapia_roe",Fertilize); Give("industrial_fish_feed"); Give("industrial_fish_feed");
        Give("scrap_metal"); Give("common_electronic"); Give("kitchen_knife"); Give("marking_pen");
        for (int i=0;i<2;i++) Give("water_jug",it => WaterStock.Fill(it,3));
        run.Shop.Get<NetworkAccount>().GrantNetworkAccess(Aqua);
    }
    private static void Install(IItemFactory factory,IGameItem machine,string id,Action<IGameItem> prepare = null) =>
        Fill(factory,machine.Get<IWorkstationAccess>(),id,1,prepare);
    internal static void InstallManual(IItemFactory factory,IGameItem machine,string type,Func<string,string,string> text) =>
        Install(factory,machine,"postit",note =>
        {
            string key = "item_"+type+"_instruction_";
            note.CustomName = text("Item",key+"name");
            note.CustomDescription = text("Item",key+"short")+"\n"+text("Item",key+"flavor");
        });
    private static void Fertilize(IGameItem item) => item.Get<FishStock>().State.Fertilized = true;
    private static void HalfCharge(IGameItem cell) => cell.Get<IItemPower>().TrySupply(50);
    private static void Stock(ShopSession shop, params string[] ids) { foreach (var id in ids) shop.OfferCounterItem(Item(id)); }
    private static void Stock(ShopSession shop,string id,int count) { for (int i=0;i<count;i++) shop.OfferCounterItem(Item(id)); }
}
