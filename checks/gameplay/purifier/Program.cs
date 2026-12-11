using ProbablyOverhaul.Gameplay;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Rendering;
using ProbablyOverhaul.Unity;
using ProbablyOverhaul.Upgrades;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

static class Program
{
    private sealed class TreatmentModule : IMachineModule, ISharableComponent
    {
        public ModuleStats BaseStats => new(100, 0, 200);
        public ModuleStats Contribution => BaseStats;
    }

    private sealed class RunCounter : ItemComponent, IModuleOnUse
    {
        public int Completed { get; private set; }
        public void AfterMachineRun(ModuleRunContext run) => Completed++;
    }

    private static int assertions;
    private static ResourceId Id(string kind, string id) => new ResourceId("purifiercheck", kind, id);

    private static void Main()
    {
        SlotlessPurifierChecks.Run(Check);
        var catalog = new ChemicalCatalog();
        var water = catalog.Register(Id("chemical", "water"));
        var grit = catalog.Register(Id("chemical", "grit"));
        var dust = catalog.Register(Id("chemical", "dust"));
        var mineral = catalog.Register(Id("chemical", "mineral"));
        catalog.CompleteRegistration();
        var scheduler = new ChemicalScheduler(catalog);
        scheduler.CompleteRegistration();

        var registry = new ItemRegistry();
        var factory = new ItemFactory(registry);
        CheckInfoRows(registry, factory);
        var purifier = new PurifierDefinition(Id("item", "purifier"), ShapeGrid.Rectangle(2, 1), water,
            new[]
            {
                new PurifierContaminant(mineral, 1000, removeLast: true),
                new PurifierContaminant(dust, 40),
                new PurifierContaminant(grit, 40)
            }, PurifierRules.GetPurifierLimits);
        var battery = new ItemDefinition(Id("item", "battery"), ShapeGrid.SingleCell, builder => builder.Add<IItemPower>(new ItemPower(10, 8)));
        var bottle = new ItemDefinition(Id("item", "bottle"), ShapeGrid.SingleCell, builder =>
        {
            var initial = new GameLiquid(catalog, 22,
                new[] { new ChemicalAmount(water, 985000), new ChemicalAmount(grit, 5000),
                    new ChemicalAmount(dust, 3000), new ChemicalAmount(mineral, 7000) });
            var contents = new LiquidContainer(scheduler, initial);
            builder.Add<ILiquidContainer>(contents);
            builder.Add<LiquidContainer>(contents);
            builder.Add<ILiquidCapacity>(new LiquidCapacity(10_000_000));
            builder.Add<ILiquidLabel>(new BottleMarking());
        });
        var module = new ItemDefinition(Id("item", "module"), builder =>
        {
            builder.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1, 1)));
            builder.Add<IMachineModule>(new TreatmentModule());
            builder.Add<IModuleOnUse>(new RunCounter());
        });
        registry.Register(purifier);
        registry.Register(battery);
        registry.Register(bottle);
        registry.Register(module);
        var boosterId = Id("item", "booster");
        registry.Register(new ItemDefinition(boosterId, ShapeGrid.SingleCell));
        using var booster = factory.Create(boosterId);

        using var root = factory.Create(purifier);
        var machine = root.Components.Get<IPurifierMachine>();
        Check(!registry.TryGetShared<IUpgradable>(purifier.Id, out _) && !root.Components.TryGet<IUpgradable>(out _),
            "Replaceable purifier modules do not declare material upgrades.");
        using var chargeCell = factory.Create(battery);
        using var waterBottle = factory.Create(bottle);
        var power = (ItemPower)chargeCell.Components.Get<IItemPower>();
        var liquid = waterBottle.Components.Get<ILiquidContainer>();
        var inspection = root.Components.Get<ICheckedItemProcessor>();
        var summary = new ItemInfoText(ItemInfoView.Summary);
        ItemInformation.Write(waterBottle, ItemInfoView.Summary, summary);
        var details = new ItemInfoText(ItemInfoView.Details);
        ItemInformation.Write(waterBottle, ItemInfoView.Details, details);
        Check(summary.ToString() == "" && details.ToString() == string.Join(Environment.NewLine,
            "[Label] Sample", "[Contents] [>       ] 1000mL/10000mL Sample", "Glass"),
            "One liquid with two bindings contributes its rows once, followed by another component's untitled row.");
        Check(!machine.TryPutItem(waterBottle, PurifierDefinition.BatteryIndex), "Battery slot accepts the actual power capability.");
        Check(machine.TryPutItem(waterBottle, PurifierDefinition.ContainerIndex) && machine.RunNightlyCycle() == 0,
            "No battery means no water treatment.");
        var missingPower = inspection.CheckProcess(ItemProcessTrigger.Overnight);
        Check(!missingPower.CanRun && !string.IsNullOrWhiteSpace(missingPower.Message),
            "An unpowered machine supplies a displayable reason.");
        Check(machine.TryPutItem(chargeCell, PurifierDefinition.BatteryIndex), "Insert the battery.");
        Check(inspection.CheckProcess(ItemProcessTrigger.Overnight).CanRun && ((ItemPower)chargeCell.Get<IItemPower>()).Charge == 8,
            "After insertion the overnight preview sees the battery without drawing power.");

        using var events = new EventBus(error => throw error);
        root.Mount(new ItemRuntimeContext(events));
        Check(chargeCell.IsMounted && waterBottle.IsMounted, "Mounted machine owns the battery and container lifetimes.");
        int notices = 0, initialInfoVersion = waterBottle.Components.InformationVersion, observedCharge = -1;
        liquid.Changed += _ => { notices++; observedCharge = power.Charge; };

        Check(TurboBoost.CheckTarget(booster, root, _ => true, _ => true).CanRun && power.Charge == 8 &&
            machine.LastRemovedMicroliters == 0 && notices == 0, "A productive preview spends no power and publishes no liquid change.");
        NightItemProcessing.RunNormal(new[] { root });
        Check(waterBottle.Components.InformationVersion == initialInfoVersion + 1,
            "The selected liquid can refresh once when the treatment changes its contents.");
        Check(TurboBoost.IsEligible(root) && machine.LastRemovedMicroliters == 5100 && power.Charge == 4,
            "The 99.01 percent cap leaves 9900 microliters of impurities and debits four charge.");
        Check(liquid.Contents.GetAmount(water) == 990100 && liquid.Contents.GetAmount(grit) == 3300 &&
            liquid.Contents.GetAmount(dust) == 1980 && liquid.Contents.GetAmount(mineral) == 4620,
            "101-rev2 default proportional purifier apportions cap-limited removal across all removable contaminants.");
        // Verify PriorityGroups opt-in mode preserves legacy grouped ordering, and Proportional tie-breaks remainders to largest leftover.
        var groupedTreatment = new PurifierTreatment(water, new[]
        {
            new PurifierContaminant(mineral, 1000, removeLast: true),
            new PurifierContaminant(dust, 40),
            new PurifierContaminant(grit, 40)
        }, PurifierRemovalMode.PriorityGroups);
        var groupedSample = new GameLiquid(catalog, 22, new[]
        {
            new ChemicalAmount(water, 985000), new ChemicalAmount(grit, 5000),
            new ChemicalAmount(dust, 3000), new ChemicalAmount(mineral, 7000)
        });
        Check(groupedTreatment.Evaluate(groupedSample, 0, 0, PurifierRules.GetPurifierLimits, true, out var groupedNext, out int groupedRemoved).CanRun &&
            groupedRemoved == 5100 && groupedNext.GetAmount(grit) == 1813 && groupedNext.GetAmount(dust) == 1087 && groupedNext.GetAmount(mineral) == 7000,
            "PriorityGroups removal mode retains ordered group apportionment before delayed minerals.");
        var twoPass = new PurifierTreatment(water, new[] { new PurifierContaminant(grit, 1), new PurifierContaminant(dust, 1, purifierOnly: true) },
            PurifierRemovalMode.OthersThenPurifierOnly);
        var mixed = new GameLiquid(catalog, 18, new[] { new ChemicalAmount(water, 100), new ChemicalAmount(grit, 3), new ChemicalAmount(dust, 17) });
        Check(twoPass.Evaluate(mixed, 0, 0, _ => new PurifierCycleLimits(7, 10000), true, out var treated, out int converted).CanRun &&
            converted == 7 && treated.GetAmount(grit) == 0 && treated.GetAmount(dust) == 13 && treated.GetAmount(water) == 107 &&
            treated.Volume == mixed.Volume && mixed.GetAmount(grit) == 3, "ordinary first pass leaves exactly its unspent budget for exclusive contaminants");
        var tieTreatment = new PurifierTreatment(water, new[]
        {
            new PurifierContaminant(dust, 40),
            new PurifierContaminant(grit, 40),
            new PurifierContaminant(mineral, 1000, removeLast: true)
        }, PurifierRemovalMode.Proportional);
        var tieSample = new GameLiquid(catalog, 22, new[]
        {
            new ChemicalAmount(water, 1000), new ChemicalAmount(dust, 100),
            new ChemicalAmount(grit, 100), new ChemicalAmount(mineral, 101)
        });
        Check(tieTreatment.Evaluate(tieSample, 0, 0, _ => new PurifierCycleLimits(2, 10000), true, out var tieNext, out int tieRemoved).CanRun &&
            tieRemoved == 2 && tieNext.GetAmount(mineral) == 100 && tieNext.GetAmount(dust) + tieNext.GetAmount(grit) == 199,
            "Proportional rounding remainder goes to the contaminant with the largest remaining amount.");
        Check(liquid.Contents.Volume == 1_000_000 && liquid.Contents.Temperature == 22 &&
            notices == 1 && observedCharge == 4 && machine.LastRemovedMicroliters == 5100,
            "One observable treatment preserves total volume and temperature and publishes after the power debit.");

        var saved = factory.Save(root);
        using var restoredRoot = factory.Restore(saved);
        var restored = restoredRoot.Components.Get<IPurifierMachine>();
        var restoredPower = (ItemPower)restored.GetSlot(PurifierDefinition.BatteryIndex).Item.Components.Get<IItemPower>();
        var restoredLiquid = restored.GetSlot(PurifierDefinition.ContainerIndex).Item.Components.Get<ILiquidContainer>();
        Check(restored.LastRemovedMicroliters == 5100 && restoredPower.Charge == 4 &&
            restoredLiquid.Contents.GetAmount(water) == 990100, "Factory restore keeps battery charge, treated water and the last result.");
        var atCap = TurboBoost.CheckTarget(booster, restoredRoot, _ => true, _ => true);
        var refused = TurboBoost.ProcessTarget(booster, restoredRoot, _ => true, _ => true);
        Check(!atCap.CanRun && !refused.CanRun && atCap.Message == refused.Message &&
            !string.IsNullOrWhiteSpace(atCap.Message) && atCap.Message != missingPower.Message &&
            restored.LastRemovedMicroliters == 5100 && JToken.DeepEquals(saved, factory.Save(restoredRoot)),
            "a purifier at its cap declines turbo and preserves power, water and the previous treatment result");
        Check(restored.RunNightlyCycle() == 0 && restoredPower.Charge == 4 && restored.LastRemovedMicroliters == 0,
            "An already capped container clears the old result without drawing power.");

        using var qualityModule = factory.Create(module);
        Check(!restored.TryPutItem(qualityModule, PurifierDefinition.ModuleGrid.Start) &&
            restored.TryPutItem(qualityModule, PurifierDefinition.ModuleGrid.Start + 1), "A REV13 module bay accepts zero cells and blocks one cells.");
        using (var copy = factory.Restore(factory.Save(restoredRoot)))
            Check(copy.Get<IPurifierMachine>().GetSlot(PurifierDefinition.ModuleGrid.Start + 1).Item.Definition.Id.Equals(module.Id),
                "the installed module returns to its own cell");
        var runCounter = (RunCounter)qualityModule.Get<IModuleOnUse>();
        Check(TurboBoost.CheckTarget(booster,restoredRoot,_=>true,_=>true).CanRun && runCounter.Completed == 0,
            "checking an installed module does not advance its per-run state");
        Check(TurboBoost.TryProcessTarget(booster, restoredRoot, _ => true, _ => true) && runCounter.Completed == 1 &&
            restored.LastRemovedMicroliters == 9900 && restoredPower.Charge == 0 &&
            restoredLiquid.Contents.GetAmount(water) == 1_000_000, "A quality module raises the cap and converts the remaining impurities.");
        var largeSample = new GameLiquid(catalog, 22,
            new[] { new ChemicalAmount(water, 9_800_000), new ChemicalAmount(grit, 200_000) });
        Check(restoredLiquid.SetContents(largeSample), "The full 10 L treatment sample fits in the test vessel.");
        Check(restored.RunNightlyCycle() == 0 && restoredLiquid.Contents.GetAmount(grit) == 200_000,
            "An empty battery blocks a productive cycle.");
        Check(restoredPower.Recharge(20) == 10 && restored.RunNightlyCycle() == 137_500 &&
            restoredLiquid.Contents.GetAmount(grit) == 62_500,
            "Recharge caps at capacity and the performance module doubles the clean-water budget.");

        var edited = (JObject)saved.DeepClone();
        var contents = (JArray)edited["components"]["probablystolen::component/purifier"]["contents"];
        var originalPlacement = contents[0].DeepClone();
        int movedSlot = originalPlacement.Value<int>("slot");
        contents.Add(originalPlacement);
        using var overlappingRoot = factory.Restore(edited);
        var overlapping = overlappingRoot.Components.Get<IPurifierMachine>();
        Check(overlapping.UnplacedItemCount == 1 &&
            ((JArray)factory.Save(overlappingRoot)["components"]["probablystolen::component/purifier"]["contents"]).Count == 3,
            "An edited overlap retains both items through another save.");
        Check(overlapping.TryExportItem(movedSlot, out var exported) && overlapping.UnplacedItemCount == 0 &&
            overlapping.GetSlot(movedSlot).Item != null && !ReferenceEquals(exported, overlapping.GetSlot(movedSlot).Item),
            "Exporting the blocker restores the other saved item into the freed slot.");
        exported.Dispose();

        CheckTreatmentRule();
        CheckBaseGamePurifier();
        CheckWineTreatment(false);
        CheckWineTreatment(true);
        ContainerChecks.Run(Check);
        Rev2M3GutterflowChecks.Run(Check);
        IndependentByproductChecks.Run(Check);
        Rev2M3PipetteChecks.Run(Check);
        Console.WriteLine($"PURIFIER PASS {assertions}: native-rule fixtures, holder lifecycle, battery and liquid persistence, modules, placement recovery, and a replacement treatment rule.");
    }

    private static void CheckBaseGamePurifier()
    {
        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new[] { new BaseGameContent(_ => { }) });
        var factory = content.ItemFactory;
        var runtime = new ItemRuntimeContext(events);
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);
        shop.AddStartingItem(PurifierRules.PurifierId);
        shop.Mount(runtime);
        var item = shop.Storage.GetItem(2, 3);
        Check(item?.Definition.Id.Equals(PurifierRules.PurifierId) == true && shop.Storage.GetItem(3, 0) == null,
            "the published purifier occupies its original 3 by 4 footprint");
        var machine = item.Components.Get<IPurifierMachine>();
        var processor = item.Components.Get<ICheckedItemProcessor>();
        using var battery = factory.Create("ps::item/energy_credit");
        using var bottle = factory.Create("ps::item/ras_water_tank");
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        var dirt = content.Chemicals.Get(ResourceId.Parse("ps::chemical/organic_waste"));
        var mineral = content.Chemicals.Get(ResourceId.Parse("ps::chemical/mineral"));
        var liquid = bottle.Components.Get<ILiquidContainer>();
        liquid.SetAmount(water, 985000);
        liquid.SetAmount(dirt, 7000);
        liquid.SetAmount(mineral, 8000);
        Check(!processor.CheckProcess(ItemProcessTrigger.Overnight).CanRun &&
            machine.TryPutItem(battery, PurifierDefinition.BatteryIndex) && machine.TryPutItem(bottle, PurifierDefinition.ContainerIndex) &&
            processor.CheckProcess(ItemProcessTrigger.Overnight).CanRun, "stock inputs clear the machine's preflight");
        shop.ProcessNightItems();
        Check(machine.LastRemovedMicroliters == 5100 && liquid.Contents.GetAmount(dirt) == 4620 &&
            liquid.Contents.GetAmount(mineral) == 5280 && ((ItemPower)battery.Components.Get<IItemPower>()).Charge == 96,
            "shop night processes the published purifier proportionally across removable contaminants");
        using var nextPlayer = Player.Restore(content.Perks, player.SaveData(), factory);
        using var restored = new ShopSession(nextPlayer, factory);
        restored.ReadData(shop.SaveData());
        restored.Mount(runtime);
        var loaded = restored.Storage.GetItem(0, 0).Components.Get<IPurifierMachine>();
        var loadedBattery = (ItemPower)loaded.GetSlot(PurifierDefinition.BatteryIndex).Item.Components.Get<IItemPower>();
        var loadedLiquid = loaded.GetSlot(PurifierDefinition.ContainerIndex).Item.Components.Get<ILiquidContainer>();
        Check(loaded.LastRemovedMicroliters == 5100 && loadedBattery.Charge == 96 &&
            loadedLiquid.Contents.Volume == 1000000 && loadedLiquid.Contents.GetAmount(water) == 990100, "restore the nested shop stock");
        restored.ProcessNightItems();
        Check(loaded.LastRemovedMicroliters == 0 && loadedBattery.Charge == 96, "a capped second night consumes no charge");
    }

    private static void CheckWineTreatment(bool replaceContainer)
    {
        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        var stock = new BaseGameContent(_ => { });
        content.Load(replaceContainer ? new ContentMod[] { stock, new WineContainerMod() } : new ContentMod[] { stock });
        var factory = content.ItemFactory;
        using var bottle = factory.Create("ps::item/wine_bottle");
        using var battery = factory.Create("ps::item/energy_credit");
        using var purifier = factory.Create(PurifierRules.PurifierId);
        var machine = purifier.Components.Get<IPurifierMachine>();
        var wine = bottle.Components.Get<IWineBottle>();
        var liquid = bottle.Components.Get<ILiquidContainer>();
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        var alcohol = content.Chemicals.Get(ResourceId.Parse("ps::chemical/alcohol"));
        var extract = content.Chemicals.Get(ResourceId.Parse("ps::chemical/wine_extract"));
        liquid.SetAmount(water, 750_000);
        using var yeast = factory.Create(WineRecipes.IllegalYeast);
        Check(wine.TryPutIngredient(yeast, 0, 0), "Insert counterfeit yeast.");
        var returned = new System.Collections.Generic.List<IGameItem>();
        var custom = liquid as ModContainer;
        if (replaceContainer)
        {
            custom.Writable = false;
            Check(wine.TryStartFermentation(returned) == WineStartResult.ContainerDeclined &&
                wine.GetIngredient(0, 0) == yeast && liquid.Contents.Volume == 750_000,
                "A rejected input withdrawal preserves the water and the ingredient.");
            custom.Writable = true;
        }
        Check(wine.TryStartFermentation(returned) == WineStartResult.Started, "Start brewing through the final container binding.");
        wine.AdvanceNight();
        if (replaceContainer)
        {
            custom.Writable = false;
            wine.AdvanceNight();
            Check(wine.Stage == WineStage.Fermenting && liquid.Contents.Volume == 0, "A rejected delivery keeps the pending batch.");
            custom.Writable = true;
        }
        wine.AdvanceNight();
        Check(wine.Stage == WineStage.Finished && liquid.Contents.Volume == 750_000 &&
            liquid.Contents.GetAmount(alcohol) == 150_000 && liquid.Contents.GetAmount(extract) == 6000,
            "Finished counterfeit wine publishes its actual ethanol and extract in the original bottle.");
        var power = (ItemPower)battery.Components.Get<IItemPower>();
        Check(machine.TryPutItem(battery, PurifierDefinition.BatteryIndex) && machine.TryPutItem(bottle, PurifierDefinition.ContainerIndex),
            "A stock purifier accepts the finished bottle itself.");
        if (replaceContainer)
        {
            custom.KeepMixture = true;
            Check(machine.RunNightlyCycle() == 0 && power.Charge == 100 && liquid.Contents.GetAmount(alcohol) == 150_000,
                "The mod container rejects an in-place conversion without spending power.");
            custom.KeepMixture = false;
        }
        int before = liquid.Contents.GetAmount(water);
        int removed = machine.RunNightlyCycle();
        Check(removed > 0 && liquid.Contents.GetAmount(water) == before + removed && liquid.Contents.Volume == 750_000 &&
            liquid.Contents.GetAmount(alcohol) < 150_000 && power.Charge == 96,
            "Treatment converts impurities including alcohol in place and charges for one cycle.");
        int remainingAlcohol = liquid.Contents.GetAmount(alcohol);
        Check(wine.AlcoholStrength == 6L * remainingAlcohol / 150_000,
            "The alcohol effect follows the ethanol left in the bottle after treatment.");
        if (!replaceContainer)
        {
            using var restored = factory.Restore(factory.Save(bottle));
            var restoredSample = restored.Components.Get<ILiquidContainer>().Contents;
            Check(restoredSample.GetAmount(water) == before + removed && restoredSample.GetAmount(alcohol) == liquid.Contents.GetAmount(alcohol),
                "Reload preserves the treated mixture instead of generating another bottle of wine.");
        }
        if (custom != null) custom.KeepMixture = true;
        Check(liquid.SetContents(new GameLiquid(content.Chemicals)), "The same container still permits pouring out the whole sample.");
        Check(wine.Stage == WineStage.Preparing && bottle.UnitValue == 15, "Emptying externally also releases the finished batch.");
        if (custom != null)
        {
            var waste = content.Chemicals.Get(ResourceId.Parse("ps::chemical/organic_waste"));
            liquid.SetContents(new GameLiquid(content.Chemicals, components: new[] { new ChemicalAmount(water, 700_000), new ChemicalAmount(waste, 2000) }));
            using var rasItem = factory.Create(RasRules.RasId);
            using var filter = factory.Create("ps::item/water_filter");
            var ras = (RasMachine)rasItem.Components.Get<IRasMachine>();
            Check(ras.TryPutItem(filter, 2), "Install a mechanical filter.");
            var wear = (IItemStateComponent)filter.Components.Get<IWaterFilter>();
            RasWaterCycle.Treat(liquid, 0, 0, ras, true, 750_000);
            Check(wear.SaveData().Value<int>("durability") == 400 && liquid.Contents.GetAmount(waste) == 2000,
                "A rejected conversion leaves both the working liquid and filter durability intact.");
            custom.KeepMixture = false;
            RasWaterCycle.Treat(liquid, 0, 0, ras, true, 750_000);
            Check(wear.SaveData().Value<int>("durability") == 398 && liquid.Contents.GetAmount(waste) == 3,
                "The same filter consumes wear when its conversion commits.");
        }
    }

    private sealed class WineContainerMod : ContentMod
    {
        internal WineContainerMod() : base("winecheck", "ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnPostRegister(BuiltInFlows.Items, items =>
            {
                var catalog = items.Chemicals;
                items.Items.Get(WineContent.Bottle).Extend(builder =>
                {
                    builder.Remove<ILiquidContainer>();
                    builder.Add<ILiquidContainer>(new ModContainer(new GameLiquid(catalog)));
                });
            });
    }

    private sealed class ModContainer : ILiquidContainer
    {
        internal bool Writable = true;
        internal bool KeepMixture;
        public IItemLiquid Contents { get; private set; }
        public event Action<ILiquidContainer> Changed;
        internal ModContainer(IItemLiquid sample) => Contents = new ModSample(sample);
        public bool SetContents(IItemLiquid contents, Func<bool> commitCost = null)
        {
            if (!Writable || (KeepMixture && contents.Volume == Contents.Volume)) return false;
            if (commitCost?.Invoke() == false) return false;
            Contents = new ModSample(contents);
            Changed?.Invoke(this);
            return true;
        }
    }

    private sealed class ModSample : IItemLiquid
    {
        private readonly IItemLiquid value;
        internal ModSample(IItemLiquid value) => this.value = value;
        public ChemicalCatalog Catalog => value.Catalog;
        public long Volume => value.Volume;
        public double Temperature => value.Temperature;
        public long EnergyMillijoules => value.EnergyMillijoules;
        public double HeatCapacityMillijoulesPerKelvin => value.HeatCapacityMillijoulesPerKelvin;
        public int GetAmount(Chemical chemical) => value.GetAmount(chemical);
    }

    private sealed class BottleMarking : ILiquidLabel, IItemInfoProvider
    {
        public string DisplayName => "Sample";
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
    var view = context.View;
            if (view == ItemInfoView.Details) output.Add(new ItemInfoEntry("Glass"));
        }
    }

    private sealed class InfoProbe : IItemInfoProvider
    {
        public int Reads;
        public string Value = "one";
        public SlotStorage DisplayedStorage;
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
            Reads++;
            output.Add(new ItemInfoEntry("fixed"));
            if (Value != null) output.Add(new ItemInfoEntry(Value));
            if (DisplayedStorage != null)
                output.Add(new ItemInfoEntry("Contents", null, TreatmentAddon.Style).WithContent(DisplayedStorage.GetSlot(0).Item?.Definition.Id.Id));
        }
    }

    private static void CheckInfoRows(ItemRegistry registry, ItemFactory factory)
    {
        var definition = new ItemDefinition(Id("item", "info_probe"), ShapeGrid.SingleCell, b => b.Add<InfoProbe>(new InfoProbe()));
        registry.Register(definition);
        using var item = factory.Create(definition);
        using var other = factory.Create(definition);
        var probe = item.Components.Get<InfoProbe>();
        var rows = new ShopItemInfoRows();
        const ItemInfoView view = ItemInfoView.Details;
        rows.Read(item, view);
        int redraws = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++) if (rows.Read(item, view)) redraws++;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(probe.Reads == 601 && redraws == 0 && allocated == 0, "Every frame queries the component; unchanged rows need no redraw or allocation.");
        Console.WriteLine($"INFO PULL: 600 visible frames, {probe.Reads - 1} queries, {redraws} changed frames, {allocated} B (offline).");
        probe.Value = "two";
        Check(rows.Read(item, view) && !rows.RowChanged(0) && rows.RowChanged(1) && rows[1].Text == "two",
            "A silent edit changes just the second row in the next query.");
        probe.Value = null;
        Check(rows.Read(item, view) && rows.Count == 1, "A removed row is released.");
        for (int i = 0; i < 60; i++) rows.Read((i & 1) == 0 ? other : item, view);
        Check(probe.Reads == 633 && other.Components.Get<InfoProbe>().Reads == 30, "Only the visible instance is queried.");
        Check(rows.Read(item, ItemInfoView.Summary) && rows.RowChanged(0), "A view change rebinds matching rows.");
        var external = new SlotStorage(new[] { new BasicSlot() });
        probe.DisplayedStorage = external;
        Check(rows.Read(item, view) && rows.Count == 2, "mount an independent storage readout");
        item.Components.NotifyInformationChanged();
        Check(!rows.Read(item, view), "a host write leaves identical builder output on screen");
        probe.DisplayedStorage = new SlotStorage(new[] { new BasicSlot() });
        Check(!rows.Read(item, view), "two empty storages give the renderer the same output");
        probe.DisplayedStorage = external;
        rows.Read(item, view);
        Check(external.TryPutSingle(other, 0) && rows.Read(item, view) && rows.RowChanged(1) && !rows.RowChanged(0) &&
            (string)rows[1].Content == other.Definition.Id.Id, "the builder supplies the new icon even without a write to the selected item");
        external.TryExport(0, out _);
        item.Destroy();
        Check(rows.Read(item, view) && rows.SelectedItem == null && rows.Count == 0, "Destroyed items leave no mounted rows.");
    }

    private static void CheckTreatmentRule()
    {
        using var bus = new EventBus(error => throw error);
        var registration = new ContentRegistration(new ItemRegistry(), bus);
        var fixture = new TreatmentFixture();
        var addon = new TreatmentAddon();
        registration.Load(new ContentMod[] { addon, fixture });
        var factory = registration.ItemFactory;
        using var item = factory.Create(fixture.Definition);
        using var battery = factory.Create(Id("item", "battery"));
        using var bottle = factory.Create(Id("item", "bottle"));
        var machine = item.Components.Get<IPurifierMachine>();
        var power = (ItemPower)battery.Components.Get<IItemPower>();
        var liquid = bottle.Components.Get<ILiquidContainer>();
        CheckInfoOverride(factory, bottle, fixture.Water);
        Check(machine.TryPutItem(battery, PurifierDefinition.BatteryIndex) &&
            machine.TryPutItem(bottle, PurifierDefinition.ContainerIndex), "The replacement runs through real machine slots.");
        item.Mount(new ItemRuntimeContext(bus));

        Check(machine.RunNightlyCycle() == 1000 && power.Charge == 8 &&
            addon.LastInput.VolumeMicroliters == 1_000_000 && addon.LastInput.WaterMicroliters == 985000 &&
            addon.LastInput.PurityBasisPoints == 9850 && PurifierRules.GetPurifierLimits(addon.LastInput).MaximumPurityBasisPoints == 9901,
            "A dependent content mod sees the normal limits and can lower the treatment budget.");
        Check(machine.RunNightlyCycle() == 500 && liquid.Contents.GetAmount(fixture.Water) == 986500 &&
            liquid.Contents.Volume == 1_000_000 && power.Charge == 4,
            "The core respects the custom purity cap and preserves volume.");
        Check(machine.RunNightlyCycle() == 0 && power.Charge == 4,
            "Power remains unchanged once the custom cap leaves nothing to convert.");
    }

    private static void CheckInfoOverride(IItemFactory factory, IGameItem bottle, Chemical water)
    {
        var rows = new ShopItemInfoRows();
        Check(TreatmentAddon.InfoReads == 0, "Registration and assembly bind the callback without building UI.");
        rows.Read(bottle, ItemInfoView.Details);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int changed = 0;
        for (int frame = 0; frame < 600; frame++)
            if (rows.Read(bottle, ItemInfoView.Details)) changed++;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(TreatmentAddon.InfoReads == 601 && changed == 0 && allocated == 0,
            "Each visible frame calls the registered static builder once without allocating on an unchanged liquid.");
        Console.WriteLine($"STATIC INFO BUILD: 600 pulls, {changed} changed frames, {allocated} B (offline).");
        Check(rows.Count == 3 && rows[0].Text == "Sample" && rows[1].Presentation == TreatmentAddon.Style &&
            rows[2].Text == "Glass", "The concrete component's final builder emits once across its two bindings alongside the independent provider.");
        var sample = bottle.Get<IItemTemperature>();
        double temperature = sample.Temperature;
        Check(sample.SetTemperature(temperature + 1) && !rows.Read(bottle, ItemInfoView.Details),
            "a temperature change leaves the builder's volume-only gauge untouched");
        sample.SetTemperature(temperature);
        using var restored = factory.Restore(factory.Save(bottle));
        rows.Read(restored, ItemInfoView.Details);
        Check(rows[1].Presentation == TreatmentAddon.Style, "Restored instances use the same registered component builder.");
        using var other = factory.Create(Id("item", "plain_bottle"));
        rows.Read(other, ItemInfoView.Details);
        Check(rows.Count == 3 && rows[1].Presentation == TreatmentAddon.Style,
            "Another definition with only an interface binding uses the same builder for the concrete liquid.");
        rows.Read(other, ItemInfoView.Summary);
        Check(rows.Count == 0, "The component's UI keeps detail-only entries out of the summary.");

        var liquid = restored.Components.Get<ILiquidContainer>();
        rows.Read(restored, ItemInfoView.Details);
        long readBytes = -1;
        liquid.Changed += _ =>
        {
            long callbackStart = GC.GetAllocatedBytesForCurrentThread();
            rows.Read(restored, ItemInfoView.Details);
            readBytes = GC.GetAllocatedBytesForCurrentThread() - callbackStart;
        };
        liquid.SetAmount(water, 485000);
        Check(rows[1].Gauge?.Value == 500000 && rows[1].Text.StartsWith("500mL/") && readBytes == 0,
            "The first read inside the change event sees the rebuilt volume row without formatting or allocating.");
        rows.Read(bottle, ItemInfoView.Details);
        Check(rows[1].Gauge?.Value == 1000000, "Changing the restored instance leaves the first bottle's cached row intact.");

        var parts = new[] { UI.ProgressBar(1, 4), UI.Text("Quality", TextEffects.Swing) };
        var cached = UI.Column(UI.Text("Volume"), UI.Row(parts));
        parts[1] = UI.Text("replaced in caller array");
        var sharedCapacity = bottle.Components.Get<ILiquidCapacity>();
        bottle.SetInfoBuilder(sharedCapacity, (_, _) => cached.OnlyIn(ItemInfoView.Details));
        bottle.SetInfoBuilder(sample, static (_, _) => UI.Text("This bottle"));
        rows.Read(bottle, ItemInfoView.Details);
        Check(rows.Count == 3 && rows.FormatText().Contains("1/4 Quality") && rows.FormatText().Contains("This bottle"),
            "instance edits compose a new provider and replace a registered provider without changing layout inputs");
        long warm = GC.GetAllocatedBytesForCurrentThread();
        int redraws = 0;
        for (int i = 0; i < 600; i++) if (rows.Read(bottle, ItemInfoView.Details)) redraws++;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - warm;
        Check(redraws == 0 && bytes == 0, "cached nested UI has no redraws or allocations across unchanged pulls");
        Console.WriteLine($"COMPONENT LAYOUT: 600 pulls, {redraws} changed frames, {bytes} B (offline).");
        rows.Read(restored, ItemInfoView.Details);
        Check(ReferenceEquals(sharedCapacity, restored.Components.Get<ILiquidCapacity>()) && rows.Count == 3 &&
            rows[1].Presentation == TreatmentAddon.Style, "overriding a shared component affects only the selected item's binding");
        bottle.SetInfoBuilder(sample, null);
        rows.Read(bottle, ItemInfoView.Details);
        Check(rows.Count == 4 && rows.FormatText().Contains("1/4 Quality"), "reset one component and retain the other override");
        bottle.SetInfoBuilder(sharedCapacity, null);
        rows.Read(bottle, ItemInfoView.Details);
        Check(rows.Count == 3 && rows[1].Presentation == TreatmentAddon.Style && rows[2].Text == "Glass",
            "reset restores the registered builder and the original component order");
    }

    private sealed class TreatmentFixture : ContentMod
    {
        internal TreatmentFixture() : base("ps") { }
        internal Chemical Water { get; private set; }
        internal PurifierDefinition Definition { get; private set; }
        private Chemical grit;
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Chemicals, RegisterChemicals);
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
        }

        private void RegisterChemicals(ChemicalWriter context)
        {
            Water = context.RegisterChemical("water");
            grit = context.RegisterChemical("grit");
        }

        private void RegisterItems(ItemWriter context)
        {
            Definition = new PurifierDefinition(PurifierRules.PurifierId, ShapeGrid.Rectangle(2, 1), Water,
                new[] { new PurifierContaminant(grit, 40) }, PurifierRules.GetPurifierLimits, PurifierRules.AcceptPurifierNote);
            context.Register(Definition);
            context.Register(new ItemDefinition(Id("item", "battery"), ShapeGrid.SingleCell, builder => builder.Add<IItemPower>(new ItemPower(12, 12))));
            var capacity = new LiquidCapacity(2_000_000);
            void AssembleBottle(ItemBuilder builder)
            {
                var sample = new GameLiquid(context.Chemicals, components: new[] { new ChemicalAmount(Water, 985000), new ChemicalAmount(grit, 15000) });
                var liquid = new LiquidContainer(context.Chemistry, sample);
                builder.Add<ILiquidContainer>(liquid);
                builder.Add<IItemTemperature>(liquid);
                builder.Add<LiquidContainer>(liquid);
                builder.Add<ILiquidCapacity>(capacity);
                builder.Add<ILiquidLabel>(new BottleMarking());
            }
            context.Register(new ItemDefinition(Id("item", "bottle"), ShapeGrid.SingleCell, AssembleBottle));
            context.Register(new ItemDefinition(Id("item", "plain_bottle"), ShapeGrid.SingleCell, builder =>
            {
                AssembleBottle(builder);
                builder.Remove<LiquidContainer>();
            }));
        }
    }

    private sealed class TreatmentAddon : ContentMod
    {
        private sealed class TestPresentation : IItemInfoPresentation { }
        internal static readonly IItemInfoPresentation Style = new TestPresentation();
        internal static int InfoReads { get; private set; }
        private static ItemInfo BuildLiquidInfo(ItemInfoContext context, LiquidContainer liquid)
        {
            if (!ReferenceEquals(context.Item.Get<ILiquidContainer>(), liquid))
                throw new InvalidOperationException("Registered info builder received another item's liquid.");
            InfoReads++;
            return LiquidContainer.BuildDefaultInfo(liquid, Style);
        }
        internal TreatmentAddon() : base("purifier_tuner") { }
        internal PurifierCycleInput LastInput { get; private set; }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnPostRegister(BuiltInFlows.Items, PostItemRegister);
        }

        private void PostItemRegister(ItemWriter context)
        {
            context.ReplaceInfoBuilder<ILiquidContainer>(static _ => new ItemInfo(new ItemInfoEntry("Earlier interface builder")));
            context.ReplaceInfoBuilder<LiquidContainer>(static _ => throw new InvalidOperationException("Superseded builder ran."));
            context.ReplaceInfoBuilder<LiquidContainer>(BuildLiquidInfo);
            var definition = (PurifierDefinition)context.Items.Get(PurifierRules.PurifierId);
            context.ReplaceHandler(definition, definition.TreatmentLimitsHandler, input =>
            {
                LastInput = input;
                return new PurifierCycleLimits(1000, 9865);
            });
        }
    }

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }
}
