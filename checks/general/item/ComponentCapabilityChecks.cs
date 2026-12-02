using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using Newtonsoft.Json.Linq;

static class ComponentCapabilityChecks
{
    private static int assertions;
    private static ResourceId Id(string name) => new ResourceId("capability", "item", name);
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { assertions++; return; } throw new Exception("Expected " + typeof(T).Name); }
    internal static void Run()
    {
        var registry = new ItemRegistry(); var factory = new ItemFactory(registry);
        var resource = new SharedResource("example::texture/shared");
        int newInitializations = 0;
        var definition = new ItemDefinition(Id("mixed"), ShapeGrid.SingleCell, b => {
            b.Add<IObserver>(new Observer());
            var data = new PlainData(); b.Add<IData>(data); b.Add<IItemStateComponent>(data);
            b.Add<IResource>(resource); b.Add<ICalculator>(new PlainCalculator());
        });
        definition.InitializeNew(item => { Interlocked.Increment(ref newInitializations); item.Components.Get<IData>().Value = 42; });
        registry.Register(definition);
        using var first = factory.Create(definition); using var second = factory.Create(definition);
        var plain = (PlainData)first.Components.Get<IData>(); var peer = (PlainData)second.Components.Get<IData>();
        Check(first.Components.Count == 5 && plain.Starts == 1 && plain.SawValue == 42, "owner-free aliases initialize only once after complete new data");
        Check(first.Components.Get<IObserver>().Initial == 42 && ((Observer)first.Components.Get<IObserver>()).Owner == first,
            "owned components retain their owner and can query owner-free peers");
        Check(ReferenceEquals(first.Components.Get<IResource>(), second.Components.Get<IResource>()) && first.Components.Get<IResource>().ResourceId == resource.ResourceId,
            "multiple instances use the same declared shared resource");
        Check(!ReferenceEquals(plain, peer) && first.Components.Get<ICalculator>().Calculate(3) == 4,
            "ordinary owner-free objects stay private while pure capabilities require no lifecycle");
        first.OnFixedUpdate(.1); Check(plain.Updates == 1, "owner-free updates are pre-bound and aliases are not invoked twice");
        var saved = factory.Save(first);
        Check(((JObject)saved["components"]).Count == 2 && saved["components"][PlainData.Key]["value"].Value<int>() == 42,
            "plain state serializes itself; resource and calculator produce no instance state");
        saved["components"][PlainData.Key]["value"] = 99;
        using var restored = factory.Restore(saved); var restoredData = (PlainData)restored.Components.Get<IData>();
        Check(newInitializations == 2 && restoredData.SawValue == 99 && restored.Components.Get<IObserver>().Initial == 99,
            "restored owner-free data is ready before either lifecycle callback, without InitializeNew");
        Check(ReferenceEquals(restored.Components.Get<IResource>(), resource), "restoration reuses registered shared resource");
        first.Destroy(); first.Dispose();
        Check(plain.Stops == 1 && peer.Stops == 0 && peer.Starts == 1 && second.Components.Get<IResource>().ResourceId == resource.ResourceId,
            "destroying one item releases only its private data; peers and shared resource remain usable");
        Check(first.Components.Count == 0 && second.Components.Count == 5, "destroy clears only the destroyed holder's bindings");

        PlainData abandoned = null;
        var failsAssembly = new ItemDefinition(Id("assembly_failure"), ShapeGrid.SingleCell, b => {
            abandoned = new PlainData(); b.Add<IData>(abandoned); b.Add<IResource>(resource);
            throw new InvalidOperationException("fixture");
        });
        registry.Register(failsAssembly); Expect<InvalidOperationException>(() => factory.Create(failsAssembly));
        Check(abandoned.Starts == 0 && abandoned.Stops == 1, "owner-free cleanup runs when accepted assembly data fails before creation");
        Observer cleanup = null; PlainData failsStart = null;
        var failsCreation = new ItemDefinition(Id("creation_failure"), ShapeGrid.SingleCell, b => {
            failsStart = new PlainData { FailStart = true }; cleanup = new Observer();
            b.Add<IData>(failsStart); b.Add<IObserver>(cleanup); b.Add<IResource>(resource);
        });
        registry.Register(failsCreation); Expect<InvalidOperationException>(() => factory.Create(failsCreation));
        Check(failsStart.Starts == 1 && failsStart.Stops == 1 && cleanup.Stops == 1 && cleanup.Owner == null,
            "creation failure cleans private lifetimes, including those not yet started");
        Check(second.Components.Get<IResource>().ResourceId == resource.ResourceId, "failure cannot dispose or unbind a shared object from another item");

        Expect<ArgumentException>(() => new ItemBuilder().Add<IResource>(new SharedWithLifetime()));
        Expect<ArgumentException>(() => new ItemBuilder().Add<IResource>(new SharedWithUpdate()));
        Expect<ArgumentException>(() => new ItemBuilder().Add<IResource>(new SharedWithOwner()));
        Expect<ArgumentException>(() => new ItemBuilder().Add<IItemStateComponent>(new StatelessWithState()));
        var once = new Observer(); var reuse = new ItemDefinition(Id("owned"), ShapeGrid.SingleCell, b => b.Add<IObserver>(once)); registry.Register(reuse);
        var owned = factory.Create(reuse); owned.Destroy();
        Expect<InvalidOperationException>(() => factory.Create(reuse));
        Check(once.Stops == 1, "rejecting already-used owned objects does not destroy them a second time");
        CheckReentrantOwnership(registry, factory);

        const int count = 64; int main = Thread.CurrentThread.ManagedThreadId;
        using var batch = factory.PrepareCreateManyAsync(Enumerable.Repeat(definition, count).ToArray(), 4).GetAwaiter().GetResult();
        var created = factory.Complete(batch);
        Check(created.All(item => ReferenceEquals(item.Components.Get<IResource>(), resource) &&
            ((PlainData)item.Components.Get<IData>()).CreatedThread != main), "parallel private OnCreated uses workers; readonly resource is shared");
        created[0].Components.Get<IData>().Value = 123;
        Check(created.Skip(1).All(item => item.Components.Get<IData>().Value == 42), "parallel private orphan state remains instance-local");
        var many = factory.SaveMany(created);
        using var restoredBatch = factory.PrepareRestoreManyAsync(many, 4).GetAwaiter().GetResult();
        var loaded = factory.Complete(restoredBatch);
        Check(JToken.DeepEquals(factory.SaveMany(loaded), many) && loaded.All(item => ReferenceEquals(item.Components.Get<IResource>(), resource)),
            "parallel SaveMany/RestoreMany handles owned, owner-free and shared capabilities together");
        foreach (var item in created) item.Destroy(); foreach (var item in loaded) item.Destroy();

        Measure(registry, factory, "owned", b => b.Add<ICalculator>(new OwnedCalculator()));
        Measure(registry, factory, "orphan", b => b.Add<ICalculator>(new PlainCalculator()));
        var sharedCalculator = new SharedCalculator();
        Measure(registry, factory, "shared", b => b.Add<ICalculator>(sharedCalculator));
        Console.WriteLine($"COMPONENT CAPABILITY PASS {assertions} assertions. No Unity binding or old API replacement.");
    }
    private static void CheckReentrantOwnership(ItemRegistry registry, ItemFactory factory)
    {
        var owned = new Observer(); var orphan = new PlainData(); IGameItem inner = null;
        var innerDefinition = new ItemDefinition(Id("inner"), ShapeGrid.SingleCell, b => b.Add<IObserver>(owned)); registry.Register(innerDefinition);
        var outerDefinition = new ItemDefinition(Id("outer"), ShapeGrid.SingleCell, b => {
            b.Add<IObserver>(owned); b.Add<IData>(orphan);
            inner = factory.Create(innerDefinition);
        }); registry.Register(outerDefinition);
        Expect<InvalidOperationException>(() => factory.Create(outerDefinition));
        Check(inner.Lifecycle == ItemLifecycle.Alive && ReferenceEquals(owned.Owner, inner) && owned.Stops == 0 && orphan.Stops == 1,
            "failed outer attachment cannot clean an owned object already adopted by nested creation");
        inner.Destroy(); Check(owned.Stops == 1, "nested owner alone releases its component");

        var accepted = new Observer(); var pending = new PlainData(); IGameItem nested = null;
        var nestedDefinition = new ItemDefinition(Id("inner_abort"), ShapeGrid.SingleCell, b => b.Add<IObserver>(accepted)); registry.Register(nestedDefinition);
        var abortDefinition = new ItemDefinition(Id("outer_abort"), ShapeGrid.SingleCell, b => {
            b.Add<IObserver>(accepted); b.Add<IData>(pending); nested = factory.Create(nestedDefinition);
            throw new InvalidOperationException("abort after nested ownership");
        }); registry.Register(abortDefinition);
        Expect<InvalidOperationException>(() => factory.Create(abortDefinition));
        Check(ReferenceEquals(accepted.Owner, nested) && accepted.Stops == 0 && pending.Stops == 1,
            "builder abort cleans pending private data but not objects now owned by nested items");
        nested.Destroy();
    }
    private interface IData : IItemComponent { int Value { get; set; } }
    private interface IObserver : IItemComponent { int Initial { get; } }
    private interface IResource : IItemComponent { string ResourceId { get; } }
    private interface ICalculator : IItemComponent { int Calculate(int input); }
    private sealed class PlainData : IData, IItemStateComponent, IItemComponentLifecycle, IFixedUpdatable
    {
        internal const string Key = "capability::component/plain";
        public int Value { get; set; }
        internal int Starts, Stops, SawValue, Updates, CreatedThread;
        internal bool FailStart;
        public string StateKey => Key;
        public int SchemaVersion => 1;
        public void OnCreated() { Starts++; SawValue = Value; CreatedThread = Thread.CurrentThread.ManagedThreadId; if (FailStart) throw new InvalidOperationException("fixture"); }
        public void OnDestroyed() => Stops++;
        public void OnFixedUpdate(double elapsed) => Updates++;
        public JObject SaveData() => new JObject { ["value"] = Value };
        public void ReadData(JObject data, int schemaVersion) => Value = data.Value<int>("value");
    }
    private sealed class Observer : ItemComponent, IObserver
    {
        public int Initial { get; private set; }
        internal int Stops;
        protected override void OnCreated() { if (Owner.Components.TryGet<IData>(out var data)) Initial = data.Value; }
        protected override void OnDestroyed() => Stops++;
    }
    private sealed class SharedResource : IResource, ISharableComponent
    {
        public string ResourceId { get; }
        internal SharedResource(string resourceId) { ResourceId = resourceId; }
    }
    private sealed class SharedWithLifetime : IResource, ISharableComponent, IItemComponentLifecycle
    {
        public string ResourceId => "invalid";
        public void OnCreated() { }
        public void OnDestroyed() { }
    }
    private sealed class SharedWithUpdate : IResource, ISharableComponent, IFixedUpdatable
    { public string ResourceId => "invalid"; public void OnFixedUpdate(double elapsed) { } }
    private sealed class SharedWithOwner : ItemComponent, IResource, ISharableComponent { public string ResourceId => "invalid"; }
    private sealed class StatelessWithState : IStatelessComponent, IItemStateComponent
    {
        public string StateKey => "invalid"; public int SchemaVersion => 1;
        public JObject SaveData() => new JObject(); public void ReadData(JObject data, int version) { }
    }
    private sealed class PlainCalculator : ICalculator { public int Calculate(int input) => input + 1; }
    private sealed class OwnedCalculator : ItemComponent, ICalculator { public int Calculate(int input) => input + 1; }
    private sealed class SharedCalculator : ICalculator, ISharableComponent { public int Calculate(int input) => input + 1; }
    private static int sink;
    private static void Measure(ItemRegistry registry, ItemFactory factory, string name, Action<ItemBuilder> build)
    {
        var definition = new ItemDefinition(Id("measure_" + name), ShapeGrid.SingleCell, build); registry.Register(definition);
        var timer = new Stopwatch(); long before = GC.GetAllocatedBytesForCurrentThread();
        timer.Start(); var first = factory.Create(definition); timer.Stop();
        double firstMs = timer.Elapsed.TotalMilliseconds; long firstBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        int total = 0;
        for (int i = 0; i < 10000; i++) total += first.Components.Get<ICalculator>().Calculate(i);
        const int queries = 200000; timer.Restart(); before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < queries; i++) total += first.Components.Get<ICalculator>().Calculate(i);
        long queryBytes = GC.GetAllocatedBytesForCurrentThread() - before; timer.Stop(); double queryMs = timer.Elapsed.TotalMilliseconds;
        sink = total; Check(queryBytes == 0, name + " repeated queries allocate nothing");
        first.Destroy(); for (int i = 0; i < 100; i++) factory.Create(definition).Destroy();
        const int cycles = 1000; timer.Restart(); before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < cycles; i++) factory.Create(definition).Destroy();
        long cycleBytes = GC.GetAllocatedBytesForCurrentThread() - before; timer.Stop();
        Console.WriteLine($"CAPABILITY PERF {name}: firstCreate={firstMs:F4} ms/{firstBytes} B; {queries} queries={queryMs:F3} ms/{queryBytes} B; {cycles} create+destroy={timer.Elapsed.TotalMilliseconds:F3} ms/{cycleBytes} B. Offline, one capability, no Unity/FPS claim.");
    }
}
