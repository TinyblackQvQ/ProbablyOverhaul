using ProbablyOverhaul.Gameplay;
using System.Collections.Generic;
using System;
using System.Diagnostics;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using Newtonsoft.Json.Linq;

static class Program
{
    static int assertions, firstCalls, secondCalls;
    static ResourceId Id(string kind, string value) => new ResourceId("test", kind, value);
    static void Check(bool condition, string message)
    { assertions++; if (!condition) throw new Exception(message); }
    static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { assertions++; return; } throw new Exception("Expected " + typeof(T).Name); }

    static void Main()
    {
        var catalog = new ChemicalCatalog();
        var a = catalog.Register(Id("chemical", "a"));
        var b = catalog.Register(Id("chemical", "b"));
        var c = catalog.Register(Id("chemical", "c"));
        Check(ReferenceEquals(a, catalog.Register(a.Id, boilingPoint: 100)) && a.BoilingPoint == 100 && catalog.Count == 3,
            "later registration updates shared properties without invalidating bound chemical references");
        Expect<InvalidOperationException>(() => new GameLiquid(catalog));
        catalog.CompleteRegistration();
        Expect<InvalidOperationException>(() => catalog.Register(Id("chemical", "late")));
        var scheduler = new ChemicalScheduler(catalog);
        // Register out of order. Recipe 2 must still consume the result of recipe 1 in this same round.
        scheduler.Register(new ChemicalRecipe(Id("chemical_recipe", "second"), 20, new[] { b }, liquid => {
            secondCalls++;
            int amount = liquid.GetAmount(b);
            liquid.SetAmount(b, 0); liquid.SetAmount(c, checked(liquid.GetAmount(c) + amount));
        }));
        scheduler.Register(new ChemicalRecipe(Id("chemical_recipe", "first"), 10, new[] { a }, liquid => {
            firstCalls++;
            liquid.SetAmount(a, liquid.GetAmount(a) - 1); liquid.SetAmount(b, liquid.GetAmount(b) + 1);
        }, new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 70)));
        scheduler.CompleteRegistration();
        Check(scheduler.GetRecipeAt(0).Id.Id == "first", "recipe order is sorted at registration");
        var initial = new GameLiquid(catalog, 80, new[] { new ChemicalAmount(a, 3) });
        var calculation = new LiquidReaction(catalog); calculation.Load(initial);
        Check(scheduler.CalculateNext(calculation) && calculation.GetAmount(c) == 1 && secondCalls == 1,
            "all applicable recipes run and observe earlier products");
        Check(initial.GetAmount(a) == 3 && initial.GetAmount(c) == 0, "calculation never modifies source data");
        var registry = new ItemRegistry(); var factory = new ItemFactory(registry);
        var liquidId = Id("item", "liquid");
        registry.Register(new ItemDefinition(liquidId, builder => {
            var liquid = new LiquidContainer(scheduler, initial);
            builder.Add<ILiquidContainer>(liquid); builder.Add<IItemStateComponent>(liquid);
            builder.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(2, 1)));
        }));
        using var item = factory.Create(liquidId);
        var component = (LiquidContainer)item.Components.Get<ILiquidContainer>();
        int notifications = 0;
        component.Changed += _ => {
            notifications++;
            Check(component.Contents.GetAmount(b) == 0, "observers never see intermediate recipe state");
        };
        firstCalls = secondCalls = 0;
        item.OnFixedUpdate(0.5);
        Check(firstCalls == 0, "interval prevents early calculation");
        item.OnFixedUpdate(0.5);
        Check(firstCalls == 1 && secondCalls == 1 && notifications == 1 && component.Contents.GetAmount(c) == 1,
            "holder calls component once even with multiple capability bindings");
        item.OnFixedUpdate(1); item.OnFixedUpdate(1); item.OnFixedUpdate(1);
        Check(!component.NeedsReaction && firstCalls == 3 && notifications == 3, "stable check stops without false notifications");
        for (int i = 0; i < 1000; i++) { _ = component.Contents.GetAmount(c); item.OnFixedUpdate(.02); }
        Check(firstCalls == 3 && secondCalls == 3 && !component.NeedsReaction, "reads and idle updates never restart reactions");
        Check(!component.SetAmount(c, 3) && !component.SetTemperature(80) && notifications == 3,
            "same-value writes do not invalidate or notify");
        component.SetTemperature(60); component.SetAmount(a, 2);
        item.OnFixedUpdate(1);
        Check(!component.NeedsReaction && component.Contents.GetAmount(a) == 2, "temperature gate can settle without reacting");
        component.SetTemperature(80);
        scheduler.Speed = 2;
        item.OnFixedUpdate(.25); Check(component.Contents.GetAmount(a) == 2, "speed changes interval only");
        item.OnFixedUpdate(.25); Check(component.Contents.GetAmount(a) == 1, "2x speed uses a half-second interval");
        int beforeLateUpdate = firstCalls;
        item.OnFixedUpdate(10);
        Check(firstCalls == beforeLateUpdate + 1, "a late call executes at most one round, no catch-up burst");
        scheduler.Speed = 1;
        Expect<ArgumentOutOfRangeException>(() => scheduler.Speed = 0);
        Expect<ArgumentOutOfRangeException>(() => component.SetAmount(a, -1));
        Expect<ArgumentOutOfRangeException>(() => component.SetTemperature(double.NaN));
        var foreign = new ChemicalCatalog(); var foreignChemical = foreign.Register(Id("chemical", "a")); foreign.CompleteRegistration();
        Expect<ArgumentException>(() => component.SetAmount(foreignChemical, 1));

        component.SetAmount(a, 3);
        int beforeBatch = notifications;
        var limited = component.ReactToEnd(1);
        Check(!limited.Stable && limited.Rounds == 1 && notifications == beforeBatch + 1, "bounded batch stops at its actual round limit");
        beforeBatch = notifications;
        var completed = component.ReactToEnd();
        Check(completed.Stable && notifications == beforeBatch + 1 && !component.NeedsReaction,
            "explicit batch commits and notifies once");
        var saved = factory.Save(item);
        using var restored = factory.Restore(saved);
        var restoredLiquid = (LiquidContainer)restored.Components.Get<ILiquidContainer>();
        Check(restoredLiquid.Contents.GetAmount(c) == component.Contents.GetAmount(c) && restoredLiquid.NeedsReaction,
            "factory restore restores component-owned state and schedules initial stable check");
        var restoredBeforeMissing = restoredLiquid.SaveData();
        Expect<KeyNotFoundException>(() => restoredLiquid.ReadData(
            new JObject { ["chemicalIds"] = new JArray("missing::chemical/removed"), ["components"] = new JArray(0, 999) }, 2));
        Check(JToken.DeepEquals(restoredLiquid.SaveData(), restoredBeforeMissing), "missing chemical definition leaves the sample intact");

        CheckSlots(factory, item, component, a);
        CheckMachineHolder(scheduler, initial);
        CheckUpdates(registry, factory);
        CheckRecipeWrites(catalog, a, initial);
        CheckNativeHeatRules();
        ChemicalRegistrationChecks.Run();
        ChemicalDocumentChecks.Run();
        ThermalFormulaChecks.Run();
        MeasureIdleAndActive(scheduler, factory, liquidId, a, c);
        MeasurePopulation();
        item.Destroy(); item.OnFixedUpdate(100);
        Expect<ObjectDisposedException>(() => component.SetTemperature(30));
        Console.WriteLine($"PASS {assertions} core/gameplay assertions. offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}; no native API replacement or Unity frame-rate claim.");
    }

    static void CheckSlots(ItemFactory factory, IGameItem item, LiquidContainer liquid, ProbablyOverhaul.Chemistry.Chemical a)
    {
        var storage = new SlotStorage(new ISlotBase[] { null, new BasicSlot(), new BasicSlot(), null });
        storage.Start();
        Check(storage.TryPutGrid(item, new SlotGrid(0, 4, 1), 1, 0, 0), "place a module beside holes");
        liquid.SetAmount(a, 3);
        int before = firstCalls;
        storage.OnFixedUpdate(1);
        Check(firstCalls == before + 1 && storage.GetSlot(2) is ModuleOccupy, "module main slot updates once, markers and holes do not");
        Check(storage.TryExport(2, out var exported) && ReferenceEquals(exported, item), "export through occupancy marker");
        before = firstCalls; storage.OnFixedUpdate(1);
        Check(firstCalls == before, "export stops updates by previous holder");
        var next = new SlotStorage(new ISlotBase[] { new BasicSlot() });
        next.Start(); Check(next.TryPutSingle(item, 0), "transfer to next holder");
        next.OnFixedUpdate(1); Check(firstCalls == before + 1, "new holder continues item updates");
        next.TryExport(0, out _);
    }
    static void CheckUpdates(ItemRegistry registry, ItemFactory factory)
    {
        UpdateProbe probe = null;
        var id = Id("item", "probe");
        registry.Register(new ItemDefinition(id, ShapeGrid.SingleCell, builder => {
            probe = new UpdateProbe(); builder.Add<IProbe>(probe); builder.Add<IProbeAlias>(probe);
        }));
        var item = factory.Create(id);
        Check(probe.Updates == 0, "creation does not drive runtime callbacks");
        item.OnFixedUpdate(.02); Check(probe.Updates == 1, "aliased update component is dispatched once");
        var storage = new SlotStorage(new ISlotBase[] { new BasicSlot(), new BasicSlot() });
        storage.Start(); storage.TryPutSingle(item, 0);
        probe.DestroyOnUpdate = true;
        storage.OnFixedUpdate(.02);
        Check(item.Lifecycle == ItemLifecycle.Destroyed && storage.ItemCount == 0, "child destruction is safe during holder iteration");
        item.OnFixedUpdate(1); Check(probe.Updates == 2, "destroyed item is never dispatched");
        using var moving = factory.Create(id);
        var movingProbe = probe;
        storage.TryPutSingle(moving, 0);
        movingProbe.Updated = () => storage.TryPutSingle(moving, 1);
        storage.OnFixedUpdate(.02);
        Check(movingProbe.Updates == 1 && storage.GetSlot(1).Item == moving,
            "moving into a later slot during update never receives a second call in the same pass");
        storage.OnFixedUpdate(.02);
        Check(movingProbe.Updates == 2, "reattached child participates again on the next holder pass");
    }
    static void CheckMachineHolder(ChemicalScheduler scheduler, GameLiquid initial)
    {
        var items = new ItemRegistry();
        var registration = new ContentRegistration(items, new EventBus(error => throw error));
        registration.Load(new[] { new RasLiquidContent(scheduler, initial) });
        var factory = new ItemFactory(items);
        using var machineItem = factory.Create(RasRules.RasId);
        using var bottle = factory.Create("ps::item/ras_water_tank");
        var machine = machineItem.Components.Get<IRasMachine>();
        Check(machine.TryPutItem(bottle, 1), "real RAS water-tank slot accepts the liquid-bearing child");
        int before = firstCalls;
        machineItem.OnFixedUpdate(1);
        Check(firstCalls == before + 1 && bottle.Components.Get<ILiquidContainer>().Contents.GetAmount(initial.Catalog.GetAt(0)) == 2,
            "machine item -> aliased ItemMachine -> storage -> child -> LiquidContainer updates once");
    }
    static void CheckRecipeWrites(ChemicalCatalog catalog, ProbablyOverhaul.Chemistry.Chemical a, GameLiquid initial)
    {
        int calls = 0;
        var scheduler = new ChemicalScheduler(catalog);
        scheduler.Register(new ChemicalRecipe(Id("chemical_recipe", "noop"), 0, new[] { a }, work => {
            calls++; work.SetAmount(a, work.GetAmount(a));
        }));
        scheduler.CompleteRegistration();
        var work = new LiquidReaction(catalog); work.Load(initial);
        Check(!scheduler.CalculateNext(work) && calls == 1, "same-value recipe writes report no reaction");
        var replacement = new GameLiquid(catalog, 90, new[] { new ChemicalAmount(a, 1) });
        var replacing = new ChemicalScheduler(catalog);
        replacing.Register(new ChemicalRecipe(Id("chemical_recipe", "replace"), 0, new[] { a }, current => current.Load(replacement)));
        replacing.CompleteRegistration();
        work.Load(initial);
        Check(replacing.CalculateNext(work) && work.GetAmount(a) == 1, "whole-sample recipe replacement also counts as an actual write");
        Check(!replacing.CalculateNext(work), "same-value whole-sample replacement settles");
        var failing = new ChemicalScheduler(catalog);
        failing.Register(new ChemicalRecipe(Id("chemical_recipe", "failure"), 0, new[] { a }, work => {
            work.SetAmount(a, 0); throw new InvalidOperationException("recipe fixture");
        }));
        failing.CompleteRegistration();
        var liquid = new LiquidContainer(failing, initial);
        Expect<InvalidOperationException>(() => liquid.OnFixedUpdate(1));
        Check(liquid.Contents.GetAmount(a) == 3 && liquid.NeedsReaction, "failed private calculation never commits half-written live state");
    }
    static void CheckNativeHeatRules()
    {
        var catalog = new ChemicalCatalog();
        var microbe = catalog.Register(new ResourceId("ps", "chemical", "microbe"));
        var waste = catalog.Register(new ResourceId("ps", "chemical", "organic_waste"));
        var debris = catalog.Register(new ResourceId("ps", "chemical", "physical_contaminant"));
        catalog.CompleteRegistration();
        var scheduler = new ChemicalScheduler(catalog);
        LiquidHeatRecipes.Register(scheduler, microbe, waste, debris); scheduler.CompleteRegistration();
        var initial = new GameLiquid(catalog, 80, new[] { new ChemicalAmount(microbe, 100), new ChemicalAmount(waste, 100) });
        var liquid = new LiquidContainer(scheduler, initial);
        liquid.OnFixedUpdate(1);
        Check(liquid.Contents.GetAmount(microbe) == 80 && liquid.Contents.GetAmount(waste) == 85 && liquid.Contents.GetAmount(debris) == 5,
            "80C heat rules use native truncation, ceil and rounding formulas");
        liquid.SetTemperature(100); liquid.OnFixedUpdate(1);
        Check(liquid.Contents.GetAmount(microbe) == 0 && liquid.Contents.GetAmount(waste) == 0 && liquid.Contents.GetAmount(debris) == 33,
            "100C completes both heat reactions in the same round");
        liquid.OnFixedUpdate(1); Check(!liquid.NeedsReaction, "native-shaped no-op stops instead of trusting old unconditional true return");
    }
    static void MeasureIdleAndActive(ChemicalScheduler scheduler, ItemFactory factory, ResourceId id,
        ProbablyOverhaul.Chemistry.Chemical a, ProbablyOverhaul.Chemistry.Chemical c)
    {
        using var item = factory.Create(id);
        var liquid = (LiquidContainer)item.Components.Get<ILiquidContainer>();
        liquid.ReactToEnd();
        for (int i = 0; i < 20000; i++) item.OnFixedUpdate(.02);
        const int idleUpdates = 1000000;
        int beforeCalls = firstCalls;
        var watch = new Stopwatch();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        for (int i = 0; i < idleUpdates; i++) { item.OnFixedUpdate(.02); _ = liquid.Contents.GetAmount(c); }
        watch.Stop();
        long idleBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        double idleNs = watch.Elapsed.TotalMilliseconds * 1e6 / idleUpdates;
        Check(firstCalls == beforeCalls && idleBytes == 0, "idle/read hot path makes zero recipe calls and no per-update allocations");
        for (int i = 0; i < 10000; i++) { liquid.SetAmount(a, 1); item.OnFixedUpdate(1); }
        const int activeUpdates = 100000;
        beforeCalls = firstCalls;
        allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
        for (int i = 0; i < activeUpdates; i++) { liquid.SetAmount(a, 1); item.OnFixedUpdate(1); }
        watch.Stop();
        long activeBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        double activeNs = watch.Elapsed.TotalMilliseconds * 1e6 / activeUpdates;
        Check(firstCalls - beforeCalls == activeUpdates && activeBytes == 0, "actual changes run exactly one round with reused calculation storage");
        Console.WriteLine($"PERF idle+read={idleNs:F2} ns/update, {idleUpdates} calls, {idleBytes} B; active write+2recipes={activeNs:F2} ns/update, {activeUpdates} rounds, {activeBytes} B. C=3, R=2. Offline, not game FPS.");
    }
    static void MeasurePopulation()
    {
        const int count = 1000, componentCount = 24, recipeCount = 22;
        var catalog = new ChemicalCatalog();
        var chemicals = new ProbablyOverhaul.Chemistry.Chemical[componentCount];
        for (int i = 0; i < componentCount; i++) chemicals[i] = catalog.Register(Id("chemical", "scale_" + i));
        catalog.CompleteRegistration();
        var scheduler = new ChemicalScheduler(catalog);
        int calls = 0;
        for (int i = 0; i < recipeCount; i++)
        {
            var chemical = chemicals[i + 1];
            scheduler.Register(new ChemicalRecipe(Id("chemical_recipe", "scale_" + i), i, new[] { chemical }, work => {
                calls++; work.SetAmount(chemical, 0);
            }));
        }
        scheduler.CompleteRegistration();
        var amounts = new ChemicalAmount[recipeCount + 1];
        amounts[0] = new ChemicalAmount(chemicals[0], 10000);
        for (int i = 1; i < amounts.Length; i++) amounts[i] = new ChemicalAmount(chemicals[i], 1);
        var initial = new GameLiquid(catalog, 20, amounts);
        var registry = new ItemRegistry();
        var id = Id("item", "scale");
        registry.Register(new ItemDefinition(id, ShapeGrid.SingleCell, builder => builder.Add<ILiquidContainer>(new LiquidContainer(scheduler, initial))));
        var factory = new ItemFactory(registry);
        var items = new IGameItem[count]; var liquids = new LiquidContainer[count]; var slots = new ISlotBase[count];
        for (int i = 0; i < count; i++)
        {
            items[i] = factory.Create(id); liquids[i] = (LiquidContainer)items[i].Components.Get<ILiquidContainer>(); slots[i] = new BasicSlot();
        }
        var holder = new SlotStorage(slots); holder.Start();
        for (int i = 0; i < count; i++) holder.TryPutSingle(items[i], i);
        var watch = new Stopwatch();
        long allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Start();
        holder.OnFixedUpdate(1);
        watch.Stop(); double firstMs = watch.Elapsed.TotalMilliseconds;
        long firstBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(calls == count * recipeCount && firstBytes == 0, $"1000 first reactions: callbacks={calls}, bytes={firstBytes}");
        holder.OnFixedUpdate(1); // the following no-change round settles all samples
        for (int i = 0; i < 100; i++) holder.OnFixedUpdate(.02);
        int before = calls;
        allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
        for (int i = 0; i < 100; i++) holder.OnFixedUpdate(.02);
        watch.Stop(); double idleMs = watch.Elapsed.TotalMilliseconds / 100;
        long idleBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(calls == before && idleBytes == 0, "1000 stable liquids do not scan recipes");
        allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
        for (int round = 0; round < 100; round++)
        {
            for (int i = 0; i < count; i++) liquids[i].SetContents(initial);
            holder.OnFixedUpdate(1);
        }
        watch.Stop(); double activeMs = watch.Elapsed.TotalMilliseconds / 100;
        long activeBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(calls - before == 100 * count * recipeCount && activeBytes == 0, "1000 changed samples reuse buffers across 100 rounds");
        Console.WriteLine($"SCALE N={count}, C={componentCount}, R={recipeCount}: first batch={firstMs:F4} ms/{firstBytes} B; stable holder pass={idleMs:F4} ms/{idleBytes} B; refill+reaction batch={activeMs:F4} ms/{activeBytes} B, {calls - before} recipe callbacks. Synthetic rules, not 22 migrated native recipes or game FPS.");
        holder.DestroyContents();
    }
}
sealed class RasLiquidContent : ContentMod
{
    private readonly ChemicalScheduler scheduler;
    private readonly GameLiquid initial;
    public RasLiquidContent(ChemicalScheduler scheduler, GameLiquid initial) : base("ps")
    { this.scheduler = scheduler; this.initial = initial; }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, RegisterCategories);
        plan.OnRegister(BuiltInFlows.Items, RegisterItems);
    }

    private void RegisterCategories(CategoryWriter context)
    {
        foreach (string name in new[] { "power_source", "water_filter", "feed_dispenser", "auto_butcher", "container", "fish", "fish_group", "food" })
            context.RegisterCategory(name);
    }
    private void RegisterItems(ItemWriter context)
    {
        context.Register(RasRules.CreateRas(ShapeGrid.Rectangle(1, 1)));
        context.Register(new ItemDefinition(ResourceId.Parse("ps::item/ras_water_tank"), ShapeGrid.SingleCell, builder =>
            builder.Add<ILiquidContainer>(new LiquidContainer(scheduler, initial))));
    }
}
interface IProbe : IItemComponent { }
interface IProbeAlias : IItemComponent { }
sealed class UpdateProbe : ItemComponent, IProbe, IProbeAlias, IFixedUpdatable
{
    public int Updates;
    public bool DestroyOnUpdate;
    public Action Updated;
    public void OnFixedUpdate(double elapsedSeconds) { Updates++; Updated?.Invoke(); if (DestroyOnUpdate) Owner.Destroy(); }
}
