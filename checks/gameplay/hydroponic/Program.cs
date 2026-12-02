using ProbablyOverhaul.Gameplay;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using Matter = ProbablyOverhaul.Chemistry.Chemical;

static class Program
{
    private static readonly ResourceId Seed = ResourceId.Parse("test::item/hydroponic_seed");
    private static readonly ResourceId OrchardSeed = ResourceId.Parse("orchard::item/seed");
    private static readonly ResourceId Product = ResourceId.Parse("test::item/hydroponic_crop");
    private static readonly ResourceId Byproduct = ResourceId.Parse("test::item/hydroponic_byproduct");
    private static readonly ResourceId Battery = ResourceId.Parse("test::item/hydroponic_battery");
    private static readonly ResourceId Water = ResourceId.Parse("test::item/hydroponic_water");
    private static readonly ShapeGrid OneCell = ShapeGrid.Rectangle(1, 1);

    private static void Main()
    {
        CheckGrowthAndRestore(Seed);
        CheckGrowthAndRestore(OrchardSeed);
        CheckPerennialAndOverflow(Seed);
        CheckPerennialAndOverflow(OrchardSeed);
        CheckCustomHarvest();
        Console.WriteLine("HYDROPONIC PASS built-in and independently implemented seeds, night and turbo, saved growth, perennial regrowth, and custom harvest.");
    }

    private static void CheckGrowthAndRestore(ResourceId seedId)
    {
        var fixture = new Farm(new HydroponicCrop(Product, 10, 2, 100, nutrientLevel: 100, nutrientRange: 0));
        using var events = new EventBus(error => throw error);
        var runtime = new ItemRuntimeContext(events);
        using var hydro = fixture.Factory.Create(HydroponicRules.HydroponicId);
        hydro.Mount(runtime);
        var machine = hydro.Components.Get<IHydroponicMachine>();
        using var booster = fixture.Factory.Create("test::item/booster");
        bool Boost() => TurboBoost.TryProcessTarget(booster, hydro, _ => true, _ => true);
        var noSeed = TurboBoost.CheckTarget(booster, hydro, _ => true, _ => true);
        Check(!noSeed.CanRun && !string.IsNullOrWhiteSpace(noSeed.Message), "A preview identifies the missing seed.");
        Check(!Boost(), "an empty hydroponic machine declines the tool use");
        Check(machine.AdvanceNight() == HydroponicNightResult.NoSeed, "an empty machine stays idle");
        using var seedItem = fixture.Factory.Create(seedId);
        using var batteryItem = fixture.Factory.Create(Battery);
        using var bottle = fixture.Factory.Create(Water);
        Check(machine.TryPutItem(seedItem, HydroponicDefinition.SeedSlot) && machine.TryPutItem(bottle, HydroponicDefinition.WaterSlot), $"seed and liquid placement for {seedId}");
        var noSupplies = TurboBoost.CheckTarget(booster, hydro, _ => true, _ => true);
        Check(!noSupplies.CanRun && noSupplies.Message != noSeed.Message && !string.IsNullOrWhiteSpace(noSupplies.Message),
            "The selected seed exposes the next resource problem.");
        Check(machine.AdvanceNight() == HydroponicNightResult.NoPower, "the seed waits for power");
        Check(!Boost(), "a seed without power declines turbo");
        Check(machine.TryPutItem(batteryItem, HydroponicDefinition.BatterySlot), "battery placement");
        var charge = (ItemPower)batteryItem.Components.Get<IItemPower>();
        Check(machine.AdvanceNight() == HydroponicNightResult.NoWater && charge.Charge == 32, "no water spends no power");
        Check(!Boost() && charge.Charge == 32 && !seedItem.Components.Get<IItemHydroponicSeed>().IsGrowing,
            "a dry machine declines turbo without spending power or starting the seed");

        var liquid = bottle.Components.Get<ILiquidContainer>();
        liquid.SetAmount(fixture.PureWater, 298000);
        liquid.SetAmount(fixture.Mineral, 1400);
        liquid.SetAmount(fixture.Contaminant, 1000);
        var seed = seedItem.Components.Get<IItemHydroponicSeed>();
        Check(Boost() &&
            seed.Progress == 8 && seed.TargetProgress == 10 && seed.HealthPoints == 8720 && seed.HealthPercent == 87,
            "a targeted turbo activation grows the seed exactly once");
        Check(charge.Charge == 24 && liquid.Contents.GetAmount(fixture.PureWater) == 198666 && liquid.Contents.GetAmount(fixture.Mineral) == 667 &&
            liquid.Contents.GetAmount(fixture.Contaminant) == 667, "minerals precede the proportional one-night liquid draw");
        Check(!machine.TryExportItem(HydroponicDefinition.SeedSlot, out _), "ordinary withdrawal rejects the growing seed");

        using var restored = fixture.Factory.Restore(JObject.Parse(fixture.Factory.SaveToString(hydro)));
        restored.Mount(runtime);
        var resumed = restored.Components.Get<IHydroponicMachine>();
        var grown = resumed.GetSlot(HydroponicDefinition.SeedSlot).Item.Components.Get<IItemHydroponicSeed>();
        Check(grown.IsGrowing && grown.Progress == 8 && grown.TargetProgress == 10 && grown.HealthPoints == 8720, "resume exact plant progress and health");
        NightItemProcessing.RunNormal(new[] { restored });
        Check(resumed.GetSlot(HydroponicDefinition.SeedSlot).IsEmpty, "the night pass harvests the same plant after restore");
        var first = resumed.GetSlot(HydroponicDefinition.Output.Start).Item;
        var second = resumed.GetSlot(HydroponicDefinition.Output.Start + 1).Item;
        Check(first?.Definition.Id.Equals(Product) == true && second?.Definition.Id.Equals(Product) == true && !ReferenceEquals(first, second),
            "harvest created distinct registered item instances");
        var resumedWater = resumed.GetSlot(HydroponicDefinition.WaterSlot).Item.Components.Get<ILiquidContainer>();
        var resumedPower = (ItemPower)resumed.GetSlot(HydroponicDefinition.BatterySlot).Item.Components.Get<IItemPower>();
        Check(resumedWater.Contents.Volume == 99600 && resumedPower.Charge == 16 && charge.Charge == 24, "stock and remaining resources round-trip independently");
    }

    private static void CheckPerennialAndOverflow(ResourceId seedId)
    {
        var fixture = new Farm(new HydroponicCrop(Product, 8, 55, 10, refruitRequired: 4));
        using var hydro = fixture.Factory.Create(HydroponicRules.HydroponicId);
        var machine = hydro.Components.Get<IHydroponicMachine>();
        using var seedItem = fixture.Factory.Create(seedId);
        using var battery = fixture.Factory.Create(Battery);
        using var bottle = fixture.Factory.Create(Water);
        bottle.Components.Get<ILiquidContainer>().SetAmount(fixture.PureWater, 200000);
        Check(machine.TryPutItem(seedItem, HydroponicDefinition.SeedSlot) && machine.TryPutItem(battery, HydroponicDefinition.BatterySlot) &&
            machine.TryPutItem(bottle, HydroponicDefinition.WaterSlot), "perennial inputs accepted");
        Check(!machine.TryPutItem(seedItem, HydroponicDefinition.Output.Start), "the output grid stays read-only to external insertion");
        Check(machine.AdvanceNight() == HydroponicNightResult.Harvested && machine.UnplacedItemCount == 1, "one fruit awaits space in a 54-cell grid");
        var seed = seedItem.Components.Get<IItemHydroponicSeed>();
        Check(seed.IsEstablished && seed.Progress == 0 && seed.TargetProgress == 4, "a perennial resets to the shorter fruiting cycle");

        using var restored = fixture.Factory.Restore(JObject.Parse(fixture.Factory.SaveToString(hydro)));
        var resumed = restored.Components.Get<IHydroponicMachine>();
        Check(resumed.UnplacedItemCount == 1 && resumed.AdvanceNight() == HydroponicNightResult.OutputBlocked, "persist overflow and keep additional cycles bounded");
        using var booster = fixture.Factory.Create("test::item/booster");
        var blocked = fixture.Factory.Save(restored);
        Check(!TurboBoost.TryProcessTarget(booster, restored, _ => true, _ => true) &&
            JToken.DeepEquals(blocked, fixture.Factory.Save(restored)), "blocked output declines turbo without changing the saved machine or its contents");
        int first = HydroponicDefinition.Output.Start;
        Check(resumed.TryExportItem(first, out var exported), "take an actual fruit from the output");
        using (exported)
            Check(resumed.UnplacedItemCount == 0 && !ReferenceEquals(resumed.GetSlot(first).Item, exported), "the waiting fruit fills the freed cell without duplicating it");
        var replanted = resumed.GetSlot(HydroponicDefinition.SeedSlot).Item;
        Check(resumed.AdvanceNight() == HydroponicNightResult.Harvested && ReferenceEquals(replanted, resumed.GetSlot(HydroponicDefinition.SeedSlot).Item),
            "the same established perennial bears a second harvest after restore");
        Check(resumed.TryRemovePlant() && resumed.GetSlot(HydroponicDefinition.SeedSlot).IsEmpty, "explicit plant removal releases the seed slot");
    }

    private static void CheckCustomHarvest()
    {
        var outputs = new[] { new HydroponicHarvestOutput(Product, 2), new HydroponicHarvestOutput(Byproduct, 2) };
        int calls = 0;
        var crop = new HydroponicCrop(Product, 8, 2, 10, context =>
        {
            calls++;
            Check(context.Crop.HarvestItem.Equals(Product) && context.SeedId.Equals(OrchardSeed) && context.MachineId.Equals(HydroponicRules.HydroponicId),
                "custom harvest receives stable definition identities");
            Check(context.HealthPercent == 92 && !context.IsEstablished && context.PreviousProgress == 0 && context.TargetProgress == 8 &&
                context.ProcessingSteps == 8 && context.QualityBonus == 50 && context.DefaultCount == 3,
                "custom harvest reads the ripe cycle and standard yield before committing it");
            return outputs;
        }, customHarvestLimit: 3, nutrientLevel: 100, nutrientRange: 0);
        var fixture = new Farm(crop, harvestQualityBonus: 10);
        using var hydro = fixture.Factory.Create(HydroponicRules.HydroponicId);
        var machine = hydro.Components.Get<IHydroponicMachine>();
        using var seedItem = fixture.Factory.Create(OrchardSeed);
        using var battery = fixture.Factory.Create(Battery);
        using var bottle = fixture.Factory.Create(Water);
        var liquid = bottle.Components.Get<ILiquidContainer>();
        var power = (ItemPower)battery.Components.Get<IItemPower>();
        liquid.SetAmount(fixture.PureWater, 30000);
        Check(machine.TryPutItem(seedItem, HydroponicDefinition.SeedSlot) && machine.TryPutItem(battery, HydroponicDefinition.BatterySlot) &&
            machine.TryPutItem(bottle, HydroponicDefinition.WaterSlot), "custom crop uses normal machine inputs");

        var qualityModule = fixture.Factory.Create(ResourceId.Parse("test::item/quality_module"));
        Check(machine.TryPutItem(qualityModule, hydro.Get<IWorkstationAccess>().FindInput(qualityModule)), "install an independent quality module");
        using var twin = fixture.Factory.Restore(fixture.Factory.SaveToString(hydro));
        var other = twin.Components.Get<IHydroponicMachine>();
        bool rejected = false;
        try { machine.AdvanceNight(); }
        catch (InvalidOperationException error) when (error.Message.Contains("output limit")) { rejected = true; }
        int first = HydroponicDefinition.Output.Start;
        Check(rejected && power.Charge == 32 && liquid.Contents.Volume == 30000 && !seedItem.Components.Get<IItemHydroponicSeed>().IsGrowing &&
            machine.GetSlot(first).IsEmpty && machine.UnplacedItemCount == 0, "over-limit harvest leaves resources, plant and output unchanged");

        outputs[0] = new HydroponicHarvestOutput(Byproduct, 2);
        outputs[1] = new HydroponicHarvestOutput(Product, 1);
        Check(machine.AdvanceNight() == HydroponicNightResult.Harvested, "valid replacement harvest produces multiple registered IDs");
        var original = machine.GetSlot(first).Item;
        Check(original.Definition.Id.Equals(Byproduct) && machine.GetSlot(first + 1).Item.Definition.Id.Equals(Byproduct) &&
            machine.GetSlot(first + 2).Item.Definition.Id.Equals(Product) && machine.GetSlot(first + 3).IsEmpty, "custom counts replace the three default products");

        outputs[0] = new HydroponicHarvestOutput(Product, 2);
        outputs[1] = new HydroponicHarvestOutput(Byproduct, 1);
        Check(other.AdvanceNight() == HydroponicNightResult.Harvested && other.GetSlot(first).Item.Definition.Id.Equals(Product) &&
            other.GetSlot(first + 2).Item.Definition.Id.Equals(Byproduct) && ReferenceEquals(machine.GetSlot(first).Item, original),
            "reusing a definition and output array across machines keeps materialized harvests independent");
        using var restored = fixture.Factory.Restore(fixture.Factory.SaveToString(hydro));
        var resumed = restored.Components.Get<IHydroponicMachine>();
        Check(calls == 3 && resumed.GetSlot(first).Item.Definition.Id.Equals(Byproduct) &&
            resumed.GetSlot(first + 2).Item.Definition.Id.Equals(Product), "saved outputs restore without calling the extension again");
    }

    private static void Check(bool passed, string expected)
    {
        if (!passed) throw new InvalidOperationException("Hydroponic: " + expected);
    }

    private sealed class QualityModule : IMachineModule
    {
        public ModuleStats BaseStats => Contribution;
        public ModuleStats Contribution => new(0, 0, 80);
    }

    private sealed class Farm
    {
        internal readonly ItemFactory Factory;
        internal readonly Matter PureWater, Mineral, Contaminant;

        internal Farm(HydroponicCrop crop, int harvestQualityBonus = 0)
        {
            var chemistry = new ChemicalCatalog();
            PureWater = chemistry.Register(ResourceId.Parse("test::chemical/water"));
            Mineral = chemistry.Register(ResourceId.Parse("test::chemical/mineral"));
            Contaminant = chemistry.Register(ResourceId.Parse("test::chemical/heavy_metal"));
            chemistry.CompleteRegistration();
            var scheduler = new ChemicalScheduler(chemistry);
            scheduler.CompleteRegistration();
            var registry = new ItemRegistry();
            registry.Register(new ItemDefinition(ResourceId.Parse("test::item/booster"), ShapeGrid.SingleCell));
            registry.Register(new HydroponicDefinition(HydroponicRules.HydroponicId, OneCell, PureWater, Mineral, new[] { Contaminant },
                harvestQualityBonus: harvestQualityBonus, harvestCount: HydroponicRules.GetHydroponicHarvestCount));
            registry.Register(new ItemDefinition(ResourceId.Parse("test::item/quality_module"), OneCell,
                b => b.Add<IMachineModule>(new QualityModule())));
            registry.Register(new ItemDefinition(Product, builder => builder.Add<IItemShape>(new ItemShape(OneCell))));
            registry.Register(new ItemDefinition(Byproduct, builder => builder.Add<IItemShape>(new ItemShape(OneCell))));
            registry.Register(new ItemDefinition(Seed, ShapeGrid.SingleCell, builder => builder.Add<IItemHydroponicSeed>(new ItemHydroponicSeed(crop))));
            registry.Register(new ItemDefinition(OrchardSeed, ShapeGrid.SingleCell, builder => builder.Add<IItemHydroponicSeed>(new OrchardSeedComponent(crop))));
            registry.Register(new ItemDefinition(Battery, ShapeGrid.SingleCell, builder => builder.Add<IItemPower>(new ItemPower(32, 32))));
            registry.Register(new ItemDefinition(Water, ShapeGrid.SingleCell, builder => builder.Add<ILiquidContainer>(new LiquidContainer(scheduler))));
            Factory = new ItemFactory(registry);
        }
    }

    // Independently stored mod state. This component has no owner or framework seed base class.
    private sealed class OrchardSeedComponent : IItemHydroponicSeed, IItemStateComponent
    {
        public OrchardSeedComponent(HydroponicCrop crop) { Crop = crop; }
        public HydroponicCrop BaseCrop => Crop;
        public HydroponicCrop Crop { get; }
        public bool IsGrowing => Progress > 0 || IsEstablished;
        public bool IsEstablished { get; private set; }
        public int Progress { get; private set; }
        public int TargetProgress => IsEstablished ? Crop.RefruitRequired : Crop.GrowthRequired;
        public int HealthPoints { get; private set; }
        public int HealthPercent => HealthPoints / 100;
        public void Grow(int progress, int healthPoints)
        {
            Progress = progress;
            HealthPoints = healthPoints;
        }
        public void Refruit()
        {
            IsEstablished = true;
            Grow(0, Crop.StartingHealth * 100);
        }

        public string StateKey => "orchard::component/seed";
        public int SchemaVersion => 1;
        public JObject SaveData() => new JObject { ["growth"] = Progress, ["health"] = HealthPoints, ["mature"] = IsEstablished };
        public void ReadData(JObject data, int schemaVersion)
        {
            IsEstablished = data.Value<bool>("mature");
            Grow(data.Value<int>("growth"), data.Value<int>("health"));
        }
    }
}
