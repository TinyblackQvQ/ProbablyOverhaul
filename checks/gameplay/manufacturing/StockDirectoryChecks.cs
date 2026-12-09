using System;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class StockDirectoryChecks
{
    internal static void Run(ContentRegistration content, Action<bool, string> check)
    {
        IGameItem Item(string id) => content.ItemFactory.Create("ps::item/" + id);
        Chemical Matter(string id) => content.Chemicals.Get(ResourceId.Parse("ps::chemical/" + id));
        void Insert(IGameItem machine, IGameItem item)
        {
            var slots = machine.Components.Get<IWorkstationAccess>();
            int slot = slots.FindInput(item);
            if (slot < 0 || !slots.TryPutItem(item, slot)) throw new Exception($"Cannot load {item.Definition.Id} into {machine.Definition.Id}");
        }
        check(content.Chemistry.RecipeCount == 28 && content.Chemicals.Count == 41, "101-rev2 stock chemistry directory");

        using (var player = Player.CreateNew(content.Perks))
        using (var shop = new ShopSession(player, content.ItemFactory))
        {
            var bottle = Item("bottled_water");
            var tank = bottle.Components.Get<ILiquidContainer>();
            tank.SetContents(new GameLiquid(content.Chemicals, components: new[] {
                new ChemicalAmount(Matter("water"), 500000), new ChemicalAmount(Matter("chemical_contaminant"), 50000),
                new ChemicalAmount(Matter("microbe"), 40000) }));
            var tablet = Item("water_tablet");
            shop.Storage.Place(bottle, 0, 0); shop.Storage.Place(tablet, 2, 0);
            check(shop.TryDropOn(ShopArea.Storage, 2, 0, ShopArea.Storage, 0, 0) && tablet.Lifecycle == ItemLifecycle.Destroyed,
                "dose a bottle through the shop");
            check(tank.Contents.GetAmount(Matter("chlorine")) == 15000, "one full dose before reaction");
            ((LiquidContainer)tank).OnFixedUpdate(content.Chemistry.ReactionInterval);
            int floor = (int)((590000 - (long)(15000 * 5.1)) * .007);
            check(tank.Contents.GetAmount(Matter("chemical_contaminant")) == floor &&
                tank.Contents.GetAmount(Matter("microbe")) == 40000 - ((int)(15000 * 5.1) - (50000 - floor)) &&
                tank.Contents.GetAmount(Matter("chlorine")) == 0, "chlorine prioritizes excess chemicals and spends the rest on microbes");
        }

        LiquidReaction React(double temperature, params (string Id, int Amount)[] parts)
        {
            var sample = new LiquidReaction(content.Chemicals);
            foreach (var part in parts) sample.SetAmount(Matter(part.Id), part.Amount);
            sample.Temperature = temperature;
            content.Chemistry.CalculateNext(sample);
            return sample;
        }
        var dry = React(20, ("chlorine", 15000), ("microbe", 20000));
        check(dry.GetAmount(Matter("chlorine")) == 15000 && dry.GetAmount(Matter("microbe")) == 20000, "chlorine requires water");
        var extraction = React(40, ("alcohol", 50000), ("dream_cap_mush", 10000), ("nightmare_cap_mush", 4000));
        check(extraction.GetAmount(Matter("dream_cap_extract")) == 1000 && extraction.GetAmount(Matter("nightmare_extract")) == 1000 &&
            extraction.GetAmount(Matter("plant_matter")) == 2000, "separate mushroom extracts and shared residue");
        var cold = React(50, ("water", 100000), ("dream_cap_extract", 1000), ("lipobond_agent", 250), ("reducing_agent", 1000));
        check(cold.GetAmount(Matter("nomore")) == 60 && cold.GetAmount(Matter("debris")) == 40, "combined stock reagents");
        var warm = React(60, ("dream_cap_extract", 10000), ("dream_cap_mush", 10000),
            ("nightmare_extract", 10000), ("nightmare_cap_mush", 10000));
        check(warm.GetAmount(Matter("dream_cap_extract")) == 10000 && warm.GetAmount(Matter("nightmare_extract")) == 5000 &&
            warm.GetAmount(Matter("plant_matter")) == 2000, "extract and pulp have distinct degradation curves");
        var sediment = React(20, ("base", 1000), ("fat", 2000), ("stabilizing_agent", 500), ("lipobond_agent", 125));
        check(sediment.GetAmount(Matter("debris")) == 1625 && sediment.GetAmount(Matter("fat")) == 1000 &&
            sediment.GetAmount(Matter("base")) == 900, "sedimentation conserves the registered solid residue");
        var hot = React(120, ("water", 50000), ("methylol", 10000), ("reducing_agent", 10000));
        check(hot.GetAmount(Matter("water")) == 47500 && hot.GetAmount(Matter("fanta")) == 150 &&
            hot.GetAmount(Matter("reducing_agent")) == 8875 && hot.Temperature == 100, "thermal conversion followed by latent-heat boiling");
        var evaporated = React(130, ("water", 50), ("fanta", 1000));
        check(evaporated.GetAmount(Matter("water")) == 0 && evaporated.GetAmount(Matter("fanta")) == 980 && evaporated.Temperature > 100, "hot degradation boils trace water cleanly using latent heat");

        // 101-rev2 chemistry & Tier 1/2 parity regressions
        var coffeeAlc = React(50, ("coffee_mush", 1000), ("alcohol", 750));
        check(coffeeAlc.GetAmount(Matter("coffee_mush")) == 800 && coffeeAlc.GetAmount(Matter("caffeine")) == 150 &&
            coffeeAlc.GetAmount(Matter("plant_matter")) == 50, "coffee alcohol extraction processes 20% with 15% solvent slice");
        var coffeeWat = React(80, ("coffee_mush", 1000), ("water", 250));
        check(coffeeWat.GetAmount(Matter("coffee_mush")) == 800 && coffeeWat.GetAmount(Matter("caffeine")) == 25 &&
            coffeeWat.GetAmount(Matter("plant_matter")) == 175, "coffee water extraction processes 20% with 5% solvent slice");
        var sugarPrecip = React(20, ("sugar", 1000), ("acid", 600), ("base", 100));
        check(sugarPrecip.GetAmount(Matter("sugar")) == 900 && sugarPrecip.GetAmount(Matter("debris")) == 100 &&
            sugarPrecip.GetAmount(Matter("acid")) == 400 && sugarPrecip.GetAmount(Matter("base")) == 0,
            "sugar precipitation converts 20% of min(sugar, |acid-base|) into debris before neutralization");

        BlackPowderChecks.Run(content, check);
        string ReadDetails(IGameItem target)
        {
            var lines = new System.Text.StringBuilder();
            ItemInformation.Write(target, ItemInfoView.Details, new InfoCollector(lines));
            return lines.ToString();
        }
        using (var barrel = Item("barrel"))
        using (var intake = Item("intake_hopper"))
        using (var backpack = Item("backpack_medium_military"))
        using (var lining = Item("armor_lining"))
        {
            check(barrel.Definition.DefaultUnitValue == 80, "barrel base value updated to 80");
            check(intake.Definition.DefaultUnitValue == 100, "hopper base value updated to 100");
            check(!ReadDetails(backpack).Contains("200/200", StringComparison.Ordinal), "military backpack suppresses armor condition tooltip");
            check(ReadDetails(lining).Contains("100/100", StringComparison.Ordinal), "armor_lining still displays armor condition tooltip");
            check(ArmorCondition.FormatModifier(3) == "+3" && ArmorCondition.FormatModifier(0) == "0" && ArmorCondition.FormatModifier(-2) == "-2",
                "ArmorCondition.FormatModifier prepends plus sign on positive values");
        }
        var lease = new ShopLease(weeklyRent: 5, dueDay: 7, increaseMultiplier: 1.05f);
        lease.Defer(7);
        check(lease.WeeklyRent == 6, "ShopLease prevents small rent stalling under truncation");
        var microSample = new GameLiquid(content.Chemicals, components: new[] { new ChemicalAmount(Matter("water"), 50) });
        var microDef = new ItemDefinition(new ResourceId("test", "item", "micro_dropper"), ShapeGrid.SingleCell, b =>
        {
            b.Add<ILiquidCapacity>(new LiquidCapacity(100));
            new LiquidContainer(content.Chemistry, microSample, 100).Register(b);
        });
        var microReg = new ItemRegistry();
        microReg.Register(microDef);
        using (var micro = new ItemFactory(microReg).Create(microDef))
            check(ReadDetails(micro).Contains("0.05mL/0.10mL", StringComparison.Ordinal), "sub-1mL liquid containers format with F2");
        check(content.Results.Get(BuiltInFlows.NetworkUpgrades)[ResourceId.Parse("ps::network_upgrade/water_trader")].Price.Value == 350,
            "WaterTrader network upgrade costs 350");
        check(content.Results.Get(OutOfStockSign.Merchants)[ResourceId.Parse("ps::out_of_stock_merchant/retired_junker")].Weekday == 1,
            "Retired Junker weekday moved to Monday (1)");
        check(content.Results.Get(OutOfStockSign.RandomGroups)[ResourceId.Parse("ps::out_of_stock_group/random_medical_seller")].Matches("lowerLevelChemist"),
            "random_medical_seller includes lowerLevelChemist");
        var tradeTerms = new CustomerTrade { AllowsBargaining = false, AllowsBargainingFor = v => v.Data.Value<bool>("done") };
        var mockVisit = new ShopVisit(new ResourceId("ps", "customer", "thief"));
        check(!tradeTerms.AllowsBargainingOn(mockVisit), "AllowsBargainingFor denies bargaining before completion");
        mockVisit.Data["done"] = true;
        check(tradeTerms.AllowsBargainingOn(mockVisit), "AllowsBargainingFor enables bargaining after completion");

        foreach (var entry in new (string Chip, string Product, int Count, bool Metal, bool Cnc)[] {
            ("pistol","printed_gun",1,false,false), ("pistol_double","printed_gun",2,false,false),
            ("makeshift_rds","rds_makeshift",4,false,false), ("makeshift_toy_laser","laser_toy",4,false,false),
            ("internal_springs_improved","internal_springs_improved",4,false,false), ("rds","rds",2,false,false),
            ("laser_sight","laser",2,false,false), ("silencer","silencer",2,false,false),
            ("22_mag","mag_22",2,false,false), ("22_mag_ext","mag_22_ext",2,false,false), ("22_mag_high","mag_22_high",2,false,false),
            ("10_mag","mag_10mm",2,true,false), ("10_mag_ext","mag_10mm_ext",1,true,false), ("10_mag_high","mag_10mm_high",1,true,false),
            ("small_bottle","small_bottled_water",6,false,false), ("handmade_pistol_frame","handmade_pistol_frame",1,true,true),
            ("heavy_handmade_pistol_frame","heavy_handmade_pistol_frame",1,true,true), ("gun_part","gun_part",3,true,true),
            ("box_cutter","box_cutter",3,false,false), ("kitchen_knife","kitchen_knife",4,false,false), ("hatchet","hatchet",4,false,false),
            ("kitchen_cleaver","kitchen_cleaver",4,false,false), ("combat_knife","combat_knife",5,true,false),
            ("combat_machete","combat_machete",3,true,false) })
        {
            using var printer = Item("printer");
            var chip = Item("printer_chip_" + entry.Chip);
            Insert(printer, Item("energy_credit")); Insert(printer, chip);
            var program = chip.Components.Get<IPrintProgram>();
            foreach (var material in program.Materials)
                for (int i = 0; i < material.Count; i++) Insert(printer, content.ItemFactory.Create(material.Item));
            var process = printer.Components.Get<ICheckedItemProcessor>();
            if (entry.Metal)
            {
                check(!process.CheckProcess(ItemProcessTrigger.Overnight).CanRun, entry.Chip + " needs its module");
                Insert(printer, Item("printer_module_metal"));
            }
            if (entry.Cnc) Insert(printer, Item("printer_module_cnc"));
            var job = printer.Components.Get<IPrintJob>();
            int produced = 0;
            for (int cycle = 0; cycle < 20; cycle++)
            {
                printer.Components.Get<IRechargeableMachine>().Recharge(100);
                check(process.ProcessOnce(ItemProcessTrigger.Overnight), entry.Chip + " running");
                var slots = printer.Components.Get<IWorkstationAccess>();
                while (PrinterSlots.Output.ContainsIndex(slots.NextExport()) && slots.TryExportItem(slots.NextExport(), out var result))
                {
                    using (result) check(result.Definition.Id.Id == entry.Product, entry.Chip + " product");
                    produced++;
                }
                if (job.ProductsRemaining == 0) break;
            }
            check(produced == entry.Count, entry.Chip + " batch size");
        }

        using (var player = Player.CreateNew(content.Perks))
        using (var shop = new ShopSession(player, content.ItemFactory))
        {
            var gun = Item("printed_gun"); shop.Storage.Place(gun, 0, 0);
            shop.Storage.Place(Item("rds"), 5, 0); shop.Storage.Place(Item("mag_10mm"), 7, 0);
            var ratings = gun.Components.Get<IEquipmentRatings>();
            check(!shop.TryDropOn(ShopArea.Storage, 7, 0, ShopArea.Storage, 0, 0), "wrong magazine stays in inventory");
            check(shop.TryDropOn(ShopArea.Storage, 5, 0, ShopArea.Storage, 0, 0) && ratings.Rating(EquipmentRating.Accuracy) == 33,
                "fitted sight changes percentage and flat ratings");
            using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(gun));
            check(restored.Components.Get<IEquipmentRatings>().Rating(EquipmentRating.Accuracy) == 33 &&
                restored.Components.Get<IItemContents>().ContainedItems.Single().Definition.Id.Id == "rds", "equipped item save round trip");
            check(shop.TryEject(ShopArea.Storage, 0, 0) && ratings.Rating(EquipmentRating.Accuracy) == 19, "eject restores unmodified rating");
        }

        foreach (var (seed, module, product, expectedArt) in new[] {
            ("nutrifruit_seed", "", "nutrifruit", "nutrifruit_xl"), ("kotton_seed", "", "kotton_fiber", "kotton_plant_l"),
            ("kotton_seed", "farm_module_kotton_loom", "kotton_fabric", "kotton_fabric"),
            ("fillerweed_seed", "farm_module_fillerweed_production", "fillerweed", "fillerweed_s"),
            ("dream_cap_seed", "", "dream_cap", "dream_cap_l"),
            ("dream_cap_seed", "farm_module_smuggler", "dream_cap", "dream_cap_l"),
            ("dream_cap_seed", "farm_module_nightmare_cap", "nightmare_cap", "nightmare_cap"),
            ("dream_cap_seed", "farm_module_dream_cap", "dream_cap", "meal_cap_l") })
        {
            using var farm = Item("hydroponic"); var plant = Item(seed);
            var stats = plant.Components.Get<IItemHydroponicSeed>().Crop;
            var jug = Item("water_jug"); var water = jug.Components.Get<ILiquidContainer>();
            Insert(farm, Item("energy_credit")); Insert(farm, jug); Insert(farm, plant);
            if (module.Length != 0) Insert(farm, Item(module));
            for (int day = 0; day < 25 && plant.Lifecycle == ItemLifecycle.Alive; day++)
            {
                farm.Components.Get<IRechargeableMachine>().Recharge(100);
                water.SetContents(new GameLiquid(content.Chemicals, components: new[] { new ChemicalAmount(Matter("water"), 2000000),
                    new ChemicalAmount(Matter("mineral"), stats.NutrientLevel * 200) }));
                check(farm.Components.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight), seed + " growing");
                if (day == 0 && seed == "dream_cap_seed") check(plant.Components.Get<IContraband>().Level ==
                    (module == "farm_module_smuggler" || module == "farm_module_dream_cap" ? 0 : 1), "live seed restriction after a supplied cycle");
            }
            string Sprite(IGameItem item) => (item.Components.TryGet<IItemSpriteVariant>(out var variant) ? variant.Art :
                item.Components.Get<ShopSpriteReference>()).Id.Id.Split('/').Last();
            var harvest = farm.Components.Get<IItemContents>().ContainedItems.Where(i => i.Definition.Id.Id == product).ToArray();
            check(plant.Lifecycle == ItemLifecycle.Destroyed && harvest.Any(i => Sprite(i) == expectedArt), seed + " harvest " + expectedArt);
            using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(harvest.First(i => Sprite(i) == expectedArt)));
            check(Sprite(restored) == expectedArt, "harvest form survives save " + expectedArt);
            if (expectedArt == "meal_cap_l" || expectedArt == "dream_cap_l")
                check(restored.Components.Get<IContraband>().Level == (expectedArt == "meal_cap_l" ? 0 : 2) &&
                    restored.Categories.Contains(ResourceId.Parse("ps::category/food")) == (expectedArt == "meal_cap_l") &&
                    (restored.Components.Get<IBlendableIngredient>().Composition.GetAmount(Matter("dream_cap_mush")) == 0) ==
                    (expectedArt == "meal_cap_l"), "meal module changes food category and blender yield");
            if (expectedArt == "nutrifruit_xl") check(restored.Components.Get<IItemCalories>().Calories == 960, "ranked nutrition on huge fruit");
        }
    }

    private sealed class InfoCollector : IItemInfoWriter
    {
        private readonly System.Text.StringBuilder output;
        internal InfoCollector(System.Text.StringBuilder output) => this.output = output;
        public void Add(ItemInfoEntry entry) { output.Append(entry.Title).Append(' ').AppendLine(entry.Text); }
    }
}
