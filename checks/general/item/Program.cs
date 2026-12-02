using System;
using System.Collections.Generic;
using System.Diagnostics;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// New core contracts only. Sample capabilities below do not convert any native TagState API.
CheckModifiableProperty();
var id = new ResourceId("example", "item", "test_item");
var registry = new ItemRegistry();
var factory = new ItemFactory(registry);
var definition = new ItemDefinition(id, ShapeGrid.SingleCell, b => {
    var component = new Probe();
    b.Add<IValue>(component);
    b.Add<ISecond>(component);
});
registry.Register(definition);
var incomplete = new ItemDefinition(new ResourceId("example", "item", "no_shape"), _ => { });
using var shaped = factory.Create(new ItemDefinition(incomplete.Id, ShapeGrid.SingleCell));
var shapeSnapshot = factory.Save(shaped);
registry.Register(incomplete);
Expect<InvalidOperationException>(() => factory.Create(incomplete));
Expect<InvalidOperationException>(() => factory.Restore(shapeSnapshot));
using var first = factory.Create(id);
using var second = factory.Create(id.FullId);
var probe = (Probe)first.Components.Get<IValue>();
Check(first.Lifecycle == ItemLifecycle.Alive && first.Definition == definition, "definition and lifecycle");
Check(ReferenceEquals(first.Shape.Grid, ShapeGrid.SingleCell) && !ReferenceEquals(first.Shape, second.Shape) &&
    !first.TryGet<IDynamicItemShape>(out _), "declared static footprint is shared and orientation is per item");
Check(first.InstanceId > 0 && second.InstanceId > first.InstanceId, "increasing integer runtime identities");
Check(first.Components.Count == 2 && ReferenceEquals(probe, first.Components.Get<ISecond>()), "aliases share one component");
Check(probe.Creates == 1 && probe.Owner == first && probe.SawPeer, "complete bindings and owner before start");
probe.Value = 7;
Check(second.Components.Get<IValue>().Value == 1, "per-instance mutable state");
Check(!first.Components.TryGet<IMissing>(out _) && first.Components.Count == 2, "missing read does not create");
Expect<KeyNotFoundException>(() => first.Components.Get<IMissing>());

definition.Extend(b => b.Add<IExtension>(new Extension()));
using var extended = factory.Create(id);
Check(extended.Components.Get<IExtension>() != null && !first.Components.TryGet<IExtension>(out _), "Mod extends subsequent instances");
using var otherFactoryItem = new ItemFactory(registry).Create(id);
Check(otherFactoryItem.InstanceId > extended.InstanceId, "factories share registry identity scope");

var replacement = new ItemDefinition(new ResourceId("example", "item", "replacement"), ShapeGrid.SingleCell, b => b.Add<IValue>(new Probe()));
replacement.Extend(b => { Check(b.Remove<IValue>(), "remove assembly binding"); b.Add<IValue>(new Alternate()); });
registry.Register(replacement);
using var replaced = factory.Create(replacement.Id);
Check(replaced.Components.Get<IValue>() is Alternate, "external implementation replaces capability");

var builder = new ItemBuilder();
builder.Add<IValue>(new Probe());
Expect<InvalidOperationException>(() => builder.Add<IValue>(new Probe()));
Expect<ArgumentException>(() => new ItemBuilder().Add<IMissing>(new Probe()));
Expect<ArgumentNullException>(() => new ItemBuilder().Add<IValue>(null));
Expect<InvalidOperationException>(() => new ItemBuilder().Add<IValue>(probe));
registry.Register(definition);
Check(ReferenceEquals(registry.Get(id), definition), "later definition registration is effective");
Expect<ArgumentException>(() => new ItemDefinition(default, ShapeGrid.SingleCell));
Expect<KeyNotFoundException>(() => factory.Create(new ResourceId("example", "item", "missing")));

var retainedPrice = first.UnitPrice;
retainedPrice.SetModifier(probe, 25);
first.Destroy();
Expect<ObjectDisposedException>(() => retainedPrice.SetModifier(probe, 50));
first.Dispose();
Check(first.Lifecycle == ItemLifecycle.Destroyed && probe.Destroys == 1 && probe.Owner == null && first.Components.Count == 0,
    "destroy once and release owner/bindings");
Check(second.Lifecycle == ItemLifecycle.Alive && second.Components.Get<IValue>().Value == 1, "destroy is instance-local");
var reused = new ItemDefinition(new ResourceId("example", "item", "reused"), ShapeGrid.SingleCell, b => b.Add<IValue>(probe));
registry.Register(reused);
Expect<InvalidOperationException>(() => factory.Create(reused.Id));

var order = new List<string>();
Probe beforeFailure = null, failing = null;
var fails = new ItemDefinition(new ResourceId("example", "item", "fails"), ShapeGrid.SingleCell, b => {
    beforeFailure = new Probe { Label = "first", Order = order };
    failing = new Probe { Label = "second", Order = order, FailStart = true };
    b.Add<IValue>(beforeFailure); b.Add<ISecond>(failing);
});
registry.Register(fails);
Expect<InvalidOperationException>(() => factory.Create(fails.Id));
Check(string.Join(",", order) == "second,first" && beforeFailure.Owner == null && failing.Owner == null, "failed creation cleans in reverse order");

var selfDestroy = new ItemDefinition(new ResourceId("example", "item", "self_destroy"), ShapeGrid.SingleCell, b => b.Add<IValue>(new Probe { DestroyOnStart = true }));
registry.Register(selfDestroy);
Expect<InvalidOperationException>(() => factory.Create(selfDestroy.Id));

var cleanup = new ItemDefinition(new ResourceId("example", "item", "cleanup"), ShapeGrid.SingleCell, b => {
    b.Add<IValue>(new Probe { FailDestroy = true }); b.Add<ISecond>(new Probe());
});
registry.Register(cleanup);
var cleanupItem = factory.Create(cleanup.Id);
var survivor = (Probe)cleanupItem.Components.Get<ISecond>();
Expect<AggregateException>(() => cleanupItem.Destroy());
Check(cleanupItem.Lifecycle == ItemLifecycle.Destroyed && cleanupItem.Components.Count == 0 && survivor.Destroys == 1,
    "cleanup failure does not prevent other releases");
cleanupItem.Destroy();

CheckStateRoundTrip();
CheckItemFields();
MachineChecks.Run();
SlotReviewChecks.Run();
ContentChecks.Run();
ComponentCapabilityChecks.Run();
Measure(false);
Measure(true);
var lateDefinition = new ItemDefinition(id, ShapeGrid.SingleCell);
registry.Register(lateDefinition);
using var lateInstance = factory.Create(id);
Check(lateInstance.Definition == lateDefinition && second.Definition == definition, "later registration replaces only the definition for subsequent instances");
Check(registry.Remove(id) && !registry.TryGet(id, out _) && second.Definition == definition, "definition removal does not destroy live items");
registry.Clear();
Check(registry.Count == 0, "registry releases definitions");
Console.WriteLine("Item core contracts passed. No native API replacement or live game validation in this check.");

void CheckItemFields()
{
    var stock = new ItemDefinition(new ResourceId("example", "item", "packet"), ShapeGrid.SingleCell)
    {
        DefaultName = "Packet", DefaultDescription = "Sealed", DefaultUnitValue = 4_000_000_000L
    };
    registry.Register(stock);
    using var a = factory.Create(stock);
    using var b = factory.Create(stock);
    var plain = factory.Save(a);
    Check(a.UnitValue == 4_000_000_000L && a.Shape.Grid.OccupiedCount == 1 && a.DisplayName == "Packet" &&
        ReferenceEquals(a.Description, b.Description) && plain.Count == 3, "shared metadata uses no component or saved defaults");
    using var language = new ProbablyOverhaul.I18n.I18n();
    var catalog = language.ForSource("example");
    var description = catalog.Bind(stock.Id, "description");
    catalog.Register("en", new Dictionary<string, string> { [description.LocalKey] = "Sealed packet" });
    catalog.Register("fr", new Dictionary<string, string> { [description.LocalKey] = "Sachet scellé" });
    stock.DescriptionSource = _ => description.Value;
    stock.NameSource = item => item == a ? "First packet" : null;
    var rows = new ProbablyOverhaul.Unity.ShopItemInfoRows();
    bool Read() => rows.Read(a, ItemInfoView.Summary, includeItemText: true);
    string VisibleText(int row) => System.Text.RegularExpressions.Regex.Replace(rows[row].Text, "<[^>]+>", "");
    Check(Read() && rows.Count == 2 && VisibleText(0) == "First packet" && VisibleText(1) == "Sealed packet" &&
        !Read() && b.DisplayName == "Packet", "panel reads the shared resolver for the selected instance");
    using var root = language.MountRoot(rows);
    language.SetLocale("fr");
    Check(Read() && VisibleText(1) == "Sachet scellé", "language edits refresh visible defaults");
    long beforeReads = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 1000; i++)
        if (Read() || a.UnitValue != 4_000_000_000L) throw new Exception("Unchanged metadata differs");
    long steadyBytes = GC.GetAllocatedBytesForCurrentThread() - beforeReads;
    Check(steadyBytes == 0, "repeated item text and value reads allocate no memory");
    Console.WriteLine($"Item fields: 1000 unchanged panel reads, two localized/literal rows and base value, {steadyBytes} B (offline).");
    a.CustomName = "Mine";
    a.CustomDescription = "";
    using var restored = factory.Restore(factory.Save(a));
    Check(Read() && rows.Count == 1 && VisibleText(0) == "Mine (First packet)" && b.Description == "Sachet scellé" &&
        restored.CustomName == "Mine" && restored.Description == "", "literal overrides survive restore and do not affect a sibling");
    factory.ApplyData(a, plain);
    Check(a.CustomName == null && a.CustomDescription == null && Read() && rows.Count == 2 &&
        VisibleText(0) == "First packet", "applying a snapshot without overrides restores inheritance");
}

void CheckStateRoundTrip()
{
    int newInitializations = 0;
    StateProbe latestState = null;
    StateView latestView = null;
    var stateId = new ResourceId("example", "item", "stateful");
    var stateDefinition = new ItemDefinition(stateId, ShapeGrid.SingleCell, b => {
        // Consumer deliberately starts before its source. Data must already be complete.
        b.Add<IStateView>(latestView = new StateView());
        latestState = new StateProbe();
        b.Add<IStateProbe>(latestState);
        b.Add<ISecond>(latestState);
    });
    stateDefinition.InitializeNew(item => {
        newInitializations++;
        var state = (StateProbe)item.Components.Get<IStateProbe>();
        var view = (StateView)item.Components.Get<IStateView>();
        Check(state.Creates == 0 && view.Creates == 0 && state.ListenerCount == 0,
            "data initialization does not register listeners");
        state.Set(7);
        state.Labels.Add("new");
        view.Factor = 3;
    });
    registry.Register(stateDefinition);
    using var original = factory.Create(stateId);
    var originalState = latestState;
    var originalView = latestView;
    Check(originalView.Current == 21 && originalState.ListenerCount == 1, "OnCreated subscribes and synchronizes initial state");
    originalState.Set(9);
    Check(originalView.Current == 27, "local component subscription remains functional");

    var saved = factory.Save(original);
    Check(saved.Count == 3 && saved["itemID"].Value<string>() == stateId.FullId &&
        ((JObject)saved["components"]).Count == 3, "save contains definition and unique persistent components, no runtime ID");
    originalState.Labels.Add("after-save");
    originalState.Set(12);
    using var restored = factory.Restore(saved);
    var restoredState = (StateProbe)restored.Components.Get<IStateProbe>();
    var restoredView = (StateView)restored.Components.Get<IStateView>();
    Check(restoredState.Value == 9 && restoredState.Labels.Count == 1 && restoredView.Factor == 3 && restoredView.Current == 27,
        "round trip restores component state before initial synchronization");
    Check(newInitializations == 1 && restored.InstanceId > original.InstanceId && restoredState.Creates == 1,
        "restore skips new-item initialization and allocates a new runtime identity");
    Check(!ReferenceEquals(originalState, restoredState) && !ReferenceEquals(originalState.Labels, restoredState.Labels),
        "restored components own independent mutable state");
    ((JArray)saved["components"][StateProbe.Key]["labels"]).Add("after-restore");
    Check(restoredState.Labels.Count == 1, "restored state does not retain the input JSON collection");

    string text = factory.SaveToString(restored);
    using var fromText = factory.Restore(text);
    Check(JToken.DeepEquals(factory.Save(restored), factory.Save(fromText)), "text round trip preserves persistent output");
    int identity = original.InstanceId;
    factory.ApplyData(original, restored);
    Check(original.InstanceId == identity && ReferenceEquals(originalState, original.Components.Get<IStateProbe>()) &&
        originalState.Value == 9 && originalState.Labels.Count == 1 && newInitializations == 1,
        "ApplyData updates component-owned data without replacing identity or component objects");

    Expect<JsonReaderException>(() => factory.Restore("not json"));
    Expect<ArgumentException>(() => factory.ApplyData(original, new JObject {
        ["itemID"] = id.FullId, ["components"] = new JObject() }));
    Expect<ArgumentException>(() => factory.ApplyData(original, new JObject {
        ["itemID"] = stateId.FullId, ["components"] = new JObject() }));
    var unknownState = JObject.Parse(text);
    ((JObject)unknownState["components"]).Remove(StateProbe.Key);
    unknownState["components"]["unknown::state"] = new JObject();
    Expect<ArgumentException>(() => factory.ApplyData(original, unknownState));
    var badState = JObject.Parse(text);
    badState["components"][StateProbe.Key]["value"] = -1;
    Expect<ArgumentOutOfRangeException>(() => factory.Restore(badState));
    Check(latestState.Creates == 0 && latestView.Creates == 0 && latestState.ListenerCount == 0 &&
        latestState.Owner == null && latestView.Owner == null && latestState.Destroys == 1,
        "failed restore cleans unpublished components without registering subscriptions");
    Console.WriteLine("Create/Save/Restore, component-owned state, pre-OnCreated data and initial synchronization passed.");
}

void Measure(bool extras)
{
    var measured = new ItemDefinition(new ResourceId("bench", "item", extras ? "nine" : "one"), ShapeGrid.SingleCell, b => {
        b.Add<IValue>(new Probe());
        if (!extras) return;
        b.Add<IExtra<int>>(new Extra<int>()); b.Add<IExtra<string>>(new Extra<string>());
        b.Add<IExtra<float>>(new Extra<float>()); b.Add<IExtra<double>>(new Extra<double>());
        b.Add<IExtra<long>>(new Extra<long>()); b.Add<IExtra<short>>(new Extra<short>());
        b.Add<IExtra<byte>>(new Extra<byte>()); b.Add<IExtra<object>>(new Extra<object>());
    });
    var measurements = new ItemRegistry(); measurements.Register(measured);
    var measuredFactory = new ItemFactory(measurements);
    var timer = new Stopwatch();
    long bytes = GC.GetAllocatedBytesForCurrentThread();
    timer.Start();
    using var target = measuredFactory.Create(measured.Id);
    timer.Stop();
    long firstBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
    double firstMs = timer.Elapsed.TotalMilliseconds;
    var expected = target.Components.Get<IValue>();
    for (int i = 0; i < 10000; i++) _ = target.Components.Get<IValue>();
    bytes = GC.GetAllocatedBytesForCurrentThread(); timer.Restart();
    for (int i = 0; i < 200000; i++)
    {
        if (!ReferenceEquals(target.Components.Get<IValue>(), expected)) throw new Exception("unstable lookup");
        if (target.Components.TryGet<IMissing>(out _)) throw new Exception("unexpected binding");
    }
    timer.Stop();
    long queryBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
    Check(queryBytes == 0, "repeated component reads allocate no memory");
    double queryMs = timer.Elapsed.TotalMilliseconds;
    bytes = GC.GetAllocatedBytesForCurrentThread(); timer.Restart();
    for (int i = 0; i < 1000; i++) measuredFactory.Create(measured.Id).Destroy();
    timer.Stop();
    long creationBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
    Console.WriteLine($"Offline .NET 7: components={target.Components.Count}; firstCreateMs={firstMs:F4}, firstCreateBytes={firstBytes}; " +
        $"hitReads=200000, misses=200000, queryMs={queryMs:F3}, queryBytes={queryBytes}; " +
        $"createDestroyCycles=1000, cycleMs={timer.Elapsed.TotalMilliseconds:F3}, cycleBytes={creationBytes}");
}

static void CheckModifiableProperty()
{
    int reductions = 0, changes = 0;
    var stat = new ModifiableProperty<int>(1, (total, digit) => { reductions++; return checked(total * 10 + digit); });
    stat.Changed += (previous, current) => { Check(stat.Value == current && previous != current, "notify after commit"); changes++; };
    IWritableBaseProperty<int> writable = stat;
    IModifiableProperty<int> view = writable;
    var first = new object();
    var second = new object();
    view.SetModifier(first, 2);
    view.SetModifier(second, 3);
    view.SetModifier(first, 4);
    writable.SetBase(2);
    Check(view.Value == 243 && changes == 4, "replace one source in place and change base under active contributions");
    Expect<OverflowException>(() => view.SetModifier(first, int.MaxValue));
    Expect<OverflowException>(() => writable.SetBase(int.MaxValue));
    view.RemoveModifier(new object());
    Check(writable.BaseValue == 2 && view.Value == 243 && changes == 4, "failed writes preserve sources, base and result");
    long start = GC.GetAllocatedBytesForCurrentThread();
    int calls = reductions, sum = 0;
    for (int i = 0; i < 100_000; i++) sum += view.Value;
    long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
    Check(sum == 24_300_000 && calls == reductions && bytes == 0, "reads use the cached value without allocation");
    view.RemoveModifier(second);
    Check(view.Value == 24, "prior rejected replacement left the original source intact");
    view.RemoveModifier(first);
    writable.SetBase(2);
    Check(view.Value == 2 && changes == 6, "last removal returns to base, unchanged result is silent");
}

static void Check(bool condition, string contract) { if (!condition) throw new Exception(contract); }
static void Expect<T>(Action action) where T : Exception
{
    try { action(); } catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}

interface IValue : IItemComponent { int Value { get; } }
interface ISecond : IItemComponent { }
interface IMissing : IItemComponent { }
interface IExtension : IItemComponent { }
interface IExtra<T> : IItemComponent { }
interface IStateProbe : IItemComponent { }
interface IStateView : IItemComponent { }
sealed class Extra<T> : ItemComponent, IExtra<T> { }
sealed class Extension : ItemComponent, IExtension { }
sealed class Alternate : ItemComponent, IValue { public int Value => 2; }
sealed class Probe : ItemComponent, IValue, ISecond
{
    public int Value { get; set; } = 1;
    public int Creates, Destroys;
    public bool SawPeer, FailStart, FailDestroy, DestroyOnStart;
    public string Label;
    public List<string> Order;
    protected override void OnCreated()
    {
        Creates++;
        SawPeer = Owner.Components.TryGet<ISecond>(out _);
        if (FailStart) throw new InvalidOperationException("start fixture");
        if (DestroyOnStart) Owner.Destroy();
    }
    protected override void OnDestroyed()
    {
        Destroys++;
        Order?.Add(Label);
        if (FailDestroy) throw new InvalidOperationException("cleanup fixture");
    }
}

sealed class StateProbe : ItemComponent, IStateProbe, ISecond, IItemStateComponent
{
    public const string Key = "example::state/probe";
    public string StateKey => Key;
    public int SchemaVersion => 1;
    public int Value { get; private set; }
    public List<string> Labels { get; } = new List<string>();
    public int Creates, Destroys;
    public event Action Changed;
    public int ListenerCount => Changed?.GetInvocationList().Length ?? 0;
    public void Set(int value)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        Value = value;
        Changed?.Invoke();
    }
    public JObject SaveData() => new JObject { ["value"] = Value, ["labels"] = new JArray(Labels) };
    public void ReadData(JObject data, int schemaVersion)
    {
        Set(data["value"].Value<int>());
        Labels.Clear();
        foreach (var label in (JArray)data["labels"]) Labels.Add(label.Value<string>());
    }
    protected override void OnCreated() => Creates++;
    protected override void OnDestroyed() { Destroys++; Changed = null; }
}

sealed class StateView : ItemComponent, IStateView, IItemStateComponent
{
    private StateProbe source;
    public string StateKey => "example::state/view";
    public int SchemaVersion => 1;
    public int Factor { get; set; } = 1;
    public int Current { get; private set; }
    public int Creates;
    public JObject SaveData() => new JObject { ["factor"] = Factor };
    public void ReadData(JObject data, int schemaVersion) => Factor = data["factor"].Value<int>();
    protected override void OnCreated()
    {
        Creates++;
        source = (StateProbe)Owner.Components.Get<IStateProbe>();
        source.Changed += Synchronize;
        Synchronize();
    }
    private void Synchronize() => Current = source.Value * Factor;
    protected override void OnDestroyed()
    {
        if (source != null) source.Changed -= Synchronize;
        source = null;
    }
}
