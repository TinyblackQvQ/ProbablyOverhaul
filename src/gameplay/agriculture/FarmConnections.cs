using ProbablyOverhaul.Players;
using System;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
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

/// <summary>Merchandise and services accessible to this shop. Suppliers may grant these independently of a network purchase.</summary>
public sealed class SupplierAccess : IComponent
{
    private static IWritableBaseProperty<bool> Access() => new ModifiableProperty<bool>(false, static (a, b) => a || b);
    public IWritableBaseProperty<bool> Wine { get; } = Access();
    public IWritableBaseProperty<bool> Crops { get; } = Access();
    public IWritableBaseProperty<bool> Livestock { get; } = Access();
    public IWritableBaseProperty<bool> Water { get; } = Access();
    public IWritableBaseProperty<bool> Fish { get; } = Access();
    public IWritableBaseProperty<bool> AdvancedFish { get; } = Access();
    public IWritableBaseProperty<bool> Genetics { get; } = Access();
    public IWritableBaseProperty<bool> Reagents { get; } = Access();
    public IWritableBaseProperty<bool> JacksonExpanded { get; } = Access();
    public IWritableBaseProperty<bool> JacksonSpecialStock { get; } = Access();
    public IWritableBaseProperty<bool> JacksonAdvanced { get; } = Access();
}

public static class SupplierAccessQueries
{
    public static bool Offers(this ShopSession shop, Func<SupplierAccess, bool> eligible) =>
        shop != null && shop.TryGet<SupplierAccess>(out var access) && eligible(access);
}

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
            w.OnShopCreated(shop => shop.Set(new SupplierAccess()));
            void Add(ResourceId id, Func<SupplierAccess, IModifiableProperty<bool>> access, int cost, Action<NetworkUpgradeRewards> grant = null, params ResourceId[] required) =>
                w.Register(new NetworkUpgradeDefinition(id,new DialogueText("NetworkUpgrade","network_"+id.Id.ToUpperInvariant()+"_title"),cost, grant, required,
                    whileHeld: binding => binding.Contribute(access(binding.Shop.Get<SupplierAccess>()), true)));
            Add(Winemaker, static access => access.Wine,200,r =>
            {
                r.Add(Item("wine_yeast"),count:3);
                r.Add(Item("wine_bottle"),count:3);
                r.Add(Item("wine_berry"),berry => berry.Get<IBloomberryFruit>().SetGrade(1,0));
                r.Add(Item("wine_berry"),berry => berry.Get<IBloomberryFruit>().SetGrade(-1,2));
                r.Add(Item("water_ration")); r.Add(Item("magnifier")); r.Add(Item("wine_book"));
            });
            Add(Farmer, static access => access.Crops,350,r =>
            {
                r.Add(Item("hydroponic"), it => OldHydroponic(r.Factory, it, r.Text));
                r.Add(Item("hydroponic_guide")); r.Add(Item("fillerweed_seed"),count:2); r.Add(Item("nutrifruit_seed"),count:3);
                r.Add(Item("nutrient_tablet"),count:2); r.Add(Item("water_ration_small"),count:2);
            });
            Add(Rancher, static access => access.Livestock,750,r =>
            {
                RanchStock(r.Factory,(id,prep) => r.Add(Item(id),prep),false);
                r.Add(Item("processed_meat"),count:3);
            });
            Add(Water, static access => access.Water,300,r =>
            {
                r.Add(Item("water_guide"));
                r.Add(Item("water_test_container"),it => Fill(r.Factory,it.Get<IItemStorageAccess>(),"water_test_strip",10));
                r.Add(Item("water_tablet_container"),it => Fill(r.Factory,it.Get<IItemStorageAccess>(),"water_tablet",9));
                r.Add(Item("water_pitcher")); r.Add(Item("water_filter")); r.Add(Item("sign_water"));
                r.Add(Item("portable_water_purifier"),it => it.Get<IPortablePurifier>().SetRemaining(75));
            });
            Add(Aqua, static access => access.Fish,400,r =>
            {
                r.Add(Item("ras"),it => Install(r.Factory,it,"ras_water_tank"));
                r.Add(Item("tilapia_roe"),Fertilize); r.Add(Item("energy_credit"),HalfCharge);
                r.Add(Item("water_jug"),it => WaterStock.Fill(it,4,startingRust:true));
                r.Add(Item("industrial_fish_feed"),count:2); r.Add(Item("kitchen_knife")); r.Add(Item("marking_pen"));
            },Water);
            Add(AquaII, static access => access.AdvancedFish,1200,r =>
            {
                foreach (bool female in new[] { false,true })
                    r.Add(Item("eel"), it =>
                    {
                        var fish = it.Get<FishStock>();
                        fish.State.Female = female; fish.State.Age = 0;
                        ((IItemValueOverride)it).CustomUnitValue = 100;
                    });
            },Aqua);
            Add(Dna, static access => access.Genetics,1250,r =>
            {
                r.Add(Item("plant_dna_manipulator"),it => MachineInstructions.Install(r.Factory,it));
                r.Add(Item("plant_dna_disk"),count:4); r.Add(Item("gene_scanner"));
            },Farmer);
            Add(Chemist, static access => access.Reagents, 1000, rewards => ChemistryStock(rewards.Factory, (id, prepare) => rewards.Add(Item(id), prepare), false));
            Add(Jackson1, static access => access.JacksonExpanded,400); Add(Jackson2, static access => access.JacksonAdvanced,650,null,Jackson1);
        });

        Supplier(Winemaker, static access => access.Wine.Value,"retired_winemaker","Retired Winemaker",5,shop =>
        {
            Stock(shop,"wine_bottle",4); Stock(shop,"wine_yeast",2);
            for (int i = 0; i < 2; i++) Stock(shop, GameplayRandom.Current.Next(100) < 25 ? "wine_superyeast" : "wine_yeast");
            if (GameplayRandom.Current.Next(100) < 5) Stock(shop,"wine_yeast_infinite");
            Stock(shop,"water_ration",2); Stock(shop,"wine_berry",8);
        }, nextDay:false);
        Supplier(Chemist, static access => access.Reagents.Value, "retired_chemist", "Retired Chemist", 2, shop =>
        {
            Stock(shop, "blender", "heating_plate", "evaporator", "chem_finisher", "common_chemical", "chem_module");
            foreach (var id in new[] { "storage_bay_chem", "restricted_chemical", "chem_scanner", "1ml_dropper", "5ml_dropper", "25ml_cylinder",
                "50ml_cylinder", "100ml_cylinder", "module_extractor", "water_filter", "water_filter", "water_pitcher", "chem_module" })
                if (GameplayRandom.Current.Next(2) == 0) Stock(shop, id);
            foreach (var id in new[] { "evaporator_module_solvent_recovery", "kotton_fabric", "water_filter" })
                if (GameplayRandom.Current.Next(4) != 0) Stock(shop, id);
        });
        Supplier(Farmer, static access => access.Crops.Value,"retired_farmer","Retired Farmer",5,shop =>
        {
            ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("hydroponic"),item => MachineInstructions.Install(shop.ItemFactory,item));
            Stock(shop,"hydroponic_guide","plant_analyser","aquascan","water_filter");
            Stock(shop,"dream_cap_seed",3); Stock(shop,"kotton_seed",3); Stock(shop,"coffee_bean",2);
            Stock(shop,"nutrient_tablet",3); Stock(shop,"fillerweed_seed",2); Stock(shop,"hydroreed_seed",2); Stock(shop,"bloomberry_seed",2);
        });
        Supplier(Rancher, static access => access.Livestock.Value,"retired_rancher","Retired Rancher",5,shop =>
        {
            Stock(shop,"animal_cage","livestock_feed_dispenser","auto_butcher","marking_pen","kitchen_cleaver","labeler_blue","vacuum_robot","serum_red","serum_green","gene_scanner");
            foreach (var sex in new[] { false,true }) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("rat"),it => { it.Get<Rat>().PrepareStock(5,sex,false); ((IItemValueOverride)it).CustomUnitValue = 120; });
        });
        Supplier(Water, static access => access.Water.Value, "retired_water_merchant", "Retired Water Merchant", 3, shop =>
        {
            void Manual(string id) => ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item(id), it => MachineInstructions.Install(shop.ItemFactory, it));
            void Pack(string boxId, string itemId, int count, int chance = 100)
            {
                if (chance < 100 && GameplayRandom.Current.Next(100) >= chance) return;
                ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item(boxId), box => StockItem.Fill(shop.ItemFactory, box.Get<IItemStorageAccess>(), itemId, count));
            }
            Manual("water_purifier");
            Manual("moisture_farm");
            Pack("water_test_container", "water_test_strip", 10);
            Pack("water_test_container", "water_test_strip", 10, 75);
            Pack("water_tablet_container", "water_tablet", 9);
            Pack("water_tablet_container", "water_tablet", 9, 75);
            Stock(shop, "water_filter", 2);
            if (GameplayRandom.Current.Next(100) < 50) Stock(shop, "water_filter");
            Stock(shop, "water_pitcher", "water_tank");
            Manual("evaporator");
            if (GameplayRandom.Current.Next(100) < 15) Stock(shop, "water_filter_adv");
        }, nextDay: false);
        Supplier(Aqua, static access => access.Fish.Value,"retired_aquafarmer","Retired Aquafarmer",2,shop =>
        {
            bool StockEquipment() => !shop.Offers(static access => access.AdvancedFish.Value) || GameplayRandom.Current.Next(100) < 25;
            if (StockEquipment()) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("ras"),it => Install(shop.ItemFactory,it,"ras_water_tank"));
            foreach (var id in new[] { "livestock_feed_dispenser","auto_butcher","marking_pen" })
                if (StockEquipment()) Stock(shop,id);
            Stock(shop,"water_filter","industrial_fish_feed");
            ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("tilapia_roe"),Fertilize);
        });
        void Supplier(ResourceId upgrade, Func<SupplierAccess, bool> available, string id,string title,int weekday,Action<ShopSession> stock,bool nextDay = true)
        {
            new StoryVisit("supplier/"+id,id,title,(shop,_) => available(shop.Get<SupplierAccess>()) &&
                (nextDay && shop.Get<NetworkAccount>().PurchasedYesterday(upgrade) || shop.Day > 0 && shop.Day%7 == weekday),
                (shop,_,_) => new DialogueLine(StoryVisit.Name("name_"+id),StoryVisit.Text("dialog_retired_generic_1"),null,() => stock(shop)),
                trade:new CustomerTrade(supplierMarkupPercent: s => s.Get<RunOpening>().Difficulty?.RetiredSupplierMarkup ?? 15),dismissable:true,recurring:true,
                assemble:visit => visit.Set<IWholesaleOffer>(new WholesaleOffer(15)))
                .Register(plan,id is "retired_rancher" or "retired_winemaker" ? CustomerPortraits.Farmer : id == "retired_water_merchant" ? CustomerPortraits.Citizen : CustomerPortraits.Fixed(id));
        }
        new StoryVisit("supplier/thief","thief","Thief",null,StoryVisit.Lines("name_thief","dialog_thief_",2,(line,shop,_) =>
        {
            if (line != 2) return;
            bool stolenIntroduced = shop.Player.Get<ProbablyOverhaul.Story.StoryFlags>().Get<bool>("tutorial.stolenIntroduced");
            double reputation = shop.Player.Get<PlayerReputation>().ForFaction(new ResourceId("ps","faction","black_market")).Amount;
            double multiplier = reputation >= 100 ? 2.5 : reputation >= 80 ? 1.75 : reputation >= 60 ? 1.5 : reputation >= 40 ? 1.25 : 1;
            void OfferStolen(string id,int chance)
            {
                if (GameplayRandom.Current.NextDouble() * 100 < chance * multiplier)
                    ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item(id),it => {
                        if (stolenIntroduced) it.Get<IStolenGoods>().SetStolen(true);
                        if (it.TryGet<IPlayerItemUse>(out var use) && use is IScratchTicketStack stack)
                            stack.SetSpawnLuck(shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck));
                    });
            }
            OfferStolen("bottled_water_premium",5); OfferStolen("skincare_cream",5);
            OfferStolen("neuroactive_perfume",6); OfferStolen("pheromone_perfume",4);
            OfferStolen("turbo_booster_adv",5); OfferStolen("cmd_keycard",5); OfferStolen("scratcher_stack",15);
            OfferStolen("sec_keycard",10); OfferStolen("med_keycard",15); OfferStolen("eng_keycard",15); OfferStolen("ser_keycard",20);
            OfferStolen("system_module_performance",12); OfferStolen("system_module_efficiancy",12); OfferStolen("system_module_quality",12);
            OfferStolen("system_module_overclock",8); OfferStolen("system_module_eco",8); OfferStolen("system_module_fineness",8);
            OfferStolen("portable_water_purifier",12); OfferStolen("water_filter_adv",12); OfferStolen("large_purple_injector",20);
            if (shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.GuaranteedThiefCrate) || GameplayRandom.Current.NextDouble() * 100 < 30 * multiplier)
            {
                int roll = GameplayRandom.Current.Next(101);
                CrateLoot.Offer(shop, roll switch { <= 20 => "evidence", <= 40 => "medical", <= 60 => "engineering", <= 75 => "security", _ => "service" }, stolenIntroduced);
            }
            OfferStolen("crypto_module_sec",5); OfferStolen("crypto_module_cmd",2); OfferStolen("crypto_module_med",7);
            OfferStolen("crypto_module_eng",7); OfferStolen("crypto_module_ser",10);
            if (!VisitTradeStock.Items(shop.CurrentVisit).Any())
            {
                var common = Item(GameplayRandom.Current.Next(2) == 0 ? "common_chemical" : "common_medical");
                for (int i = 0; i < 3; i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(common, it => { if (stolenIntroduced) it.Get<IStolenGoods>().SetStolen(true); });
            }
        }),trade:new CustomerTrade(),dismissable:true,recurring:true).Register(plan,CustomerPortraits.BlackMarket, revisitDays: 2);
    }

    internal static void OfferManipulator(ShopSession shop) =>
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("plant_dna_manipulator"),it => MachineInstructions.Install(shop.ItemFactory,it));

    private static void OldHydroponic(IItemFactory factory, IGameItem it, Func<string,string,string> text)
    {
        it.CustomName = text("Mechanic","mech_item_old_hydroponic");
        MachineInstructions.Install(factory,it);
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
        run.Player.Get<IPlayerWallet>().Add(-150);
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
            MachineInstructions.Install(factory,it);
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
    internal static void ChemistryStock(IItemFactory factory, Action<string,Action<IGameItem>> give, bool opening)
    {
        void Shabby(IGameItem item) => item.Get<IItemCondition>().SetShabby(true);
        give("blender", Shabby);
        give("heating_plate", Shabby);
        give("evaporator", item =>
        {
            Shabby(item);
            MachineInstructions.Install(factory,item);
            Install(factory,item,"energy_credit",cell => cell.Get<IItemPower>().TrySupply(60));
        });
        give("chem_finisher", Shabby);
        give("chem_scanner", Shabby);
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
        run.Player.Get<IPlayerWallet>().Add(-450); run.Shop.GetLease()?.AdjustWeeklyRent(40);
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
    private static void Fertilize(IGameItem item) => item.Get<FishStock>().State.Fertilized = true;
    private static void HalfCharge(IGameItem cell) => cell.Get<IItemPower>().TrySupply(50);
    private static void Stock(ShopSession shop, params string[] ids) { foreach (var id in ids) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item(id)); }
    private static void Stock(ShopSession shop,string id,int count) { for (int i=0;i<count;i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item(id)); }
}
