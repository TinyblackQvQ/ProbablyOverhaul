using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Scavenging;

internal static class GameplayOpennessChecks
{
    static ResourceId Id(string s) => ResourceId.Parse(s);
    static readonly ResourceId coldItem = Id("audit::item/cold_target");
    static readonly ResourceId cellId = Id("audit::item/cell");
    static readonly ResourceId cardId = Id("ps::item/sec_keycard");
    static RefrigeratedProductRule coldRule;
    static readonly List<string> produced = new();
    static readonly HydroponicCrop registeredCrop = new(Id("ps::item/wine_berry"), 12, 4, 20,
        _ => Array.Empty<HydroponicHarvestOutput>());
    static HandlerSlot<Action<AnimalEnclosureMoveContext>> enclosureSlot;
    static int enclosureCalls;

    sealed class ProbeMod : ContentMod
    {
        private readonly int maxSlots;
        public ProbeMod(int maxSlots = 10) : base("audit") { this.maxSlots = maxSlots; }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            AquaticProviderChecks.Configure(plan);
            plan.OnRegister(AgricultureFlows.HydroponicCrops, w => w.Register(new HydroponicCropDefinition(Id("audit::hydroponic_crop/example"), registeredCrop)));
            plan.OnPostRegister(AgricultureFlows.EnclosureMovement, w =>
            {
                enclosureSlot = AgricultureFlows.EnclosureGrowOrMove;
                w.ReplaceMain(enclosureSlot, _ => {});
                w.Edit(enclosureSlot).RegAfter((ref FunctionCall<AnimalEnclosureMoveContext, ValueTuple> c) => enclosureCalls++);
            });
            plan.OnRegister(BuiltInFlows.RefrigeratedGoods, w =>
            {
                coldRule = new RefrigeratedProductRule(Id("audit::refrigerated_product/cold"), matcher: _ => false);
                w.Register(coldRule);
                w.Edit(coldRule.MatchSpecificityHandler).RegAfter((ref FunctionCall<(ItemDefinition First, CategoryRegistry Second), int> c) =>
                {
                    if (c.Arguments.First.Id.Equals(coldItem)) c.Result = 100;
                });
            });
            plan.OnRegister(BuiltInFlows.OutsideDestinations, w => w.Register(new Destination()));
            plan.OnRegister(BuiltInFlows.Items, w =>
            {
                var battery = new ItemDefinition(cellId, ShapeGrid.SingleCell, b => b.Add<IItemPower>(new StoredItemPower(200, 200)));
                battery.AddCategory(w.Categories.Get(Id("ps::category/power_source")));
                w.Register(battery);
            });
            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                w.Register(new ItemDefinition(coldItem, ShapeGrid.SingleCell, _ => {}));
                w.Items.Get(Id("ps::item/ras")).Extend(b =>
                {
                    if (!b.TryGet<IAquaticHabitat>(out var original)) throw new InvalidOperationException();
                    b.Set<IAquaticHabitat>(new Habitat(original));
                });
                ((ToolboxDefinition)w.Items.Get(Id("ps::item/toolbox"))).MaxSlots = maxSlots;
                w.ReplaceMain(((BottlePrinterDefinition)w.Items.Get(Id("ps::item/bottle_printer"))).PrintHandler, _ => true);
            });
            plan.OnRegister(BuiltInFlows.BottlePrinterRecipes, w =>
                w.Register(new BottlePrinterRecipeDefinition(Id("audit::bottle_recipe/first"), Id("ps::item/large_bottled_water"), 1, 0, -1, "extra", "Extra", "extra", "Extra")));
            plan.OnRegister(BuiltInFlows.KeycardPrograms, w =>
            {
                foreach (var code in new[] { "first", "second" })
                {
                    var program = new KeycardProgramDefinition(Id("audit::keycard_program/" + code), code, null, "sec_keycard", 50, 120, 50, 0, 0)
                    { TargetKeycardId = cardId, RegisterCardItem = false };
                    w.Register(program);
                    w.Edit(program.OnProducedHandler).RegAfter((ref FunctionCall<KeycardProducedContext, ValueTuple> c) => produced.Add(code));
                }
            });
        }
    }

    sealed class EqualSource
    {
        public override bool Equals(object other) => other is EqualSource;
        public override int GetHashCode() => 1;
    }

    sealed class Destination : OutsideDestinationDefinition, IScavengingToolDrops
    {
        public HandlerSlot<Action<SearchFind>> ToolDrops { get; }
        public Destination() : base(OutingEvents.Dump, "test_dump", _ => {})
        {
            ToolDrops = DefineFunction<Action<SearchFind>>(_ => {}, nameof(ToolDrops));
        }
    }

    sealed class RepeatableRandom : Random
    {
        public override int Next(int maxValue) => 0;
    }

    sealed class BudgetEnvironment : IEnvironmentTemperature
    {
        public TemperatureConditions? AtSlot(int index) => new TemperatureConditions(70, heatMillijoulesPerSecond: 25);
    }

    sealed class ThermalBody : IItemTemperature, IThermalExchangeBody
    {
        public double Temperature { get; private set; } = 20;
        public bool HasThermalMass => true;
        public double AmbientRetentionPerSecond => 1;
        public double Received { get; private set; }
        public bool SetTemperature(double value) { Temperature = value; return true; }
        public void ObserveEnvironment(TemperatureConditions? conditions) {}
        public bool ExchangeTo(double next) => SetTemperature(next);
        public bool ExchangeHeat(double target, double energy) { Received += energy; return SetTemperature(Temperature + energy / 10); }
    }

    sealed class Habitat : IAquaticHabitatConditions
    {
        readonly IAquaticHabitat original;
        public Habitat(IAquaticHabitat original) => this.original = original;
        public AnimalEnclosure Enclosure => original.Enclosure;
        public int Reads { get; private set; }
        public void GetTankCondition(out bool water, out float ratio, out float waste, out bool powered)
        { Reads++; water = powered = true; ratio = 1; waste = 0; }
    }
    sealed class Info : IItemInfoWriter
    {
        public readonly List<string> Lines = new();
        public void Add(ItemInfoEntry entry) => Lines.Add(entry.Text);
    }

    public class CustomTank : System.Reflection.DispatchProxy, IRasTankCycle
    {
        public int Calls;
        public ProcessCheck ProcessTank(bool execute) { Calls++; return ProcessCheck.Ready(); }
        protected override object Invoke(System.Reflection.MethodInfo method, object[] args) =>
            throw new InvalidOperationException("Unexpected machine operation: " + method.Name);
    }

    sealed class ThrowingBill : IReservableElectricityAccount
    {
        public long BillingDay => 1;
        public IModifiableProperty<decimal> RateMultiplier { get; } = new ModifiableProperty<decimal>(1m, (a,b) => a * b);
        public long DayUnits { get; private set; }
        public long NightUnits => 0;
        public long OverdueCredits => 0;
        public long AmountDue => DayUnits;
        public bool Suspended => false;
        public bool CanRecord(int units, decimal rate) => true;
        public int MaxRecordableUnits(decimal rate) => 100;
        public bool TryRecord(int units, decimal rate) { DayUnits += units; return true; }
        public void Settle(bool paid) {}
        public PowerReservation ReserveUpTo(int maximum, decimal rate) => new(maximum,
            commit => { if (commit) DayUnits += maximum; }, () => throw new ArithmeticException("bill listener"));
    }

    sealed class LayeredPower : IReservableItemPower
    {
        public int Charge = 2;
        public Action Changed;
        public int Available => Charge;
        public bool CanSupply(int amount) => amount <= Charge;
        public bool TrySupply(int amount) => throw new InvalidOperationException();
        public int TrySupplyUpTo(int maximum) => throw new InvalidOperationException();
        public PowerReservation ReserveUpTo(int maximum)
        {
            int amount = Math.Min(Charge, maximum);
            if (amount == 0) return null;
            var backing = new PowerReservation(amount, commit => { if (commit) Charge -= amount; }, () => Changed?.Invoke());
            Action notify = null;
            return new PowerReservation(amount, commit => notify = backing.Resolve(commit), () => notify?.Invoke());
        }
    }

    static void Expect(bool condition, string failure)
    {
        if (!condition) throw new InvalidOperationException(failure);
    }
    static void ExpectFrozen(Action edit)
    {
        try { edit(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("A published rule was still editable.");
    }

    private static void CheckHosts(ContentRegistration reg)
    {
        var env = new ThermalBody();
        var heat = new ItemHeatExchange(env);
        heat.Bind(null, 0, new ItemTemperatureScope(new BudgetEnvironment(), null));
        heat.OnFixedUpdate(1);
        Expect(env.Received == 25 && env.Temperature == 22.5, "Heat source did not pass its budget to an external body.");
        heat.Release();

        var a = new LayeredPower();
        var b = new LayeredPower();
        bool notified = false;
        a.Changed = () => { notified = true; Expect(b.Charge == 1, "Wrapped account notified before the entire draw was settled."); };
        Expect(PowerSupply.TrySupplyAcross(new IItemPower[] { a, b }, 3) && notified, "Wrapped power reservations did not settle.");

        using var ras = reg.ItemFactory.Create(Id("ps::item/ras"));
        using var eel = reg.ItemFactory.Create(Id("ps::item/eel"));
        var habitat = (Habitat)ras.Get<IAquaticHabitat>();
        Expect(habitat.Enclosure.TryPlace(eel), "Unable to place a fish in the external habitat.");
        var info = new Info();
        ItemInformation.Write(eel, ItemInfoView.Details, info);
        Expect(habitat.Reads > 0 && !info.Lines.Any(line => line.Contains("Suffocat", StringComparison.OrdinalIgnoreCase)),
            "Fish ignored the condition provider installed on its habitat.");
        var tank = System.Reflection.DispatchProxy.Create<IRasMachine, CustomTank>();
        var definition = (RasDefinition)ras.Definition;
        Expect(definition.ProcessTankHandler.Value(new RasProcessContext(tank, ItemProcessTrigger.Overnight, false)).CanRun
            && ((CustomTank)tank).Calls == 1, "The default tank hook ignored its external machine.");
        using var waterBottle = reg.ItemFactory.Create(Id("ps::item/bottled_water"));
        var liquid = waterBottle.Get<ILiquidContainer>();
        _ = definition.TreatWaterHandler.Value(new RasTreatmentContext(tank, liquid, 1, 0, false, 100000, null));
        Expect(liquid.Contents.GetAmount(reg.Chemicals.Get(RasWaterCycle.WasteId)) > 0, "External RAS failed to apply the default water treatment.");
        var rules = reg.Results.Get(AgricultureFlows.RasRemediations);
        ExpectFrozen(() => rules[0].Priority++);
        var waterRule = reg.Results.Get(BuiltInFlows.WaterTreatments)[0];
        ExpectFrozen(() => waterRule.ParticleSize++);

        var setup = new NewGameSetup(reg.NewGame, reg.Perks, false);
        setup.TrySelectScenario(Id("ps::scenario/apprentice")); setup.SelectDifficulty(Id("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), reg);
        var account = new ThrowingBill();
        run.Shop.Set<IShopElectricityAccount>(account);
        using var converterItem = reg.ItemFactory.Create(Id("ps::item/current_converter"));
        Expect(run.Shop.Counter.PlaceInFirstSpace(converterItem), "Cannot place converter.");
        var converter = converterItem.Get<ICurrentConverter>();
        var reservation = ((IReservableItemPower)converter).ReserveUpTo(2);
        int before = converterItem.Components.InformationVersion;
        try { reservation.Commit(); throw new InvalidOperationException("Missing bill listener failure."); }
        catch (ArithmeticException) {}
        Expect(converter.MeteredUnits == 2 && account.DayUnits == 2 && converterItem.Components.InformationVersion != before,
            "A failed bill notification suppressed the converter's own state invalidation.");
        before = converterItem.Components.InformationVersion;
        try { converter.TrySupply(1); throw new InvalidOperationException("Missing exact-draw listener failure."); }
        catch (ArithmeticException) {}
        Expect(converter.MeteredUnits == 3 && account.DayUnits == 3 && converterItem.Components.InformationVersion != before,
            "A single-source draw published only half of the transaction.");

        var drops = new List<ResourceId>();
        run.Player.Get<ScavengingRisk>().ChangeToolCount(Id("ps::outing_tool/screwdriver"), 1);
        var destination = (Destination)reg.Results.Get(BuiltInFlows.OutsideDestinations).Single(route => route.Id.Equals(OutingEvents.Dump));
        destination.ToolDrops.Value(new SearchFind(run.Shop, new RepeatableRandom(), id => { drops.Add(id); return true; }, () => {}));
        Expect(drops.Contains(Id("ps::item/nuts_metal")), "Replacing the dump bypassed the registered tool drops.");
    }

    internal static void Run()
    {
        using var bus = new EventBus(e => throw e);
        var reg = new ContentRegistration(new ItemRegistry(), bus);
        reg.Load(new ContentMod[] { new BaseGameContent(), new ProbeMod() });
        var enclosure = reg.Results.Get(AgricultureFlows.EnclosureMovement);
        Expect(ReferenceEquals(enclosure, enclosureSlot), "Post-registration found the wrong enclosure movement slot.");
        // A registered replacement makes the empty context independent of inventory placement.
        enclosure.Value(default);
        Expect(enclosureCalls == 1, "The movement hook registered in its own flow did not run.");
        using var toolboxItem = reg.ItemFactory.Create(Id("ps::item/toolbox"));
        var toolbox = (Toolbox)toolboxItem.Get<IItemMachine>();
        int expansions = 0;
        while (toolbox.TryUnlockSlot(1)) expansions++;
        Expect(expansions == 7 && toolbox.UnlockedCount == 10 && toolbox.SlotCount == 10 && toolbox.IsSocketSlot(9)
            && toolbox.GetSlot(9) != null, "Toolbox accepted payment for a missing slot.");
        var catalog = new ChemicalCatalog();
        var local = catalog.Register(Id("audit::chemical/local"));
        catalog.CompleteRegistration();
        var other = new ChemicalCatalog();
        var foreign = other.Register(Id("audit::chemical/foreign"));
        other.CompleteRegistration();
        var ran = new List<string>();
        var a = new ChemicalRecipe(Id("audit::chemical_recipe/a"), 1, new[] { local }, _ => ran.Add("a"));
        var b = new ChemicalRecipe(Id("audit::chemical_recipe/b"), 2, new[] { local }, _ => ran.Add("b"));
        var scheduler = new ChemicalScheduler(catalog);
        scheduler.Register(a); scheduler.Register(b); scheduler.CompleteRegistration();
        ExpectFrozen(() => a.Order = 3);
        var sample = new LiquidReaction(catalog);
        sample.SetAmount(local, 1);
        scheduler.CalculateNext(sample);
        Expect(ran.SequenceEqual(new[] { "a", "b" }), "A rejected edit changed the chemical schedule.");
        ExpectFrozen(() => a.SetEntryComponents(foreign));
        using var cold = reg.ItemFactory.Create(coldItem);
        Expect(coldRule.MatchSpecificityHandler.Value(cold.Definition, reg.Categories) == 100 && cold.TryGet<IRefrigeratedProduct>(out _),
            "Final cold matcher was ignored for a late-registered item.");
        using var machine = reg.ItemFactory.Create(Id("ps::item/desequencer"));
        using var cell = reg.ItemFactory.Create(cellId);
        using var chip = reg.ItemFactory.Create(Id("audit::item/crypto_module_first"));
        using var blank = reg.ItemFactory.Create(Id("ps::item/blank_keycard"));
        var station = machine.Get<IWorkstationAccess>();
        if (!station.TryPutItem(cell, 0) || !station.TryPutItem(chip, Desequencer.Chip) || !station.TryPutItem(blank, Desequencer.Input)
            || !machine.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight))
            throw new InvalidOperationException("Card processing could not start.");
        using var replacementChip = reg.ItemFactory.Create(Id("audit::item/crypto_module_second"));
        Expect(produced.Count == 0 && station.TryExportItem(Desequencer.Chip, out _) && station.TryPutItem(replacementChip, Desequencer.Chip),
            "Cannot change the chip after a card job started.");
        using var resumed = reg.ItemFactory.Restore(reg.ItemFactory.Save(machine));
        Expect(resumed.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight), "Saved job could not complete.");
        Expect(produced.SequenceEqual(new[] { "first" }) && resumed.Get<IWorkstationAccess>().GetSlot(Desequencer.Output).Item.Definition.Id.Equals(cardId),
            "Shared card output dispatched another chip's production callback.");

        using var printerItem = reg.ItemFactory.Create(Id("ps::item/bottle_printer"));
        using var printCell = reg.ItemFactory.Create(cellId);
        var printer = printerItem.Get<IBottlePrinter>();
        var trays = printerItem.Get<IItemMachine>();
        var commands = printerItem.Get<IItemCommands>();
        Expect(!commands.CanExecute(2) && trays.TryPutItem(printCell, 0) && commands.CanExecute(2), "Button and print admission diverged.");
        Expect(printer.Print(BottleSize.Small) && trays.GetSlot(1).Item.Definition.Id.Equals(Id("ps::item/small_bottled_water")),
            "Legacy size selection followed the sorted index.");
        var recipe = reg.Results.Get(BuiltInFlows.BottlePrinterRecipes)[Id("ps::bottle_recipe/normal")];
        ExpectFrozen(() => recipe.PowerCost = 100);
        using var seed = reg.ItemFactory.Create(Id("ps::item/bloomberry_seed"));
        var editable = seed.Get<IEditableHydroponicSeed>();
        editable.SetBaseCrop(new HydroponicCrop(Id("ps::item/wine_berry"), 13, 3, 21));
        using var restoredData = reg.ItemFactory.Restore(reg.ItemFactory.Save(seed));
        Expect(restoredData.Get<IItemHydroponicSeed>().BaseCrop.GrowthRequired == 13, "Lost per-seed custom crop data.");
        editable.SetBaseCrop(registeredCrop);
        using var restoredRule = reg.ItemFactory.Restore(reg.ItemFactory.Save(seed));
        Expect(ReferenceEquals(restoredRule.Get<IItemHydroponicSeed>().BaseCrop, registeredCrop), "Lost registered harvest behaviour.");
        using var fruit = reg.ItemFactory.Create(Id("ps::item/wine_berry"));
        var modifiers = fruit.Get<IHarvestCompositionModifiers>();
        var water = reg.Chemicals.Get(Id("ps::chemical/water"));
        int calls = 0;
        modifiers.SetModifier("one", x => { calls++; x.SetAmount(water, 10); });
        modifiers.SetModifier("two", x => x.AddAmount(water, 8));
        var ingredient = fruit.Get<IBlendableIngredient>();
        Expect(ingredient.Composition.GetAmount(water) == 18 && ingredient.Composition.GetAmount(water) == 18 && calls == 1,
            "Composition edits repeated during reads.");
        modifiers.SetModifier("one", x => x.SetAmount(water, 20));
        Expect(ingredient.Composition.GetAmount(water) == 28 && modifiers.RemoveModifier("two") && ingredient.Composition.GetAmount(water) == 20,
            "Replacing or removing an individual contribution affected another source.");
        var sourceA = new EqualSource();
        var sourceB = new EqualSource();
        modifiers.SetModifier(sourceA, x => x.AddAmount(water, 3));
        modifiers.SetModifier(sourceB, x => x.AddAmount(water, 7));
        Expect(ingredient.Composition.GetAmount(water) == 30 && modifiers.RemoveModifier(sourceA) && ingredient.Composition.GetAmount(water) == 27,
            "Equal source values must retain distinct modifier identities.");

        CheckHosts(reg);
        AquaticProviderChecks.Run(reg);
        var compact = new ContentRegistration(new ItemRegistry(), bus);
        compact.Load(new ContentMod[] { new BaseGameContent(), new ProbeMod(2) });
        using var small = compact.ItemFactory.Create(Id("ps::item/toolbox"));
        using var smallRestored = compact.ItemFactory.Restore(compact.ItemFactory.Save(small));
        Expect(smallRestored.Get<IQuickToolSlots>().UnlockedCount == 2 && smallRestored.Get<IItemMachine>().SlotCount == 2,
            "A short toolbox could not restore its own starting state.");
        Console.WriteLine("PASS gameplay public extension contracts");
    }
}
