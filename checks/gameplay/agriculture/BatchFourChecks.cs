using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using System;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static class BatchFourChecks
{
    private sealed class ExternalAddiction : ProbablyOverhaul.Nutrition.ITreatableAddiction
    {
        public bool TryTreat(ProbablyOverhaul.Players.Player player)
        {
            player.Get<ProbablyOverhaul.Nutrition.TreatableAddictions>().Unregister(this);
            return true;
        }
    }
    private sealed class TooltipRows : System.Collections.Generic.List<string>, IItemInfoWriter
    {
        public void Add(ItemInfoEntry entry) => Add(entry.Text);
        public static TooltipRows Read(IGameItem item)
        {
            var rows = new TooltipRows();
            ItemInformation.Write(item,ItemInfoView.Details,rows);
            return rows;
        }
    }
    private sealed class PrecisionPower : IMachineModule, ISharableComponent
    {
        public ModuleStats BaseStats => new(300,100,1000);
        public ModuleStats Contribution => BaseStats;
    }
    internal static void Run(ContentRegistration content, ItemRuntimeContext runtime, Action<bool,string> check)
    {
        var factory = content.ItemFactory;
        IGameItem Item(string name) => factory.Create("ps::item/"+name);
        var genes = content.Results.Get(AgricultureFlows.PlantGenes);
        content.Texts.ForSource("ps").Register(content.Texts.Locale, new System.Collections.Generic.Dictionary<string,string> {
            ["plant_gene/unappetizing:name"] = "conflicting-gene",
            ["localization/Mechanic:mech_dna_effect_sell_price"] = "sale({0})",
            ["localization/Mechanic:mech_dna_trait_complexity"] = "cost({0})",
            ["localization/Mechanic:mech_dna_block_both_filters"] = "incompatible-filters",
            ["localization/Mechanic:mech_machine_required_work"] = "work",
            ["item/plant_dna_manipulator:chance"] = "chance:{0}"
        });
        var gene = genes[ResourceId.Parse("ps::plant_gene/fast_grower")];
        bool Cycle(IGameItem machine) => machine.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
        using (var seed = Item("fillerweed_seed"))
        using (var produce = Item("fillerweed"))
        using (var neutralizer = Item("farm_module_dream_cap"))
        using (var converter = Item("farm_module_nightmare_cap"))
        {
            var host = seed.Get<IPlantGeneHost>();
            IPlantGene Gene(string name) => genes[ResourceId.Parse("ps::plant_gene/" + name)];
            foreach (var trait in host.Traits.ToArray()) host.SetRank(trait.Gene,0);
            host.SetRank(Gene("sparse"),1);
            host.SetRank(Gene("drought_resistant"),1);
            host.SetRank(Gene("delicious"),1);
            host.SetRank(Gene("production_dream_cap_mush"),1);
            host.SetRank(Gene("production_caffeine"),1);
            var crop = seed.Get<IItemHydroponicSeed>();
            check(crop.Crop.HarvestCount < crop.BaseCrop.HarvestCount && crop.Crop.WaterPerNight < crop.BaseCrop.WaterPerNight,
                "sparse and drought resistance affect the seed's actual crop");
            var liquid = produce.Get<ProbablyOverhaul.Chemistry.IBlendableIngredient>().Composition.Catalog;
            var water = liquid.Get(ResourceId.Parse("ps::chemical/water"));
            var sample = new ProbablyOverhaul.Chemistry.LiquidReaction(liquid);
            sample.SetAmount(water, 100000);
            host.SetRank(Gene("polluting"),1);
            seed.Get<IPlantWaterTreatment>().Treat(sample);
            check(sample.GetAmount(water) == 99900 && sample.Volume == 100000 &&
                sample.GetAmount(liquid.Get(ResourceId.Parse("ps::chemical/microbe"))) == 35,
                "one growth treatment conserves water and creates REV13's three contaminant shares");
            check(produce.UnitValue == 9,"native unappetizing fillerweed is worth 9 credits");
            produce.Get<IHarvestedPlantTraits>().Inherit(host);
            var ingredient = produce.Get<ProbablyOverhaul.Chemistry.IBlendableIngredient>();
            var formula = ingredient.Composition;
            var dream = formula.Catalog.Get(ResourceId.Parse("ps::chemical/dream_cap_mush"));
            var nightmare = formula.Catalog.Get(ResourceId.Parse("ps::chemical/nightmare_cap_mush"));
            var caffeine = formula.Catalog.Get(ResourceId.Parse("ps::chemical/caffeine"));
            check(produce.UnitValue == 13 && formula.GetAmount(dream) == 2000 && formula.GetAmount(caffeine) == 2000 &&
                produce.Get<IContraband>().Level == 2,"harvested fillerweed expresses taste, both infusions and the legal restriction");
            produce.Get<IHarvestInfusedProduce>().Apply(converter.Get<IHarvestInfusionTreatment>());
            check(ingredient.Composition.GetAmount(nightmare) == 2000 && ingredient.Composition.GetAmount(dream) == 0,
                "nightmare module converts the infused substance on an ordinary crop");
            produce.Get<IHarvestInfusedProduce>().Apply(neutralizer.Get<IHarvestInfusionTreatment>());
            using var restored = factory.Restore(factory.Save(produce));
            var blend = restored.Get<ProbablyOverhaul.Chemistry.IBlendableIngredient>().Composition;
            check(restored.UnitValue == 13 && blend.GetAmount(caffeine) == 2000 && blend.GetAmount(nightmare) == 0 &&
                blend.GetAmount(dream) == 0 && restored.Get<IContraband>().Level == 0,"neutralizer dominates conversion and leaves caffeine intact on restore");
        }
        using (var disk = Item("plant_dna_disk"))
        {
            var taste = genes[ResourceId.Parse("ps::plant_gene/delicious")];
            check(disk.Get<IPlantDnaDisk>().TryWrite(taste,2,2),"write a rank II trait");
            var lines = TooltipRows.Read(disk);
            var bonus = Math.Round(((IPlantAttributeGene)taste).Percent(PlantAttribute.Taste,2));
            check(lines.Any(line => line.EndsWith(" II")) && lines.Contains($"sale({bonus:+0;-0;0}%)") &&
                lines.Any(line => line.Contains("conflicting-gene")) && lines.Contains($"cost({taste.Complexity:+0;-0;+0})"),
                "the disk describes its rank, ranked price contribution, complexity and conflicting gene");
        }
        using (var dna = Item("plant_dna_manipulator"))
        {
            var slots = dna.Get<IWorkstationAccess>();
            using var boost = factory.Create(new ItemDefinition(ResourceId.Parse("fixture::item/module"),ShapeGrid.SingleCell,
                b => b.Add<IMachineModule>(new PrecisionPower())));
            var battery = Item("energy_credit"); var disk = Item("plant_dna_disk"); var sample = Item("nutrifruit_seed");
            var recorded = disk.Get<IPlantDnaDisk>();
            var genome = sample.Get<IPlantGeneHost>();
            foreach (var t in genome.Traits.ToArray()) genome.SetRank(t.Gene,0);
            genome.SetRank(gene,1);
            check(slots.TryPutItem(boost,slots.FindInput(boost)) && slots.TryPutItem(sample,37) && slots.TryPutItem(disk,38) &&
                !Cycle(dna) && recorded.Gene == null && slots.TryPutItem(battery,0),"DNA extraction requires power");
            for (int i=0;i<15 && sample.Lifecycle == ItemLifecycle.Alive;i++) check(Cycle(dna),"extract cycle");
            check(recorded.Gene == gene && recorded.Uses == 1 && sample.Lifecycle == ItemLifecycle.Destroyed &&
                slots.GetSlot(40).Item == disk,"successful extraction consumes the seed and ejects the disk");
            check(!recorded.TryWrite(genes[ResourceId.Parse("ps::plant_gene/slow_grower")],1,1),"a disk cannot be overwritten with another trait");
            var second = Item("nutrifruit_seed"); second.Get<IPlantGeneHost>().SetRank(gene,1);
            check(slots.TryPutItem(second,37) && slots.TryPutItem(disk,38),"refill an existing trait disk");
            for (int i=0;i<20 && second.Lifecycle == ItemLifecycle.Alive;i++) check(Cycle(dna),"refill cycle");
            check(recorded.Uses == 2,"same trait increases disk uses");
            var target = Item("nutrifruit_seed");
            foreach (var t in target.Get<IPlantGeneHost>().Traits.ToArray()) target.Get<IPlantGeneHost>().SetRank(t.Gene,0);
            dna.Get<IPlantDnaManipulator>().SetKeepDisk(true);
            check(slots.TryPutItem(target,37) && slots.TryPutItem(disk,36),"insert recorded disk in the application socket");
            for (int i=0;i<30 && disk.Lifecycle == ItemLifecycle.Alive;i++) check(Cycle(dna),"apply cycle");
            check(disk.Lifecycle == ItemLifecycle.Destroyed && target.Get<IPlantGeneHost>().Rank(gene) == 2 &&
                target.Get<IPlantGeneHost>().Heat == 2*(2+Math.Abs(gene.Complexity)),"last successful application destroys the disk and leaves the edited seed");
        }
        using (var machine = Item("plant_dna_manipulator"))
        using (var owner = ProbablyOverhaul.Players.Player.CreateNew(content.Perks))
        using (var shop = new ShopSession(owner,factory))
        {
            shop.Mount(runtime);
            var slots = machine.Get<IWorkstationAccess>();
            int Install(IGameItem module)
            {
                for (int rotation = 0; rotation < 2; rotation++)
                    for (int index = 1; index <= 35; index++)
                        if (slots.TryPutItem(module,index,rotation)) return index;
                throw new InvalidOperationException("No room for " + module.DisplayName);
            }
            var seed = Item("nutrifruit_seed");
            var genome = seed.Get<IPlantGeneHost>();
            foreach (var trait in genome.Traits.ToArray()) genome.SetRank(trait.Gene,0);
            genome.SetRank(gene,2);
            var battery = Item("energy_credit");
            var blank = Item("plant_dna_disk");
            check(slots.TryPutItem(seed,37) && slots.TryPutItem(blank,38) && slots.TryPutItem(battery,0),"load a fresh extraction");
            var charge = battery.Get<IItemPower>();
            int filter = Install(Item("dna_manipulator_module_negative_filter"));
            check(!Cycle(machine) && charge.CanSupply(100),"negative filter cannot extract the only positive trait or spend a charge");
            int positive = Install(Item("dna_manipulator_module_positive_filter"));
            var blocked = TooltipRows.Read(machine);
            check(blocked.Any(line => line.Contains("incompatible-filters")) && !Cycle(machine) && charge.CanSupply(100),
                "preview and execution agree that opposing filters block extraction without drawing power");
            check(slots.TryExportItem(filter,out var removed),"idle negative filter can be removed");
            removed.Destroy();
            check(slots.TryExportItem(positive,out removed),"idle positive filter can be removed");
            removed.Destroy();
            var precision = Item("dna_manipulator_module_precision");
            var source = Item("plant_dna_disk");
            shop.RestoreItem(precision);
            shop.RestoreItem(source);
            var program = precision.Get<IItemTargetTool>();
            check(!program.CanUseOn(source) && source.Get<IPlantDnaDisk>().TryWrite(gene,1,1) && program.TryUseOn(source) &&
                precision.Get<IPlantDnaModule>().SelectedGene == gene,"an owned precision module learns the selected disk trait");
            check(shop.Counter.Export(precision),"remove programmed module from the counter");
            Install(precision);
            Install(Item("dna_manipulator_module_stabilizer"));
            Install(factory.Create(new ItemDefinition(ResourceId.Parse("fixture::item/quality"),ShapeGrid.SingleCell,
                b => b.Add<IMachineModule>(new PrecisionPower()))));
            genome.SetRank(genes[ResourceId.Parse("ps::plant_gene/slow_grower")],1);
            var planned = TooltipRows.Read(machine);
            check(planned.Any(line => line.StartsWith("work ") && int.TryParse(line.Substring(5), out var work) && work > 0) &&
                planned.Any(line => line.StartsWith("chance:") && int.TryParse(line.Substring(7), out var chance) && chance is > 0 and <= 100) &&
                charge.CanSupply(100), "idle preview estimates work and chance without starting the job");
            var disk = blank.Get<IPlantDnaDisk>();
            for (int i = 0; i < 20 && disk.Gene == null; i++) check(Cycle(machine),"precision extraction makes progress");
            check(disk.Gene == gene && seed.Lifecycle == ItemLifecycle.Alive && genome.Rank(gene) == 1 &&
                genome.Heat == 2 + Math.Abs(gene.Complexity),"stabilized precision extraction takes only the selected rank and heats the surviving seed");
        }
        using (var machine = Item("desequencer"))
        {
            var slots = machine.Get<IWorkstationAccess>();
            var input = Item("blank_keycard");
            check(slots.TryPutItem(input,37) && slots.TryPutItem(Item("energy_credit"),0) && !Cycle(machine) &&
                slots.TryPutItem(Item("crypto_module_sec"),36) && Cycle(machine),"keycard machine starts with a powered program and card");
            check(!slots.TryExportItem(37,out _) && input.Get<IItemSpriteVariant>().Art.Id.Id.EndsWith("blank_card_wip") &&
                !string.IsNullOrEmpty(input.CustomDescription),"the working card is locked and shows its writing progress");
            check(slots.TryExportItem(36,out var chip),"the chip remains removable");
            chip.Destroy();
            using var copy = factory.Restore(factory.Save(machine));
            var loaded = copy.Get<IWorkstationAccess>();
            check(loaded.TryPutItem(Item("crypto_module_eng"),36),"replace the chip between cycles");
            for (int i=0;i<5 && loaded.GetSlot(38).Item == null;i++) check(Cycle(copy),"resume keycard operation");
            check(loaded.GetSlot(38).Item?.Definition.Id.Id == "sec_keycard" && loaded.GetSlot(37).Item == null &&
                loaded.GetSlot(36).Item.Definition.Id.Id == "crypto_module_eng","card uses the program captured at start");

        }
        using (var machine = Item("desequencer"))
        {
            var slots = machine.Get<IWorkstationAccess>();
            var boost = factory.Create(new ItemDefinition(ResourceId.Parse("fixture::item/fast_writer"),ShapeGrid.SingleCell,
                b => b.Add<IMachineModule>(new PrecisionPower())));
            check(slots.TryPutItem(boost,slots.FindInput(boost)) && slots.TryPutItem(Item("crypto_module_ser"),36) &&
                slots.TryPutItem(Item("blank_keycard"),37) && slots.TryPutItem(Item("energy_credit"),0) && Cycle(machine) &&
                slots.GetSlot(38).Item?.Definition.Id.Id == "ser_keycard","a fast enough writer delivers on its first powered cycle");
        }
        GameRun Start(string scenario, params string[] perks) => GameRun.Create(new NewGameRequest(
            content.NewGame.GetScenario(ResourceId.Parse("ps::scenario/"+scenario)),content.NewGame.GetDifficulty(ResourceId.Parse("ps::difficulty/normal")),
            perks.Select(p => ResourceId.Parse("ps::perk/"+p)).ToArray(),Array.Empty<ResourceId>()),content);
        using (var ranch = Start("rancher"))
        {
            var shop = ranch.Shop; ranch.Mount(runtime); shop.Mount(runtime);
            var rat = ranch.Player.Inventory.Placed.First(p => p.Item.Definition.Id.Id == "rat").Item;
            var green = ranch.Player.Inventory.Placed.Single(p => p.Item.Definition.Id.Id == "serum_green").Item;
            var immunity = rat.Get<IAnimalGeneHost>(); immunity.TryGetTrait(Rat.Immunity,out var trait);
            float natural = trait.Value;
            check(shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Rancher) && green.Get<ILivestockSerum>().Doses == 2 &&
                green.Get<IItemTargetTool>().TryUseOn(rat) && trait.Value > natural,"starting two-dose serum applies the live immunity effect");
            var red = Item("serum_red"); shop.RestoreItem(red);
            check(red.Get<IItemTargetTool>().TryUseOn(rat) && Math.Abs(trait.Value/natural-1.35f)<.001,"independent drug effects combine");
            var body = rat.Get<IAnimalIngester>();
            var outside = new object();
            int previousInfo = rat.Components.InformationVersion;
            trait.TemporaryPercent.SetModifier(outside, .1f);
            check(rat.Components.InformationVersion != previousInfo && Math.Abs(trait.Value/natural-1.45f)<.001,
                "external effect changes the displayed trait independently of both active doses");
            using (var copy = factory.Restore(factory.Save(rat)))
            {
                copy.Get<IAnimalGeneHost>().TryGetTrait(Rat.Immunity, out var copiedTrait);
                check(Math.Abs(copiedTrait.Value/natural-1.35f)<.001, "restore derives both serum contributions from saved doses exactly once");
            }
            shop.Get<IShopNightCycle>().ProcessNight();
            check(body.Amount(green.Get<ILivestockSerum>().Drug) == 15 && body.Amount(red.Get<ILivestockSerum>().Drug) == 15,
                "the live overnight animal simulation metabolizes each dose once");
            for (int i=0;i<3;i++) body.AdvanceDay();
            check(Math.Abs(trait.Value/natural-1.1f)<.001 && green.Get<ILivestockSerum>().Doses == 1,
                "expired doses remove only their own modifiers");
            trait.TemporaryPercent.RemoveModifier(outside);
            check(trait.Value == natural, "withdrawing the last source restores the unmodified trait");
            var refill = Item("serum_green"); shop.RestoreItem(refill);
            check(refill.Get<IItemTargetTool>().TryUseOn(green) && green.Get<ILivestockSerum>().Doses == 10 && refill.Get<ILivestockSerum>().Doses == 1,
                "owned identical vials transfer only the available doses");
        }
        using (var aqua = Start("aquafarmer"))
            check(aqua.Shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Aqua) && aqua.Player.Inventory.Placed.Count(p => p.Item.Definition.Id.Id == "ras") == 2 &&
                aqua.Player.Inventory.Placed.Any(p => p.Item.Definition.Id.Id == "marking_pen"),"aquaculture opening assembles equipment and pen");
        using (var run = Start("apprentice","nicotine_addiction","narcotic_addiction","sentinel"))
        {
            run.Mount(runtime); var shop = run.Shop; shop.Mount(runtime); var player = run.Player;
            bool Use(IGameItem it) { shop.RestoreItem(it); return shop.Get<ShopItemActions>().TryActivate(new ShopWindowTarget(ShopArea.Counter,it)); }
            using var smoke = Item("packet_red_cigarette");
            check(!smoke.Get<IPlayerItemUse>().CanUse(player) && Use(smoke) && player.Get<PlayerProperties>().Get(ShopPlayerProperties.DaysSinceNicotineUse)==-3,
                "cigarettes only relieve the owner's nicotine dependence");
            check(Use(Item("pink_injector")) && player.Get<PlayerProperties>().Get(ShopPlayerProperties.DaysSinceNarcoticUse)==-1,"narcotics use their own suppression clock");
            using (var restored = GameRun.Restore(run.SaveData(), content))
                check(restored.Player.Get<ProbablyOverhaul.Nutrition.TreatableAddictions>().Count == 2,
                    "restoring attaches each addiction once to the new player");
            var expired = Item("large_purple_injector"); expired.Get<IImmunivax>().SetCondition(InjectorCondition.Expired);
            check(Use(expired) && player.Get<PlayerProperties>().Get(ShopPlayerProperties.DaysSinceInjection)==3 &&
                Use(Item("large_purple_injector")) && player.Get<PlayerProperties>().Get(ShopPlayerProperties.DaysSinceInjection)==0,"Sentinel uses actual injector condition");
            check(Use(Item("black_injector")) && Use(Item("black_injector")) && !Use(Item("black_injector")),"Synaprest removes one existing addiction per use");
            var external = new ExternalAddiction();
            var treatments = player.Get<ProbablyOverhaul.Nutrition.TreatableAddictions>();
            treatments.Register(external);
            treatments.Register(external);
            check(treatments.Count == 1 && Use(Item("black_injector")) && treatments.Count == 0,
                "medicine treats an independently registered player effect without a perk");
            player.Get<IPlayerWallet>().Add(5000);
            check(!shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(FarmConnections.Dna) && shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(FarmConnections.Farmer),"network upgrade enforces prerequisite");
            long balance = player.Get<IPlayerWallet>().Balance;
            check(shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(FarmConnections.Dna) && player.Get<IPlayerWallet>().Balance == balance - 1250 && !shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(FarmConnections.Dna),
                "network bundle charges once");
            check(player.HeldItems.Count(content.Items.Get(StockItem.Item("plant_dna_disk"))) == 4 &&
                shop.Counter.Placed.Single(p => p.Item.Definition.Id.Id == "plant_dna_manipulator").Item.Get<IWorkstationAccess>().GetSlot(39).Item?.TryGet<MachineInstructions>(out var manual) == true && manual.Printed != null, "network rewards include the prebuilt machine's instructions and four disks");
            using var copy = GameRun.Restore(run.SaveData(),content);
            check(copy.Shop.Get<NetworkAccount>().HasNetworkUpgrade(FarmConnections.Dna) && !copy.Shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(FarmConnections.Dna),"restored purchase cannot be claimed twice");
            bool FarmerWaiting(int day)
            {
                shop.SetConsoleDay(day);
                shop.Get<ShopStorefront>().SetShutterOpen(true);
                return shop.SaveData()["waiting"]?.Any(v => (string)v["customer"] == ResourceId.Parse("ps::customer/retired_farmer").FullId) == true;
            }
            check(FarmerWaiting(2) && !FarmerWaiting(3) && FarmerWaiting(5),"the farmer visits after purchase and on the weekly schedule");
            var queued = shop.SaveData()["waiting"].Single(v => (string)v["customer"] == ResourceId.Parse("ps::customer/retired_farmer").FullId);
            shop.Get<ShopVisitQueue>().Enqueue(ShopVisit.Read(queued,factory,shop),next:true);
            check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Id == "retired_farmer","call the scheduled farmer first");
            while (shop.Get<DialogueSession>().IsActive && shop.Get<DialogueSession>().Advance()) { }
            check(shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "plant_analyser"),"the farmer puts the plant analyser on the counter");
            IGameItem last = null;
            for (int i=0;i<45;i++) check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(StockItem.Item("plant_dna_disk"), item => last = item),"queue merchant stock");
            check(shop.FrontCounter.PendingCount > 0 && VisitTradeStock.Contains(shop.CurrentVisit, last) && !player.HeldItems.Contains(last),"overflow stock remains with the supplier");
            check(shop.TryDismissCustomer() && last.Lifecycle == ItemLifecycle.Destroyed && shop.FrontCounter.PendingCount == 0 &&
                player.HeldItems.Count(content.Items.Get(StockItem.Item("plant_dna_disk"))) == 4,"departure withdraws all pending merchant goods and preserves purchased rewards");
        }
    }
}
