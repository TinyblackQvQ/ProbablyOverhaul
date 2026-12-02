using ProbablyOverhaul.Gameplay;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using Newtonsoft.Json.Linq;
using Matter = ProbablyOverhaul.Chemistry.Chemical;

static class ParallelChecks
{
    internal static void Run()
    {
        int before = Verify.Count;
        CheckExecutor(); CheckFailureCleanup();
        var world = new World();
        var sources = world.CreateSources(8);
        var document = world.Factory.SaveMany(sources);
        int main = Thread.CurrentThread.ManagedThreadId;
        var sync = world.Factory.RestoreMany(document);
        using var batch = world.Factory.PrepareRestoreManyAsync(document, 4).GetAwaiter().GetResult();
        var parallel = world.Factory.Complete(batch);
        Verify.That(JToken.DeepEquals(world.Factory.SaveMany(sync), world.Factory.SaveMany(parallel)),
            "parallel restore preserves actual RAS slots, rotation, component state and liquid quantities");
        var identities = new HashSet<int>(); // test-only uniqueness assertion, not a runtime identity lookup strategy
        for (int i = 0; i < parallel.Count; i++)
        {
            var root = parallel[i];
            var state = (DataState)root.Components.Get<IData>();
            Verify.That(state.Value == i && state.CreatorThread != main && state.SawCompleteState, "OnCreated runs in background on complete restored data, in input result order");
            Verify.That(root.Lifecycle == ItemLifecycle.Alive && identities.Add(root.InstanceId), "completed roots have unique integer identities");
            var machine = root.Components.Get<IRasMachine>();
            for (int cell = 0; cell < machine.SlotCount; cell++)
                if (machine.GetSlot(cell) is BasicSlot { Item: { } child })
                {
                    var childState = (DataState)child.Components.Get<IData>();
                    Verify.That(childState.CreatorThread != main && identities.Add(child.InstanceId), "nested component creation uses background operation and unique IDs");
                    if (child.Components.TryGet<IView>(out var view))
                    {
                        childState.Set(childState.Value + 1);
                        Verify.That(((DataView)view).Current == childState.Value * 2, "internal subscription remains live after publication");
                    }
                }
        }
        batch.Dispose();
        Verify.That(parallel.All(item => item.Lifecycle == ItemLifecycle.Alive), "completing a batch transfers ownership away from its disposal");
        Verify.Throws<InvalidOperationException>(() => world.Factory.Complete(batch));
        Verify.That(Thread.CurrentThread.ManagedThreadId == main, "explicit Complete and host binding remain on caller thread");

        // Interleave two differently-versioned documents through the same public factory.
        var old = (JObject)document.DeepClone();
        old["componentSchemas"][DataState.Key] = 1;
        var states = old.Descendants().OfType<JProperty>().Where(p => p.Name == DataState.Key && p.Value is JObject).Select(p => (JObject)p.Value).ToArray();
        foreach (var state in states) { state["oldValue"] = state["value"].Value<int>() + 1000; state.Remove("value"); }
        var firstTask = world.Factory.PrepareRestoreManyAsync(old, 3);
        var secondTask = world.Factory.PrepareRestoreManyAsync(document, 3);
        Task.WhenAll(firstTask, secondTask).GetAwaiter().GetResult();
        using var firstBatch = firstTask.Result; using var secondBatch = secondTask.Result;
        var first = world.Factory.Complete(firstBatch); var second = world.Factory.Complete(secondBatch);
        for (int i = 0; i < first.Count; i++)
        {
            var a = (DataState)first[i].Components.Get<IData>(); var b = (DataState)second[i].Components.Get<IData>();
            Verify.That(a.Value == i + 1000 && a.ReadVersion == 1 && b.Value == i && b.ReadVersion == 2,
                "concurrent documents do not overwrite each other's schema or data context");
        }
        var saves = Task.WhenAll(first.Select(item => Task.Run(() => world.Factory.Save(item)))).GetAwaiter().GetResult();
        var requiredSchemas = new[] { DataState.Key, "probablystolen::component/ras", "probablystolen::component/item_shape", "probablystolen::component/item_liquid" };
        Verify.That(saves.All(snapshot => snapshot["componentSchemas"] is JObject schemas && requiredSchemas.All(schemas.ContainsKey)),
            "concurrent saves include machine and child schemas in each private root header");
        using var createBatch = world.Factory.PrepareCreateManyAsync(new[] { world.PlainFish, world.ModFish }, 2).GetAwaiter().GetResult();
        var created = world.Factory.Complete(createBatch);
        Verify.That(created[0].Definition == world.PlainFish && created[1].Definition == world.ModFish &&
            ((DataState)created[0].Components.Get<IData>()).CreatorThread != main, "batch Create preserves definition order and runs OnCreated as data work");
        using var abandoned = world.Factory.PrepareCreateManyAsync(new[] { world.PlainFish }, 1).GetAwaiter().GetResult();
        Verify.Throws<ArgumentException>(() => new ItemFactory(new ItemRegistry()).Complete(abandoned));
        int releases = DataState.Releases;
        abandoned.Dispose();
        Verify.That(DataState.Releases == releases + 1, "discarding an unpublished batch destroys its private object");
        Verify.Throws<InvalidOperationException>(() => world.Factory.Complete(abandoned));
        using var empty = world.Factory.PrepareCreateManyAsync(Array.Empty<ItemDefinition>()).GetAwaiter().GetResult();
        Verify.That(world.Factory.Complete(empty).Count == 0, "empty default-concurrency batch is valid");
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Verify.Throws<OperationCanceledException>(() => world.Factory.PrepareRestoreManyAsync(document, 2, cancellation.Token).GetAwaiter().GetResult());
        Destroy(sources); Destroy(sync); Destroy(parallel); Destroy(first); Destroy(second); Destroy(created);
        Measure(world);
        Console.WriteLine($"PARALLEL PASS {Verify.Count - before} assertions.");
    }
    static void CheckExecutor()
    {
        int caller = Thread.CurrentThread.ManagedThreadId, active = 0, maximum = 0;
        var threads = new ConcurrentDictionary<int, byte>();
        var values = BatchExecutor.RunAsync(Enumerable.Range(0, 32).ToArray(), value => {
            int current = Interlocked.Increment(ref active);
            int previous;
            do { previous = Volatile.Read(ref maximum); if (current <= previous) break; }
            while (Interlocked.CompareExchange(ref maximum, current, previous) != previous);
            threads.TryAdd(Thread.CurrentThread.ManagedThreadId, 0);
            Thread.SpinWait(value % 3 == 0 ? 30000 : 10000);
            Interlocked.Decrement(ref active); return value * 2;
        }, 2).GetAwaiter().GetResult();
        Verify.That(values.SequenceEqual(Enumerable.Range(0, 32).Select(v => v * 2)) && maximum <= 2 && !threads.ContainsKey(caller),
            "generic executor preserves result order and bounds background concurrency");
        int discarded = 0;
        Verify.Throws<AggregateException>(() => BatchExecutor.RunAsync(new[] { 1, 2, 3 }, value => {
            if (value == 3) throw new InvalidOperationException("batch fixture"); return value;
        }, 1, discard: _ => discarded++).GetAwaiter().GetResult());
        Verify.That(discarded == 2, "executor discards all successfully prepared results on failure");
        int created = 0; discarded = 0;
        using var cancellation = new CancellationTokenSource();
        Verify.Throws<OperationCanceledException>(() => BatchExecutor.RunAsync(Enumerable.Range(0, 100).ToArray(), value => {
            created++; if (created == 2) cancellation.Cancel(); return value;
        }, 1, cancellation.Token, _ => discarded++).GetAwaiter().GetResult());
        Verify.That(created == discarded, "cancellation discards completed private results");
        Verify.Throws<ArgumentOutOfRangeException>(() => BatchExecutor.RunAsync(new[] { 1 }, value => value, -1));
    }
    static void CheckFailureCleanup()
    {
        var registry = new ItemRegistry(); var factory = new ItemFactory(registry);
        var probes = new ConcurrentBag<CleanupProbe>();
        ItemDefinition Definition(string name, bool fail) => new ItemDefinition(new ResourceId("test", "item", name), ShapeGrid.SingleCell, builder => {
            var probe = new CleanupProbe(fail); probes.Add(probe); builder.Add<ICleanup>(probe);
        });
        var good = Definition("good", false); var bad = Definition("bad", true);
        registry.Register(good); registry.Register(bad);
        Verify.Throws<AggregateException>(() => factory.PrepareCreateManyAsync(new[] { good, good, bad }, 1).GetAwaiter().GetResult());
        Verify.That(probes.Count == 3 && probes.All(p => p.Releases == 1 && p.Owner == null), "failed batch and failed OnCreated release all private roots exactly once");
        AssemblyOwner owner = null;
        var childProbes = new ConcurrentBag<CleanupProbe>();
        var childDefinition = new ItemDefinition(new ResourceId("test", "item", "assembly_child"), ShapeGrid.SingleCell, b => {
            var probe = new CleanupProbe(false); childProbes.Add(probe); b.Add<ICleanup>(probe);
        });
        var assemblyFailure = new ItemDefinition(new ResourceId("test", "item", "assembly_failure"), ShapeGrid.SingleCell, b => {
            owner = new AssemblyOwner(b.Factory.Create(childDefinition)); b.Add<ICleanup>(owner);
            throw new InvalidOperationException("assembly fixture");
        });
        Verify.Throws<AggregateException>(() => factory.PrepareCreateManyAsync(new[] { assemblyFailure }, 1).GetAwaiter().GetResult());
        Verify.That(owner.Releases == 1 && owner.Owner == null && childProbes.Single().Releases == 1,
            "mid-assembly failure releases an added component and its already-created private child");
    }
    static void Measure(World world)
    {
        var sources = world.CreateSources(192); var document = world.Factory.SaveMany(sources); Destroy(sources);
        DataState.Trace = false;
        Destroy(world.Factory.RestoreMany(document));
        using (var warm = world.Factory.PrepareRestoreManyAsync(document, 4).GetAwaiter().GetResult()) Destroy(world.Factory.Complete(warm));
        const int samples = 5;
        var serial = new List<double>(samples); var prepared = new List<double>(samples); var complete = new List<double>(samples); var total = new List<double>(samples);
        long serialBytes = 0, parallelBytes = 0;
        var watch = new Stopwatch();
        var totalWatch = new Stopwatch();
        void SerialSample()
        {
            long before = GC.GetTotalAllocatedBytes(true); watch.Restart();
            var restored = world.Factory.RestoreMany(document); watch.Stop();
            serial.Add(watch.Elapsed.TotalMilliseconds); serialBytes += GC.GetTotalAllocatedBytes(true) - before;
            Destroy(restored);
        }
        void ParallelSample()
        {
            long before = GC.GetTotalAllocatedBytes(true); totalWatch.Restart(); watch.Restart();
            using var batch = world.Factory.PrepareRestoreManyAsync(document, 4).GetAwaiter().GetResult();
            watch.Stop(); prepared.Add(watch.Elapsed.TotalMilliseconds); watch.Restart();
            var restored = world.Factory.Complete(batch); watch.Stop(); complete.Add(watch.Elapsed.TotalMilliseconds);
            totalWatch.Stop(); total.Add(totalWatch.Elapsed.TotalMilliseconds);
            parallelBytes += GC.GetTotalAllocatedBytes(true) - before; Destroy(restored);
        }
        for (int round = 0; round < samples; round++)
            if ((round & 1) == 0) { SerialSample(); ParallelSample(); } else { ParallelSample(); SerialSample(); }
        DataState.Trace = true;
        serial.Sort(); prepared.Sort(); complete.Sort(); total.Sort();
        Console.WriteLine($"FACTORY N=192 RAS roots/1152 items, {samples} alternating samples, workers<=4: sync median={serial[2]:F3} ms range={serial[0]:F3}..{serial[^1]:F3}; prepare median={prepared[2]:F3} ms range={prepared[0]:F3}..{prepared[^1]:F3}; Complete median={complete[2]:F4} ms; parallel total median={total[2]:F3} ms; all-thread average allocation sync={serialBytes / samples} B, parallel={parallelBytes / samples} B. Includes real Slots/Shape/Liquid/state, partial Mod callbacks; no Unity views or FPS claim.");
    }
    static void Destroy(IEnumerable<IGameItem> roots) { foreach (var root in roots) root.Destroy(); }
    interface ICleanup : IItemComponent { }
    sealed class CleanupProbe : ItemComponent, ICleanup
    {
        readonly bool fail; internal int Releases;
        internal CleanupProbe(bool fail) { this.fail = fail; }
        protected override void OnCreated() { if (fail) throw new InvalidOperationException("created fixture"); }
        protected override void OnDestroyed() => Releases++;
    }
    sealed class AssemblyOwner : ItemComponent, ICleanup
    {
        readonly IGameItem child;
        internal int Releases;
        internal AssemblyOwner(IGameItem child) { this.child = child; }
        protected override void OnDestroyed() { Releases++; child.Destroy(); }
    }
    internal interface IData : IItemComponent { }
    internal interface IView : IItemComponent { }
    sealed class DataView : ItemComponent, IView
    {
        DataState source; internal int Current;
        protected override void OnCreated() { source = (DataState)Owner.Components.Get<IData>(); source.Changed += Update; Update(); }
        void Update() => Current = source.Value * 2;
        protected override void OnDestroyed() { if (source != null) source.Changed -= Update; }
    }
    sealed class DataState : ItemComponent, IData, IItemStateComponent
    {
        internal const string Key = "test::component/data";
        internal static bool Trace = true;
        internal static int Releases;
        readonly Func<IGameItem, int> mod;
        readonly int[] payload = new int[8];
        internal int Value, Derived, CreatorThread, ReadVersion;
        internal bool SawCompleteState;
        internal event Action Changed;
        internal DataState(Func<IGameItem, int> mod = null) { this.mod = mod; for (int i = 0; i < payload.Length; i++) payload[i] = i; }
        public string StateKey => Key;
        public int SchemaVersion => 2;
        internal void Set(int value) { Value = value; Changed?.Invoke(); }
        public JObject SaveData() => new JObject { ["value"] = Value, ["payload"] = new JArray(payload) };
        public void ReadData(JObject data, int version)
        {
            if (version != 1 && version != 2) throw new ArgumentException("Fixture schema.");
            Value = data.Value<int>(version == 1 ? "oldValue" : "value"); ReadVersion = version;
            var saved = (JArray)data["payload"];
            for (int i = 0; i < payload.Length; i++) payload[i] = saved[i].Value<int>();
        }
        protected override void OnCreated()
        {
            if (Trace) CreatorThread = Thread.CurrentThread.ManagedThreadId;
            Derived = Value;
            foreach (int value in payload) Derived += value;
            if (mod != null) Derived += mod(Owner);
            SawCompleteState = Owner.Components.Get<IData>() == this;
        }
        protected override void OnDestroyed() { if (Trace) Interlocked.Increment(ref Releases); Changed = null; }
    }
    sealed class World : ContentMod
    {
        readonly ItemRegistry items = new ItemRegistry();
        readonly EventBus events = new EventBus(error => throw error);
        internal ItemFactory Factory { get; }
        internal ItemDefinition PlainFish, ModFish, Tank;
        ItemCategoryDefinition fish, container;
        Matter water, microbe;
        readonly Matter[] chemicals = new Matter[8];
        Func<IGameItem, int> modRule;
        RasDefinition ras;
        internal World() : base("ps")
        {
            Factory = new ItemFactory(items);
            new ContentRegistration(items, events).Load(new[] { this });
        }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Categories, RegisterCategories);
            plan.OnRegister(BuiltInFlows.Chemicals, RegisterChemicals);
            plan.OnRegister(BuiltInFlows.ChemicalRecipes, RegisterChemicalRecipes);
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
        }

        private void RegisterCategories(CategoryWriter c)
        {
            foreach (string name in new[] { "power_source", "water_filter", "feed_dispenser", "auto_butcher", "container", "fish", "fish_group", "food" }) c.RegisterCategory(name);
            fish = c.Categories.Get(ResourceId.Parse("ps::category/fish")); container = c.Categories.Get(ResourceId.Parse("ps::category/container"));
        }
        private void RegisterChemicals(ChemicalWriter c)
        {
            water = chemicals[0] = c.RegisterChemical("water"); microbe = chemicals[1] = c.RegisterChemical("microbe");
            chemicals[2] = c.RegisterChemical("organic_waste"); chemicals[3] = c.RegisterChemical("physical_contaminant");
            for (int i = 4; i < chemicals.Length; i++) chemicals[i] = c.RegisterChemical("sample_" + i);
        }
        private void RegisterChemicalRecipes(ChemicalRecipeWriter c) => LiquidHeatRecipes.Register(c, microbe, chemicals[2], chemicals[3]);
        private void RegisterItems(ItemWriter c)
        {
            var tankShape = ShapeGrid.Rectangle(1, 1);
            modRule = item => {
                var state = (DataState)item.Components.Get<IData>();
                if (item.Categories.Contains(fish)) return state.Value % 3 == 0 ? 9 : -2;
                if (item.Categories.Contains(container) && item.Components.TryGet<ILiquidContainer>(out var liquid))
                    return liquid.Contents.Volume > 0 && liquid.Contents.GetAmount(microbe) * 100.0 / liquid.Contents.Volume > .01 ? 7 : 0;
                return 0;
            };
            PlainFish = FishDefinition("fish", null); ModFish = FishDefinition("mod_fish", modRule);
            Tank = new ItemDefinition(ResourceId.Parse("ps::item/ras_water_tank"), b => {
                b.Add<IItemShape>(new ItemShape(tankShape));
                new LiquidContainer(c.Chemistry).Register(b); b.Add<IData>(new DataState(modRule));
            }); Tank.AddCategory(container);
            ras = RasRules.CreateRas(ShapeGrid.Rectangle(2, 2));
            ras.Extend(b => b.Add<IData>(new DataState()));
            c.Register(PlainFish); c.Register(ModFish); c.Register(Tank); c.Register(ras);
        }
        ItemDefinition FishDefinition(string id, Func<IGameItem, int> rule)
        {
            var shape = ShapeGrid.Rectangle(1, 1);
            var definition = new ItemDefinition(new ResourceId("ps", "item", id), b => {
                b.Add<IItemShape>(new ItemShape(shape));
                b.Add<IView>(new DataView()); b.Add<IData>(new DataState(rule));
            }); definition.AddCategory(fish); return definition;
        }
        internal IGameItem[] CreateSources(int count)
        {
            var result = new IGameItem[count];
            for (int i = 0; i < count; i++)
            {
                var root = result[i] = Factory.Create(ras); ((DataState)root.Components.Get<IData>()).Set(i);
                var machine = root.Components.Get<IRasMachine>();
                var tank = Factory.Create(Tank); var liquid = tank.Components.Get<ILiquidContainer>();
                liquid.SetAmount(water, 750000);
                for (int c = 1; c < chemicals.Length; c++) liquid.SetAmount(chemicals[c], i + c + 1);
                tank.Get<IItemTemperature>().SetTemperature(80); ((DataState)tank.Components.Get<IData>()).Set(i + 1);
                if (!machine.TryPutItem(tank, 1)) throw new Exception("Fixture tank placement.");
                for (int j = 0; j < 4; j++)
                {
                    var child = Factory.Create((i + j) % 3 == 0 ? ModFish : PlainFish);
                    ((DataState)child.Components.Get<IData>()).Set(i * 10 + j);
                    if (!machine.TryPutItem(child, machine.SlotsDefinition.Tank.Start + j)) throw new Exception("Fixture fish placement.");
                }
            }
            return result;
        }
    }
}
