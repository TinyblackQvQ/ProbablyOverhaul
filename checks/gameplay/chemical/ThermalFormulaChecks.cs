using System;
using System.Diagnostics;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json.Linq;

static class ThermalFormulaChecks
{
    private static int assertions;
    private static ResourceId Id(string kind, string name) => new ResourceId("thermal", kind, name);
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    private static void Near(double a, double b, string message) => Check(Math.Abs(a - b) < 1e-8, message);
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { assertions++; return; } throw new Exception("Expected " + typeof(T).Name); }
    internal static void Run()
    {
        var catalog = new ChemicalCatalog();
        var a = catalog.Register(Id("chemical", "a"));
        var b = catalog.Register(Id("chemical", "b"), density: 2, specificHeatCapacity: 3);
        var c = catalog.Register(Id("chemical", "c"));
        Check(a.Density == 1 && a.SpecificHeatCapacity == 1, "thermal properties always exist with unit defaults");
        Expect<ArgumentOutOfRangeException>(() => a.Density = 0);
        Expect<ArgumentOutOfRangeException>(() => a.SpecificHeatCapacity = double.NaN);
        Expect<ArgumentOutOfRangeException>(() => catalog.Register(Id("chemical", "bad"), density: double.PositiveInfinity));
        catalog.CompleteRegistration();
        Expect<InvalidOperationException>(() => b.Density = 1);
        var cold = new GameLiquid(catalog, -10, new[] { new ChemicalAmount(a, 1000) });
        Check(cold.EnergyMillijoules == -10000, "0C reference uses signed mJ");
        Near(cold.HeatCapacityMillijoulesPerKelvin, 1000, "µL density and heat-capacity units cancel to mJ/K");
        var largest = new GameLiquid(catalog, 100, new[] { new ChemicalAmount(a, int.MaxValue) });
        Check(largest.EnergyMillijoules == 214748364700L, "Int32 maximum volume is multiplied in a wider representation");
        var precise = new GameLiquid(catalog, 20.1, new[] { new ChemicalAmount(a, 1), new ChemicalAmount(c, 999) });
        Near(precise.Temperature, 20.1, "batch composition does not round temperature after each tiny part");
        Check(precise.EnergyMillijoules == 20100, "whole-sample energy rounded once from current temperature/capacity");
        var normal = new GameLiquid(catalog, 20, new[] { new ChemicalAmount(a, 1000) });
        var hot = new GameLiquid(catalog, 80, new[] { new ChemicalAmount(c, 3000) });
        var mixed = LiquidThermodynamics.Mix(normal, hot);
        Near(mixed.Temperature, 65, "default thermal properties reproduce volume-weighted mixing");
        Check(mixed.EnergyMillijoules == normal.EnergyMillijoules + hot.EnergyMillijoules && normal.Volume == 1000 && hot.Volume == 3000,
            "pure mixing conserves integer energy and never modifies either input");
        var denseHot = new GameLiquid(catalog, 80, new[] { new ChemicalAmount(b, 1000) });
        Near(LiquidThermodynamics.Mix(normal, denseHot).Temperature, 500000d / 7000, "custom density/specific heat affect temperature");
        Expect<OverflowException>(() => LiquidThermodynamics.Mix(largest, new GameLiquid(catalog, 20, new[] { new ChemicalAmount(a, 1) })));
        Expect<OverflowException>(() => new GameLiquid(catalog, double.MaxValue, new[] { new ChemicalAmount(a, 2) }));
        Expect<OverflowException>(() => LiquidThermodynamics.QuantizeMillijoules(double.NaN));
        Expect<OverflowException>(() => LiquidThermodynamics.QuantizeMillijoules(9223372036854775808d));

        var reaction = new LiquidReaction(catalog); reaction.Load(normal);
        Check(reaction.AddEnergyMillijoules(1000) && reaction.EnergyMillijoules == 21000, "explicit heat input uses signed checked integer energy");
        Near(reaction.Temperature, 21, "explicit heat input changes whole-sample temperature");
        Check(reaction.TryConsume(a, 500) && reaction.EnergyMillijoules == 10500, "ordinary consumption carries away heat at the current temperature");
        Near(reaction.Temperature, 21, "ordinary consumption preserves native temperature");
        Check(!reaction.TryConsume(a, 501) && reaction.GetAmount(a) == 500, "insufficient consumption changes nothing");
        Check(reaction.TryConvert(a, 100, b, 50), "safe conversion supports different densities and yields");
        Near(reaction.Temperature, 21, "default reaction conversion preserves temperature");
        Near(reaction.Contents.HeatCapacityMillijoulesPerKelvin, 700, "conversion updates total heat capacity incrementally");
        Check(reaction.EnergyMillijoules == 14700, "conversion maintains matching mJ data");
        reaction.Load(largest);
        Expect<OverflowException>(() => reaction.AddAmount(a, 1));
        Check(reaction.GetAmount(a) == int.MaxValue && reaction.Temperature == 100, "safe addition rejects overflow before mutation");
        reaction.Load(new GameLiquid(catalog, 20, new[] { new ChemicalAmount(a, 5), new ChemicalAmount(c, int.MaxValue) }));
        Expect<OverflowException>(() => reaction.TryConvert(a, 1, c, 1));
        Check(reaction.GetAmount(a) == 5 && reaction.GetAmount(c) == int.MaxValue, "conversion preflight does not consume before output validation");
        Check(reaction.TryConvert(a, 2, a, 1) && reaction.GetAmount(a) == 4, "same-component conversion uses its net change");
        var empty = new LiquidReaction(catalog);
        Expect<InvalidOperationException>(() => empty.AddEnergyMillijoules(1));
        Check(empty.Temperature == 20 && empty.EnergyMillijoules == 0, "empty heat error leaves defaults intact");

        var formula = new ReactionFormula(new[] { new ChemicalAmount(a, 2), new ChemicalAmount(b, 1) },
            new[] { new ChemicalAmount(c, 3) }, maximumBatchesPerRound: 2, energyMillijoulesPerBatch: 2000);
        reaction.Load(new GameLiquid(catalog, 20, new[] { new ChemicalAmount(a, 10), new ChemicalAmount(b, 3) }));
        Check(formula.Apply(reaction) == 2 && reaction.GetAmount(a) == 6 && reaction.GetAmount(b) == 1 && reaction.GetAmount(c) == 6,
            "typed ratios honor input quantities and per-round batch bound");
        Near(reaction.Temperature, 20 + 4000d / 18, "reaction energy is applied after composition conversion");
        Check(reaction.EnergyMillijoules == 4360, "per-batch energy summed in long mJ");
        Check(normal.EnergyMillijoules == 20000 && normal.GetAmount(a) == 1000, "formula cannot change loaded source sample");
        var overflowFormula = new ReactionFormula(new[] { new ChemicalAmount(a, 1) }, new[] { new ChemicalAmount(c, 1) });
        reaction.Load(new GameLiquid(catalog, 20, new[] { new ChemicalAmount(a, 2), new ChemicalAmount(c, int.MaxValue) }));
        Expect<OverflowException>(() => overflowFormula.Apply(reaction));
        Check(reaction.GetAmount(a) == 2 && reaction.GetAmount(c) == int.MaxValue, "all formula outputs validated before any input changes");
        var duplicate = new ReactionFormula(new[] { new ChemicalAmount(a, 1), new ChemicalAmount(a, 2) }, new[] { new ChemicalAmount(c, 1) });
        reaction.Load(new GameLiquid(catalog, 20, new[] { new ChemicalAmount(a, 3) }));
        Check(duplicate.Apply(reaction) == 1 && reaction.GetAmount(a) == 0 && reaction.GetAmount(c) == 1, "duplicate coefficients combine at registration");
        Check(duplicate.Apply(reaction) == 0, "insufficient formula inputs are a no-op");
        Expect<ArgumentException>(() => new ReactionFormula(new[] { new ChemicalAmount(a, 0) }, Array.Empty<ChemicalAmount>()));
        Expect<ArgumentOutOfRangeException>(() => new ReactionFormula(new[] { new ChemicalAmount(a, 1) }, null, maximumBatchesPerRound: 0));

        CheckCapacityCancellation(); CheckContentRegistration(); CheckItem(schedulerCatalog: catalog, initial: normal, chemical: a);
        CheckPhaseChangeThermodynamics();
        Measure(formula, reaction, a, b);
        Console.WriteLine($"THERMAL/FORMULA PASS {assertions} assertions. New core contracts, no old API replacement or Unity claim.");
    }
    private static void CheckCapacityCancellation()
    {
        var catalog = new ChemicalCatalog();
        var big = catalog.Register(Id("chemical", "big"), specificHeatCapacity: 1e16);
        var small = catalog.Register(Id("chemical", "small")); catalog.CompleteRegistration();
        var source = new GameLiquid(catalog, 0, new[] { new ChemicalAmount(big, 1), new ChemicalAmount(small, 3) });
        var work = new LiquidReaction(catalog); work.Load(source);
        Check(work.TryConsume(big, 1) && work.Contents.HeatCapacityMillijoulesPerKelvin == 3,
            "removing a dominant component retains small heat capacities without scanning");
        work.Load(source);
        var formula = new ReactionFormula(new[] { new ChemicalAmount(big, 1) }, Array.Empty<ChemicalAmount>());
        Check(formula.Apply(work) == 1 && work.Contents.HeatCapacityMillijoulesPerKelvin == 3,
            "formula uses the compensated aggregate rather than a collapsed scalar delta");
    }
    private static void CheckContentRegistration()
    {
        var registry = new ItemRegistry(); using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(registry, events); var mod = new ThermalMod();
        content.Load(new[] { mod });
        var work = new LiquidReaction(content.Chemicals);
        work.Load(new GameLiquid(content.Chemicals, 20, new[] { new ChemicalAmount(mod.A, 2) }));
        Check(content.Chemistry.CalculateNext(work) && work.GetAmount(mod.B) == 3, "typed formula registers through the actual Content lifecycle");
        Check(mod.A.Density == 2 && mod.A.SpecificHeatCapacity == 4, "registration arguments and Post edits establish thermal properties");
    }
    private sealed class ThermalMod : ContentMod
    {
        internal ProbablyOverhaul.Chemistry.Chemical A, B;
        internal ThermalMod() : base("ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Chemicals, RegisterChemicals);
            plan.OnPostRegister(BuiltInFlows.Chemicals, PostChemicalRegister);
            plan.OnRegister(BuiltInFlows.ChemicalRecipes, RegisterChemicalRecipes);
        }

        private void RegisterChemicals(ChemicalWriter c) { A = c.RegisterChemical("a", density: 2, specificHeatCapacity: 3); B = c.RegisterChemical("b"); }
        private void PostChemicalRegister(ChemicalWriter c) => A.SpecificHeatCapacity = 4;
        private void RegisterChemicalRecipes(ChemicalRecipeWriter c) => c.RegisterChemicalRecipe("ratio", 0,
            new ReactionFormula(new[] { new ChemicalAmount(A, 2) }, new[] { new ChemicalAmount(B, 3) }));
    }
    private static void CheckItem(ChemicalCatalog schedulerCatalog, GameLiquid initial, ProbablyOverhaul.Chemistry.Chemical chemical)
    {
        var scheduler = new ChemicalScheduler(schedulerCatalog); scheduler.CompleteRegistration();
        var registry = new ItemRegistry(); var factory = new ItemFactory(registry);
        var id = Id("item", "heated");
        registry.Register(new ItemDefinition(id, ShapeGrid.SingleCell, builder => builder.Add<ILiquidContainer>(new LiquidContainer(scheduler, initial))));
        using var item = factory.Create(id); var liquid = (LiquidContainer)item.Components.Get<ILiquidContainer>();
        item.OnFixedUpdate(1); Check(!liquid.NeedsReaction, "empty recipe service reaches stable state");
        int notices = 0; liquid.Changed += _ => notices++;
        Check(!liquid.AddEnergyMillijoules(0) && notices == 0 && !liquid.NeedsReaction, "zero heating does not wake or notify");
        Check(liquid.AddEnergyMillijoules(-30000) && notices == 1 && liquid.NeedsReaction && liquid.Contents.Temperature == -10,
            "actual cooling invalidates once and supports negative temperature/energy");
        var saved = factory.Save(item); using var restored = factory.Restore(saved);
        Check(restored.Components.Get<ILiquidContainer>().Contents.EnergyMillijoules == -10000 &&
            JToken.DeepEquals(factory.Save(restored), saved), "schema2 restores derived energy without changing the shared-table format");
        Expect<OverflowException>(() => liquid.SetTemperature(double.MaxValue));
        Check(liquid.Contents.Temperature == -10 && notices == 1, "thermal overflow never publishes a half-written live item");
    }
    private static void CheckPhaseChangeThermodynamics()
    {
        var registry = new ItemRegistry(); using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(registry, events);
        ProbablyOverhaul.Chemistry.Chemical water = null, steam = null, ice = null, solute = null;
        content.Load(new[] { new PhaseChangeMod(
            c =>
            {
                water = c.RegisterChemical("water", boilingPoint: 100, freezingPoint: 0, specificHeatCapacity: 4);
                solute = c.RegisterChemical("solute", specificHeatCapacity: 2);
                steam = c.RegisterChemical("steam");
                ice = c.RegisterChemical("ice");
                steam.DisappearOnBoiling = false;
                ice.DisappearOnFreezing = false;
            },
            c =>
            {
                water.BoilingProduct = steam;
                water.FreezingProduct = ice;
            }) });
        var scheduler = content.Chemistry;
        var items = new ItemFactory(registry);
        var flaskDef = new ItemDefinition(Id("item", "phase_flask"), ShapeGrid.SingleCell, b =>
            new LiquidContainer(scheduler, new GameLiquid(content.Chemicals, 20,
                new[] { new ChemicalAmount(water, 100), new ChemicalAmount(solute, 100) })).Register(b));
        using var flask = items.Create(flaskDef);
        var container = (LiquidContainer)flask.Components.Get<ILiquidContainer>();
        var exchange = (IThermalExchangeBody)container;

        // First heat step crosses 100C -> should clamp at 100C and convert absorbed heat into steam.
        Check(exchange.ExchangeTo(150), "heating past boiling point transforms phase");
        Near(container.Temperature, 100, "aqueous mixture clamps at 100C while water remains");
        Check(container.Contents.GetAmount(water) < 100 && container.Contents.GetAmount(steam) == 100 - container.Contents.GetAmount(water),
            "evaporated water converts to registered BoilingProduct according to latent heat");
        for (int i = 0; i < 60 && container.Contents.GetAmount(water) > 0; i++) exchange.ExchangeTo(160);
        Check(container.Contents.GetAmount(water) == 0 && container.Contents.GetAmount(steam) == 100, "water finishes boiling into steam");
        exchange.ExchangeTo(160);
        Check(container.Temperature > 120, "after volatile liquid finishes boiling, mixture climbs above 120C");

        // Now verify disappearance when BoilingProduct is null, and cooling conversion with FreezingProduct.
        var openCatalog = new ChemicalCatalog();
        var aq = openCatalog.Register(Id("chemical", "aq"), boilingPoint: 100, freezingPoint: 0, specificHeatCapacity: 1);
        var salt = openCatalog.Register(Id("chemical", "salt"), specificHeatCapacity: 1);
        var solidIce = openCatalog.Register(Id("chemical", "solid_ice"), specificHeatCapacity: 1);
        aq.FreezingProduct = solidIce;
        openCatalog.CompleteRegistration();
        var openScheduler = new ChemicalScheduler(openCatalog); openScheduler.CompleteRegistration();
        using var vial = items.Create(new ItemDefinition(Id("item", "open_flask"), ShapeGrid.SingleCell, b =>
            new LiquidContainer(openScheduler, new GameLiquid(openCatalog, 20,
                new[] { new ChemicalAmount(aq, 20), new ChemicalAmount(salt, 50) })).Register(b)));
        var openContainer = (LiquidContainer)vial.Components.Get<ILiquidContainer>();
        var openExchange = (IThermalExchangeBody)openContainer;
        for (int i = 0; i < 120 && openContainer.Contents.GetAmount(aq) > 0; i++)
        {
            openExchange.ExchangeTo(150);
            if (openContainer.Contents.GetAmount(aq) > 0) Near(openContainer.Temperature, 100, "untargeted volatile liquid clamps at boiling point while evaporating");
        }
        Check(openContainer.Contents.GetAmount(aq) == 0 && openContainer.Contents.Volume == 50, "untargeted boiling liquid disappears while solute remains");
        openExchange.ExchangeTo(140);
        Check(openContainer.Temperature > 120, "remaining solute reaches 120C+");

        openContainer.SetAmount(aq, 50);
        openContainer.SetTemperature(10);
        openExchange.ExchangeTo(-30);
        Near(openContainer.Temperature, 0, "cooling across freezing point clamps at 0C while FreezingProduct forms");
        Check(openContainer.Contents.GetAmount(solidIce) > 0 && openContainer.Contents.GetAmount(aq) + openContainer.Contents.GetAmount(solidIce) == 50,
            "freezing converts liquid using latent heat of fusion");

        // C1: Multi-stage heating with insufficient remaining heat must NOT teleport to second boiling point.
        var multiCat = new ChemicalCatalog();
        var eth = multiCat.Register(Id("chemical", "eth"), boilingPoint: 78.37, specificHeatCapacity: 1);
        var h2o = multiCat.Register(Id("chemical", "h2o"), boilingPoint: 100, specificHeatCapacity: 1);
        multiCat.CompleteRegistration();
        var multiSample = new GameLiquid(multiCat, 70, new[] { new ChemicalAmount(eth, 150_000), new ChemicalAmount(h2o, 1_000_000) });
        double pending = 0;
        double needEthSensible = (78.37 - 70.0) * 1_150_000.0;
        double needEthLatent = 150_000.0 * 540.0;
        double extraForWater = 12_874_500.0; // raises 1,000,000 uL water by +12.8745 C -> ~91.2445 C (< 100 C)
        LiquidThermodynamics.ExchangeHeat(multiSample, 160, needEthSensible + needEthLatent + extraForWater, long.MaxValue, ref pending);
        Check(multiSample.GetAmount(eth) == 0 && multiSample.GetAmount(h2o) == 1_000_000, "multi-stage boils ethanol completely without touching water");
        Check(Math.Abs(multiSample.Temperature - (78.37 + 12.8745)) < 0.05 && pending == 0,
            $"multi-stage stops at physical temperature (~91.24C) instead of teleporting to 100C (got {multiSample.Temperature})");

        // C2 & C3: Expanding boiling product clamped to VolumeLimit & int.MaxValue in O(log N), never corrupting save capacity.
        var expCat = new ChemicalCatalog();
        var heavy = expCat.Register(Id("chemical", "heavy"), boilingPoint: 50, density: 10, specificHeatCapacity: 1);
        var light = expCat.Register(Id("chemical", "light"), density: 1, specificHeatCapacity: 1);
        var coVol = expCat.Register(Id("chemical", "covol"), boilingPoint: 50, density: 1, specificHeatCapacity: 1);
        heavy.BoilingProduct = light;
        light.DisappearOnBoiling = false;
        // H2: Self-product and cycle rejection.
        Expect<ArgumentException>(() => heavy.BoilingProduct = heavy);
        Expect<ArgumentException>(() => light.BoilingProduct = heavy);
        // H3: Infinite latent * density rejection.
        Expect<ArgumentOutOfRangeException>(() => { var bad = expCat.Register(Id("chemical", "bad_lat"), boilingPoint: 50, density: 1e300, specificHeatCapacity: 1); bad.LatentHeatOfVaporization = 1e100; });
        // H3: Zero latent heat allows instantaneous conversion.
        var instant = expCat.Register(Id("chemical", "instant"), boilingPoint: 40, specificHeatCapacity: 1);
        instant.LatentHeatOfVaporization = 0;
        expCat.CompleteRegistration();
        var expSched = new ChemicalScheduler(expCat);
        expSched.Register(new ChemicalRecipe(Id("chemical_recipe", "boil"), 1, Array.Empty<ProbablyOverhaul.Chemistry.Chemical>(),
            static s => LiquidThermodynamics.SettleSuperheatedBoiling(s)));
        expSched.CompleteRegistration();
        var saveReg = new ItemRegistry();
        var cappedDef = new ItemDefinition(Id("item", "capped"), ShapeGrid.SingleCell, b =>
            new LiquidContainer(expSched, new GameLiquid(expCat, 100,
                new[] { new ChemicalAmount(heavy, 100), new ChemicalAmount(coVol, 10) }), maximumVolume: 110).Register(b));
        saveReg.Register(cappedDef);
        var saveItems = new ItemFactory(saveReg);
        using var cappedVial = saveItems.Create(cappedDef);
        var capped = (LiquidContainer)cappedVial.Components.Get<ILiquidContainer>();
        capped.ReactToEnd();
        Check(capped.Contents.Volume <= 110, "SettleSuperheatedBoiling respects VolumeLimit");
        Check(capped.Contents.GetAmount(coVol) == 0, "blocked expanding chemical does not starve co-boiling volatile (H1)");
        var cappedSave = saveItems.Save(cappedVial);
        using var cappedRestored = saveItems.Restore(cappedSave);
        Check(cappedRestored.Components.Get<ILiquidContainer>().Contents.Volume <= 110, "restored container stays within maximumVolume");

        // C3 performance: int.MaxValue clamp completes immediately via binary search.
        var bigSample = new GameLiquid(expCat, 60, new[] { new ChemicalAmount(heavy, 1_000_000_000), new ChemicalAmount(light, int.MaxValue - 5) });
        double bigPending = 0;
        var sw = Stopwatch.StartNew();
        LiquidThermodynamics.ExchangeHeat(bigSample, 160, 1e15, long.MaxValue, ref bigPending);
        sw.Stop();
        Check(sw.ElapsedMilliseconds < 200 && bigSample.GetAmount(light) <= int.MaxValue, "ClampConversion handles near-int.MaxValue in O(log N)");

        // H3: Zero latent heat boils instantly at boiling point.
        var instSample = new GameLiquid(expCat, 39, new[] { new ChemicalAmount(instant, 500), new ChemicalAmount(light, 500) });
        double instPending = 0;
        LiquidThermodynamics.ExchangeHeat(instSample, 50, 2000, long.MaxValue, ref instPending);
        Check(instSample.GetAmount(instant) == 0, "zero latent heat volatile boils off cleanly");

        // H4: ExchangeHeat floor boils a 1 mL drop rapidly; UseVanillaBoiling skips latent heat and temp clamp.
        var dropCat = new ChemicalCatalog();
        var dropWater = dropCat.Register(Id("chemical", "w"), boilingPoint: 100, specificHeatCapacity: 1);
        dropCat.CompleteRegistration();
        var dropSched = new ChemicalScheduler(dropCat);
        dropSched.CompleteRegistration();
        using var dropItem = items.Create(new ItemDefinition(Id("item", "drop"), ShapeGrid.SingleCell, b =>
            new LiquidContainer(dropSched, new GameLiquid(dropCat, 100, new[] { new ChemicalAmount(dropWater, 1000) })).Register(b)));
        var dropContainer = (LiquidContainer)dropItem.Components.Get<ILiquidContainer>();
        var dropEx = (IThermalExchangeBody)dropContainer;
        dropEx.ObserveEnvironment(new TemperatureConditions(160, 6.0, null, 600_000.0));
        dropEx.ExchangeHeat(160, 600_000.0);
        Check(dropContainer.Contents.Volume == 0, "1 mL drop on heating plate boils dry in one second via heat budget floor");

        // M2: Sub-microlitre pendingPhaseHeat persists across save/load and clears to omitted when zero.
        var pendDef = new ItemDefinition(Id("item", "pend"), ShapeGrid.SingleCell, b =>
            new LiquidContainer(dropSched, new GameLiquid(dropCat, 100, new[] { new ChemicalAmount(dropWater, 10) })).Register(b));
        saveReg.Register(pendDef);
        using var pendItem = saveItems.Create(pendDef);
        var pendContainer = (LiquidContainer)pendItem.Components.Get<ILiquidContainer>();
        var pendEx = (IThermalExchangeBody)pendContainer;
        pendEx.ExchangeHeat(160, 300.0); // < 540 mJ/uL -> stored in pendingPhaseHeat
        Check(pendContainer.Contents.GetAmount(dropWater) == 10, "sub-microlitre heat holds liquid at boiling point");
        var pendSaved = saveItems.Save(pendItem);
        using var pendRestored = saveItems.Restore(pendSaved);
        var pendRestoredContainer = (LiquidContainer)pendRestored.Components.Get<ILiquidContainer>();
        ((IThermalExchangeBody)pendRestoredContainer).ExchangeHeat(160, 300.0); // 300 + 300 = 600 >= 540 -> boils 1 uL
        Check(pendRestoredContainer.Contents.GetAmount(dropWater) == 9, "restored pendingPhaseHeat combines with next heat step");

        // Vanilla boiling toggle: no latent clamp on untargeted volatile.
        dropSched.UseVanillaBoiling = true;
        pendRestoredContainer.SetTemperature(99);
        ((IThermalExchangeBody)pendRestoredContainer).ObserveEnvironment(new TemperatureConditions(160, 10.0, null, 1_000_000.0));
        ((IThermalExchangeBody)pendRestoredContainer).ExchangeHeat(160, 1_000_000.0);
        Near(pendRestoredContainer.Temperature, 109, "UseVanillaBoiling heats at exact DegreesPerSecond without clamping at 100C");
    }
    private sealed class PhaseChangeMod : ContentMod
    {
        private readonly Action<ChemicalWriter> reg;
        private readonly Action<ChemicalWriter> post;
        internal PhaseChangeMod(Action<ChemicalWriter> reg, Action<ChemicalWriter> post) : base("ps") { this.reg = reg; this.post = post; }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Chemicals, reg);
            plan.OnPostRegister(BuiltInFlows.Chemicals, post);
        }
    }
    private static void Measure(ReactionFormula formula, LiquidReaction reaction, ProbablyOverhaul.Chemistry.Chemical a, ProbablyOverhaul.Chemistry.Chemical b)
    {
        var input = new GameLiquid(reaction.Contents.Catalog, 20, new[] { new ChemicalAmount(a, 10), new ChemicalAmount(b, 3) });
        for (int i = 0; i < 10000; i++) { reaction.Load(input); formula.Apply(reaction); }
        const int count = 100000; var clock = new Stopwatch(); long before = GC.GetAllocatedBytesForCurrentThread();
        clock.Start(); for (int i = 0; i < count; i++) { reaction.Load(input); formula.Apply(reaction); } clock.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, "repeated pre-bound formula application allocates no objects");
        Console.WriteLine($"THERMAL/FORMULA PERF C=3, 2 inputs/1 output, {count} load+apply, {clock.Elapsed.TotalMilliseconds * 1000000 / count:F2} ns/call, {allocated} B. Offline; includes heat/capacity math, no FPS claim.");
    }
}
