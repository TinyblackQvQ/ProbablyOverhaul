using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Upgrades;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using Newtonsoft.Json.Linq;

static class RuntimeChecks
{
    private static ResourceId Id(string name) => new ResourceId("runtime", "item", name);
    internal static void Run()
    {
        int before = Verify.Count;
        using var bus = new EventBus(error => throw error);
        var context = new ItemRuntimeContext(bus); int main = Thread.CurrentThread.ManagedThreadId;
        CheckSynchronous(bus);
        var registry = new ItemRegistry(); var factory = new ItemFactory(registry);
        var definition = new ItemDefinition(Id("value"), ShapeGrid.SingleCell, b => {
            var probe = new Probe(); b.Add<IValue>(probe); b.Add<IItemStateComponent>(probe);
        });
        definition.InitializeNew(item => item.Components.Get<IValue>().Value = 7); registry.Register(definition);
        using var prepared = factory.PrepareCreateManyAsync(new[] { definition }, 1).GetAwaiter().GetResult();
        var item = factory.Complete(prepared)[0]; var probe = (Probe)item.Components.Get<IValue>();
        Verify.That(item.Lifecycle == ItemLifecycle.Alive && !item.IsMounted && item.Runtime == null && probe.CreateThread != main && probe.Mounts == 0,
            "background private OnCreated finishes without entering runtime");
        var snapshot = factory.Save(item); snapshot["components"][Probe.Key]["value"] = 99;
        bus.Publish(new Notice()); Verify.That(probe.Hits == 0, "private construction does not subscribe to the runtime bus");
        OnWorker<InvalidOperationException>(() => item.Mount(context));
        item.Mount(context); item.Mount(context);
        Verify.That(item.IsMounted && probe.Mounts == 1 && probe.MountThread == main && probe.MountedValue == 7, "main-thread mount is separate, complete and idempotent");
        bus.Publish(new Notice()); Verify.That(probe.Hits == 1, "mount attaches the synchronous runtime handler once despite aliases");
        factory.ApplyData(item, snapshot);
        Verify.That(probe.Value == 99 && probe.ReadThread == main && probe.Derived == 198, "mounted ApplyData updates internal state on main thread");
        OnWorker<InvalidOperationException>(() => factory.ApplyData(item, snapshot));
        OnWorker<InvalidOperationException>(() => factory.ApplyData(item, snapshot.ToString()));
        using var source = factory.Create(definition);
        OnWorker<InvalidOperationException>(() => factory.ApplyData(item, source));
        OnWorker<InvalidOperationException>(() => factory.Save(item));
        OnWorker<InvalidOperationException>(() => item.OnFixedUpdate(1));
        OnWorker<InvalidOperationException>(() => item.Unmount());
        OnWorker<InvalidOperationException>(() => item.Destroy());
        Verify.That(probe.Value == 99 && probe.ReadThread == main && probe.Stops == 0 && item.IsMounted, "wrong-thread operations fail before changing a mounted item");
        item.Unmount(); int hits = probe.Hits;
        bus.Publish(new Notice()); Verify.That(probe.Hits == hits && probe.Unmounts == 1 && item.Runtime == null, "unmount removes external subscriptions and releases runtime ownership");
        snapshot["components"][Probe.Key]["value"] = 123;
        Task.Run(() => factory.ApplyData(item, snapshot)).GetAwaiter().GetResult();
        Verify.That(probe.Value == 123 && probe.ReadThread != main && probe.Derived == 246 && probe.Creates == 1,
            "unmounted worker ApplyData retains private subscriptions without rerunning OnCreated");
        item.Mount(context);
        Verify.That(probe.MountedValue == 123 && probe.MountThread == main && probe.Mounts == 2, "remount sees the prepared latest data on main thread");
        item.Destroy(); bus.Publish(new Notice());
        Verify.That(probe.Unmounts == 2 && probe.Stops == 1 && probe.RuntimeWasDetachedAtDestroy && item.Runtime == null,
            "destroy unmounts external connections before releasing private data");

        CheckFailures(factory, definition, context, bus, snapshot);
        CheckHolder(registry, factory, definition, context);
        CheckRasMutation(registry, factory, context);
        Verify.Throws<ArgumentException>(() => new ItemBuilder().Add<IItemRuntimeLifecycle>(new SharedRuntime()));
        Measure(registry, factory, context);
        Console.WriteLine($"RUNTIME PASS {Verify.Count - before} assertions: synchronous bus, private creation, mount/unmount and ApplyData ownership.");
    }
    private static void OnWorker<T>(Action action) where T : Exception =>
        Verify.Throws<T>(() => Task.Run(action).GetAwaiter().GetResult());
    private static void CheckSynchronous(EventBus bus)
    {
        int caller = Thread.CurrentThread.ManagedThreadId, seen = 0, later = 0;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task effect = null;
        using var first = bus.Subscribe<int>(value => {
            seen = Thread.CurrentThread.ManagedThreadId;
            effect = Task.Run(async () => { await gate.Task; Interlocked.Increment(ref later); });
        });
        int second = 0; using var next = bus.Subscribe<int>(_ => second++);
        bus.Publish(1);
        Verify.That(seen == caller && second == 1 && later == 0 && !effect.IsCompleted,
            "Publish synchronously calls handlers but does not await a handler's independently launched work");
        gate.SetResult(true); effect.GetAwaiter().GetResult(); Verify.That(later == 1, "handler owns its asynchronous effect");
    }
    private static void CheckFailures(ItemFactory factory, ItemDefinition definition, ItemRuntimeContext context, EventBus bus, JObject snapshot)
    {
        using var item = factory.Create(definition); var probe = (Probe)item.Components.Get<IValue>();
        probe.FailMount = true;
        Verify.Throws<InvalidOperationException>(() => item.Mount(context));
        bus.Publish(new Notice());
        Verify.That(item.Runtime == null && item.MountState == ItemMountState.Unmounted && probe.Hits == 0 && probe.Unmounts == 1,
            "failed mount cleans the failing hook's partial connection");
        Task.Run(() => factory.ApplyData(item, snapshot)).GetAwaiter().GetResult();
        probe.FailMount = false; item.Mount(context); probe.FailUnmount = true;
        Verify.Throws<InvalidOperationException>(() => item.Unmount());
        Verify.That(item.MountState == ItemMountState.Faulted && item.Runtime == context, "failed cleanup retains runtime thread restriction");
        OnWorker<InvalidOperationException>(() => factory.ApplyData(item, snapshot));
        Verify.Throws<InvalidOperationException>(() => item.Mount(context));
        probe.FailUnmount = false; item.Unmount();
        Task.Run(() => factory.ApplyData(item, snapshot)).GetAwaiter().GetResult();
        Verify.That(item.Runtime == null && probe.ReadThread != context.MainThreadId, "successful cleanup retry releases the restriction");
    }
    private static void CheckHolder(ItemRegistry registry, ItemFactory factory, ItemDefinition childDefinition, ItemRuntimeContext context)
    {
        var definition = new HolderDefinition(); registry.Register(definition);
        var root = factory.Create(definition); var holder = (Holder)root.Components.Get<IItemMachine>();
        var child = factory.Create(childDefinition); var probe = (Probe)child.Components.Get<IValue>();
        Verify.That(holder.TryPutItem(child, 0) && child.Runtime == null, "private holder construction does not mount children");
        root.Mount(context);
        Verify.That(child.Runtime == context && child.IsMounted && probe.Mounts == 1, "holder mount cascades to contained items");
        var snapshot = factory.Save(child);
        OnWorker<InvalidOperationException>(() => factory.ApplyData(child, snapshot));
        Verify.That(holder.TryPutItem(child, 1) && probe.Mounts == 1 && probe.Unmounts == 0, "moving inside a holder does not rebuild runtime bindings");
        Verify.That(holder.TryExportItem(1, out var exported) && ReferenceEquals(exported, child) && child.Runtime == null, "export detaches contained runtime bindings");
        Task.Run(() => factory.ApplyData(child, snapshot)).GetAwaiter().GetResult();
        Verify.That(holder.TryPutItem(child, 0) && child.IsMounted && probe.Mounts == 2, "inserting into a running holder mounts only the incoming item");
        using var failing = factory.Create(childDefinition); ((Probe)failing.Components.Get<IValue>()).FailMount = true;
        Verify.Throws<InvalidOperationException>(() => holder.TryPutItem(failing, 1));
        Verify.That(holder.GetSlot(1).IsEmpty && failing.Runtime == null, "cleanly failed incoming mount undoes its placement");
        root.Unmount();
        Verify.That(child.Runtime == null && probe.Creates == 1 && probe.Stops == 0, "holder unmount keeps child private data alive");
        Task.Run(() => factory.ApplyData(child, snapshot)).GetAwaiter().GetResult();
        root.Mount(context); root.Destroy();
        Verify.That(child.Lifecycle == ItemLifecycle.Destroyed && probe.RuntimeWasDetachedAtDestroy && probe.Stops == 1,
            "destroying a runtime holder unmounts and releases each owned child");
    }
    private interface IValue : IItemComponent { int Value { get; set; } }
    private static void CheckRasMutation(ItemRegistry registry, ItemFactory factory, ItemRuntimeContext context)
    {
        var definition = new RasDefinition(Id("ras"), ShapeGrid.Rectangle(1, 1));
        definition.Extend(b => b.Add<IValue>(new Probe())); registry.Register(definition);
        using var root = factory.Create(definition); var machine = root.Components.Get<IRasMachine>(); var probe = (Probe)root.Components.Get<IValue>();
        root.Mount(context);
        var upgrades = root.Components.Get<IUpgradable>();
        Verify.That(upgrades.Count == 0, "a RAS definition can declare upgrade support with no default rules");
        OnWorker<InvalidOperationException>(() => upgrades.TryUpgrade(root, ResourceId.Parse("runtime::upgrade/empty"), null));
        OnWorker<InvalidOperationException>(() => machine.TrySetUpgradeLevels(1, 0, 0));
        OnWorker<InvalidOperationException>(() => machine.TrySetUpgradeLevels(0, 0, 1));
        Verify.That(machine.WidthUpgrades == 0 && machine.PowerUpgrades == 0 && machine.SlotsDefinition.Tank.Width == 8,
            "wrong-thread machine updates cannot partially change levels before layout rejection");
        probe.BeforeUnmount = () => machine.TrySetUpgradeLevels(1, 0, 0);
        Verify.Throws<InvalidOperationException>(() => root.Unmount());
        Verify.That(machine.WidthUpgrades == 0 && machine.SlotsDefinition.Tank.Width == 8,
            "unmount callbacks cannot half-commit a parent upgrade");
        probe.BeforeUnmount = null; root.Unmount();
        bool applied = Task.Run(() => machine.TrySetUpgradeLevels(1, 0, 1)).GetAwaiter().GetResult();
        Verify.That(applied && machine.WidthUpgrades == 1 && machine.PowerUpgrades == 1 && machine.SlotsDefinition.Tank.Width == 9,
            "unmounted machine data can change coherently on a worker");
        root.Mount(context);
    }
    private readonly struct Notice { }
    private sealed class Probe : ItemComponent, IValue, IItemStateComponent, IItemRuntimeLifecycle
    {
        internal const string Key = "runtime::component/value";
        private int value; private Action internalChange; private IDisposable subscription;
        internal int Derived, Creates, Stops, CreateThread, MountThread, ReadThread, Mounts, Unmounts, MountedValue, Hits;
        internal bool FailMount, FailUnmount, RuntimeWasDetachedAtDestroy;
        internal Action BeforeUnmount;
        public int Value { get => value; set { this.value = value; internalChange?.Invoke(); } }
        public string StateKey => Key; public int SchemaVersion => 1;
        protected override void OnCreated() { Creates++; CreateThread = Thread.CurrentThread.ManagedThreadId; internalChange = () => Derived = Value * 2; internalChange(); }
        protected override void OnDestroyed() { Stops++; RuntimeWasDetachedAtDestroy = Owner.Runtime == null; internalChange = null; }
        public JObject SaveData() => new JObject { ["value"] = Value };
        public void ReadData(JObject data, int schemaVersion) { ReadThread = Thread.CurrentThread.ManagedThreadId; Value = data.Value<int>("value"); }
        public void OnMount(ItemRuntimeContext context)
        {
            Mounts++; MountThread = Thread.CurrentThread.ManagedThreadId; MountedValue = Value;
            subscription = context.Events.Subscribe<Notice>(_ => Hits++);
            if (FailMount) throw new InvalidOperationException("mount fixture");
        }
        public void OnUnmount()
        {
            Unmounts++; if (FailUnmount) throw new InvalidOperationException("unmount fixture");
            BeforeUnmount?.Invoke();
            subscription?.Dispose(); subscription = null;
        }
    }
    private sealed class HolderDefinition : MachineDefinition
    {
        internal HolderDefinition() : base(Id("holder"), ShapeGrid.Rectangle(1, 1)) { }
        protected override void AssembleComponents(ItemBuilder builder)
        {
            builder.Add<IItemShape>(new ItemShape(BodyShape));
            builder.Add<IItemMachine>(new Holder(this));
        }
    }
    private sealed class Holder : ItemMachine
    {
        internal Holder(HolderDefinition definition) : base(definition, new ISlotBase[] { new BasicSlot(), new BasicSlot() }) { }
        public override string StateKey => "runtime::component/holder"; public override int SchemaVersion => 1;
        public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) => Storage.CanPutSingle(item, index);
        public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) => Storage.TryPutSingle(item, index);
        public override JObject SaveData() => new JObject();
        public override void ReadData(JObject data, int schemaVersion) { }
    }
    private sealed class SharedRuntime : ISharableComponent, IItemRuntimeLifecycle
    { public void OnMount(ItemRuntimeContext context) { } public void OnUnmount() { } }
    private sealed class SimpleRuntime : IItemRuntimeLifecycle
    { public void OnMount(ItemRuntimeContext context) { } public void OnUnmount() { } }
    private static void Measure(ItemRegistry registry, ItemFactory factory, ItemRuntimeContext context)
    {
        var definition = new ItemDefinition(Id("measure"), ShapeGrid.SingleCell, b => b.Add<IItemRuntimeLifecycle>(new SimpleRuntime())); registry.Register(definition);
        using var item = factory.Create(definition);
        for (int i = 0; i < 10000; i++) { item.Mount(context); item.Unmount(); }
        const int count = 100000; var timer = new Stopwatch(); long before = GC.GetAllocatedBytesForCurrentThread();
        timer.Start(); for (int i = 0; i < count; i++) { item.Mount(context); item.Unmount(); } timer.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Verify.That(allocated == 0, "runtime transitions without external work allocate nothing");
        Console.WriteLine($"RUNTIME PERF {count} mount+unmount pairs, 1 hook, {timer.Elapsed.TotalMilliseconds:F3} ms, {allocated} B. No Unity/subscriber work; offline, not FPS.");
        item.Mount(context); timer.Reset(); before = GC.GetAllocatedBytesForCurrentThread();
        timer.Start(); for (int i = 0; i < count; i++) item.OnFixedUpdate(.02); timer.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - before; item.Unmount();
        Verify.That(allocated == 0, "mounted fixed-update thread checks allocate nothing");
        Console.WriteLine($"RUNTIME UPDATE {count} mounted dispatches, 0 update hooks, {timer.Elapsed.TotalMilliseconds:F3} ms, {allocated} B. Includes local thread check only; no FPS claim.");
    }
}
