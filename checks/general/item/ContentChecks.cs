using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Upgrades;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json.Linq;

static class ContentChecks
{
    public static void Run()
    {
        Check(typeof(ItemFactory).Assembly == typeof(RasDefinition).Assembly &&
            typeof(ItemFactory).Assembly.GetName().Name == "ProbablyOverhaul", "gameplay and core use the ProbablyOverhaul assembly");
        CheckLifecycle(); CheckSharedPackage(); CheckVersionedData(); CheckEvents();
        Console.WriteLine($"Content lifecycle, category binding, schema readers and shared EventBus contracts passed (offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}).");
    }
    private sealed class Mod : ContentMod
    {
        internal Action<CategoryWriter> Categories;
        internal Action<ItemWriter> Items;
        internal Action<ContentContext> Setup;
        internal Mod(string source, params string[] dependencies) : base(source, dependencies) { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Categories, RegisterCategories);
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
        }

        private void RegisterCategories(CategoryWriter context) => Categories?.Invoke(context);
        private void RegisterItems(ItemWriter context) => Items?.Invoke(context);
        public override void PostSetupContent(ContentContext context) => Setup?.Invoke(context);
    }
    private static void CheckSharedPackage()
    {
        using var events = new EventBus(error => throw error);
        var order = new List<string>();
        var dependency = new Mod("orchard") { Setup = _ => order.Add("orchard") };
        var first = new Mod("vintner") { Setup = _ => order.Add("one") };
        var second = new Mod("vintner","orchard") { Setup = _ => order.Add("two") };
        var mods = new[] { first, new Mod("ps"), second, dependency };
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.BeginLoad(mods, sharedPackage: mod => mod == first || mod == second);
        Check(content.TryPublish() && string.Join(",", order) == "orchard,one,two", "parts of one package share a namespace and dependency ordering");
        var mixed = new ContentRegistration(new ItemRegistry(), events);
        Expect<ArgumentException>(() => mixed.BeginLoad(mods, sharedPackage: mod => mod == second));
    }

    private static void CheckLifecycle()
    {
        var items = new ItemRegistry(); var factory = new ItemFactory(items);
        using var events = new EventBus(error => throw error);
        var registration = new ContentRegistration(items, events);
        var order = new List<string>();
        var machine = RasRules.CreateRas(ShapeGrid.Rectangle(1, 1));
        ItemCategoryDefinition tools = null, special = null;
        ContentContext retained = null;
        CategoryWriter categoryWriter = null;
        ItemWriter itemWriter = null;
        ItemDefinition tool = null;
        ItemDefinition bare = null, custom = null;
        using var workerEntered = new System.Threading.ManualResetEventSlim();
        using var releaseWorker = new System.Threading.ManualResetEventSlim();
        var batchDefinition = new ItemDefinition(ResourceId.Parse("a::item/batch"), ShapeGrid.SingleCell, _ => {
            workerEntered.Set();
            if (!releaseWorker.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Batch worker was not released.");
        });
        var categoryUpgradeId = ResourceId.Parse("a::machine_upgrade/category_only");
        int seen = 0;
        var seenAll = new HashSet<ResourceId>();
        var vanilla = new Mod("ps") {
            Categories = c => {
                order.Add("base categories");
                foreach (string id in new[] { "power_source", "water_filter", "feed_dispenser", "auto_butcher", "container", "fish", "fish_group", "food" }) c.RegisterCategory(id);
            },
            Items = c => { order.Add("base items"); c.Register(machine); Expect<InvalidOperationException>(() => c.ForAllItems(_ => { })); },
            Setup = c => { order.Add("base setup"); Expect<InvalidOperationException>(() => factory.Create(machine.Id)); }
        };
        var a = new Mod("a") {
            Categories = c => { order.Add("a categories"); categoryWriter = c; tools = c.RegisterCategory("tools"); },
            Items = c => {
                order.Add("a items");
                itemWriter = c;
                c.Register(batchDefinition);
                special = c.Categories.Get(ResourceId.Parse("b::category/special"));
                tool = new ItemDefinition(ResourceId.Parse("a::item/tool"), ShapeGrid.SingleCell);
                tool.AddCategory(tools); tool.AddCategory(special); c.Register(tool);
                bare = new ItemDefinition(ResourceId.Parse("a::item/bare"), ShapeGrid.SingleCell);
                bare.AddCategory(tools); c.Register(bare);
                custom = new ItemDefinition(ResourceId.Parse("a::item/custom_category"), ShapeGrid.SingleCell);
                custom.AddCategory(special); c.Register(custom);
                var upgrade = new UpgradeDefinition(categoryUpgradeId, (_, _, _) => true);
                upgrade.UseCategories.Add(tools.Id); c.Items.GetShared<IUpgradable>(machine.Id).Register(c, upgrade);
            },
            Setup = c => {
                order.Add("a setup"); machine.TankBaseWidth = 11;
                c.ReplaceHandler(machine, RasSlotRole.Tank, _ => false);
                c.Items.GetShared<IUpgradable>(machine.Id).ReplaceHandler(c, RasRules.HeightUpgrade, (_, _, _) => false);
                retained = c;
            }
        };
        var b = new Mod("b", "a") {
            Categories = c => { order.Add("b categories"); c.RegisterCategory("special"); Check(c.Categories.Get(tools.Id) == tools, "dependency category available"); },
            Items = c => order.Add("b items"),
            Setup = c => {
                order.Add("b setup"); Check(c.Items.Get<RasDefinition>(machine.Id).TankBaseWidth == 11, "immediate setup visibility");
                c.ForCategories(_ => seen++, tools.Id, special.Id);
                c.ForItems(item => Check(ReferenceEquals(item, tool), "direct item selection"), tool.Id);
                c.ForAllItems(item => { seenAll.Add(item.Id); item.Extend(builder => builder.Add<IItemInfoProvider>(new AllItemsMarker())); });
                c.ReplaceHandler(machine, RasSlotRole.Tank, _ => true);
                c.Items.GetShared<IUpgradable>(machine.Id).ReplaceHandler(c, RasRules.HeightUpgrade, (_, _, _) => true);
                c.Items.GetShared<IUpgradable>(machine.Id).ReplaceHandler(c, RasRules.HeightUpgrade, (_, _, _) => true);
                Check(ReferenceEquals(c.Events, events), "Mods share the host event bus");
            }
        };
        registration.Load(new ContentMod[] { b, a, vanilla });
        Check(string.Join("|", order) == "base categories|a categories|b categories|base items|a items|b items|base setup|a setup|b setup", "phases and dependency order");
        Check(seen == 3, "overlapping category targets edit each definition once");
        Check(seenAll.Count == 5 && seenAll.Contains(machine.Id) && seenAll.Contains(batchDefinition.Id), "ForAllItems visits uncategorized and cross-mod definitions");
        Check(registration.Conflicts.Count == 3 && registration.Conflicts[2].PreviousSource == "b" && registration.Conflicts[2].WinningSource == "b", "second and same-source subsequent overrides warn");
        var pending = factory.PrepareCreateManyAsync(new[] { batchDefinition, batchDefinition }, 2);
        try
        {
            Check(workerEntered.Wait(TimeSpan.FromSeconds(10)), "published construction reached a worker");
            var published = registration.Items.Get(batchDefinition.Id);
            Expect<InvalidOperationException>(() => published.Extend(_ => { }));
            Expect<InvalidOperationException>(() => published.InitializeNew(_ => { }));
            Expect<InvalidOperationException>(() => published.AddCategory(tools));
            Expect<InvalidOperationException>(() => published.RemoveCategory(special));
            Expect<InvalidOperationException>(() => special.ShowInTooltip = false);
            Expect<InvalidOperationException>(() => special.TooltipColor = "#000000");
            Expect<InvalidOperationException>(() => special.NameSource = () => "late");
            Expect<InvalidOperationException>(() => published.DefaultName = "late");
            Expect<InvalidOperationException>(() => published.DefaultDescription = "late");
            Expect<InvalidOperationException>(() => published.DefaultUnitValue = 123);
            Expect<InvalidOperationException>(() => published.NameSource = _ => "late");
            Expect<InvalidOperationException>(() => published.DescriptionSource = _ => "late");
            Expect<InvalidOperationException>(() => machine.TankBaseWidth = 100);
        }
        finally { releaseWorker.Set(); }
        using var completed = pending.GetAwaiter().GetResult();
        Check(completed.Count == 2, "parallel construction completes from the published recipe");
        using var created = factory.Create(machine.Id);
        Check(created.Components.Get<IRasMachine>().SlotsDefinition.Tank.Width == 11, "published edited machine is the item definition");
        using var createdTool = factory.Create(tool.Id);
        Check(createdTool.Categories.Contains(tools.Id) && tool.HasCategory(special), "instance inherits definition categories");
        using var bareItem = factory.Create(bare.Id);
        Check(created.Components.Get<IUpgradable>().GetUpgrade(categoryUpgradeId).Matches(bareItem),
            "category upgrade matches definition membership without requiring an instance category component");
        using var customItem = factory.Create(custom);
        Check(!created.Components.Get<IUpgradable>().GetUpgrade(categoryUpgradeId).Matches(customItem),
            "an item outside the requested category is ineligible");
        var rule = created.Components.Get<IUpgradable>().GetUpgrade(categoryUpgradeId);
        using var sibling = factory.Create(bare);
        int revision = bareItem.Components.InformationVersion;
        Check(bareItem.Categories.Set(tools, false) && bareItem.Categories.Set(special, true) &&
            !bareItem.Categories.Set(special, true) && bareItem.Components.InformationVersion == revision + 2 &&
            !rule.Matches(bareItem) && rule.Matches(sibling) && !sibling.Categories.Contains(special) && bare.HasCategory(tools),
            "only the changed instance loses eligibility, and a repeated write stays clean");
        using var roundTrip = factory.Restore(factory.SaveToString(bareItem));
        Check(!roundTrip.Categories.Contains(tools) && roundTrip.Categories.Contains(special), "restore category additions and removals");
        var reordered = new CategoryRegistry();
        var rerankedSpecial = reordered.Register(special.Id);
        for (int i = 0; i < 64; i++) reordered.Register(new ResourceId("a", "category", "unused" + i));
        var rerankedTools = reordered.Register(tools.Id);
        var freshRegistry = new ItemRegistry(reordered);
        var freshDefinition = new ItemDefinition(bare.Id, ShapeGrid.SingleCell);
        freshDefinition.AddCategory(rerankedTools);
        freshRegistry.Register(freshDefinition);
        var freshFactory = new ItemFactory(freshRegistry);
        using var rerankedItem = freshFactory.Restore(factory.SaveToString(bareItem));
        using var backAgain = factory.Restore(freshFactory.SaveToString(rerankedItem));
        Check(rerankedItem.Categories.Contains(rerankedSpecial) && !rerankedItem.Categories.Contains(rerankedTools) &&
            !backAgain.Categories.Contains(tools) && backAgain.Categories.Contains(special),
            "persistent IDs survive category registration reorder and bitset word boundaries");
        factory.ApplyData(roundTrip, sibling);
        Check(roundTrip.Categories.Contains(tools) && !roundTrip.Categories.Contains(special), "applying untouched membership clears previous changes");
        Check(customItem.Categories.Set(tools, true) && rule.Matches(customItem), "adding membership makes the item eligible");
        Expect<InvalidOperationException>(() => categoryWriter.RegisterCategory("late"));
        Expect<InvalidOperationException>(() => retained.ReplaceHandler(machine, RasSlotRole.Tank, _ => false));
        Expect<InvalidOperationException>(() => retained.ForAllItems(_ => { }));
        Expect<InvalidOperationException>(() => itemWriter.Register(tool));
        using (var uncategorizedBatchItem = factory.Create(batchDefinition.Id))
            Check(uncategorizedBatchItem.TryGet<IItemInfoProvider>(out _), "ForAllItems extends uncategorized items before publish");

        for (int i = 0; i < 10000; i++) _ = bareItem.Categories.Contains(special);
        var timer = new Stopwatch(); long bytes = GC.GetAllocatedBytesForCurrentThread(); timer.Start();
        int hits = 0; for (int i = 0; i < 200000; i++) if (bareItem.Categories.Contains(special)) hits++;
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Check(hits == 200000 && bytes == 0, "bound category reads allocate no memory");
        Console.WriteLine($"offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}: boundCategoryQueries=200000, categories=2, ms={timer.Elapsed.TotalMilliseconds:F3}, bytes={bytes}");
        using var failedEvents = new EventBus(error => throw error);
        try
        {
            new ContentRegistration(new ItemRegistry(), failedEvents).Load(new[] { new Mod("ps"), new Mod("probablystolen") });
            throw new Exception("Duplicate normalized sources were accepted.");
        }
        catch (ArgumentException error) { Check(error.Message.Contains("Duplicate normalized mod source 'probablystolen'"), "source collision names normalized identity"); }
        Expect<InvalidOperationException>(() => new ContentRegistration(new ItemRegistry(), failedEvents).Load(new ContentMod[] { new Mod("ps"), new Mod("a", "missing") }));
        Expect<InvalidOperationException>(() => new ContentRegistration(new ItemRegistry(), failedEvents).Load(new ContentMod[] { new Mod("ps"), new Mod("a", "b"), new Mod("b", "a") }));
    }
    private interface IEnergy : IItemComponent { }
    private sealed class Energy : ItemComponent, IEnergy, IDefaultItemStateComponent
    {
        internal const string Key = "test::component/energy";
        private static readonly ItemStateSchema schema = new ItemStateSchema(new JObject { ["energy"] = 41, ["label"] = "default" });
        public string StateKey => Key;
        public int SchemaVersion => 3;
        public ItemStateSchema DataSchema => schema;
        internal int Value = 41, InitialValue, ReadVersion;
        internal string Label = "default";
        public JObject SaveData() => new JObject { ["energy"] = Value, ["label"] = Label };
        public void ReadData(JObject data, int schemaVersion)
        {
            ReadVersion = schemaVersion;
            if (schemaVersion != SchemaVersion) throw new ArgumentException("Unsupported test energy version.");
            if (!schema.TryReadDataWithDefault(data, out var current, false)) throw new ArgumentException("Invalid energy data.");
            Value = current.Value<int>("energy"); Label = current.Value<string>("label");
        }
        protected override void OnCreated() => InitialValue = Value;
    }
    private interface IBag : IItemComponent { }
    private sealed class Bag : ItemComponent, IBag, IItemDocumentStateComponent
    {
        private readonly IItemFactory factory;
        internal IGameItem Child;
        internal Bag(IItemFactory factory) { this.factory = factory; }
        public string StateKey => "test::component/bag";
        public int SchemaVersion => 1;
        public JObject SaveData() => SaveData(factory);
        public JObject SaveData(IItemFactory operationFactory) => new JObject { ["child"] = Child == null ? JValue.CreateNull() : operationFactory.Save(Child) };
        public void ReadData(JObject data, int schemaVersion) => ReadData(data, schemaVersion, factory);
        public void ReadData(JObject data, int schemaVersion, IItemFactory operationFactory)
        {
            if (schemaVersion != 1) throw new ArgumentException("Unsupported bag schema.");
            Child = data["child"] is JObject child ? operationFactory.Restore(child) : null;
        }
        protected override void OnDestroyed() => Child?.Destroy();
    }
    private static void CheckVersionedData()
    {
        var items = new ItemRegistry(); var factory = new ItemFactory(items);
        var energyId = ResourceId.Parse("test::item/energy");
        var bagId = ResourceId.Parse("test::item/bag");
        int initializeCount = 0;
        var energyDef = new ItemDefinition(energyId, ShapeGrid.SingleCell, b => b.Add<IEnergy>(new Energy()));
        energyDef.InitializeNew(item => { initializeCount++; ((Energy)item.Components.Get<IEnergy>()).Value = 99; });
        items.Register(energyDef);
        items.Register(new ItemDefinition(bagId, ShapeGrid.SingleCell, b => b.Add<IBag>(new Bag(b.Factory))));
        using var bagItem = factory.Create(bagId);
        var bag = (Bag)bagItem.Components.Get<IBag>(); bag.Child = factory.Create(energyId);
        var saved = factory.Save(bagItem);
        Check(saved.First.Path == "componentSchemas" && saved["componentSchemas"][Energy.Key].Value<int>() == 3, "root header includes nested component versions");
        var child = (JObject)saved["components"][bag.StateKey]["child"];
        Check(child["componentSchemas"] == null, "nested snapshots don't repeat the header");
        child["components"][Energy.Key]["energy"] = 12;
        child["components"]["removed::component/old"] = new JObject();
        Expect<ArgumentException>(() => factory.ApplyData(bagItem, saved));
        using var restored = factory.Restore(saved);
        var restoredEnergy = (Energy)((Bag)restored.Components.Get<IBag>()).Child.Components.Get<IEnergy>();
        Check(restoredEnergy.Value == 12 && restoredEnergy.ReadVersion == 3 && restoredEnergy.InitialValue == 12 && initializeCount == 1, "nested reader receives saved version before OnCreated, without new initialization");
        var latest = factory.Save(restored);
        restoredEnergy.Value = 7;
        Check(!restoredEnergy.TryReadDataWithDefault(new JObject { ["obsolete"] = 1 }) && restoredEnergy.Value == 7, "strict default reader fails without changing state");
        Check(restoredEnergy.TryReadDataWithDefault(new JObject { ["obsolete"] = 1 }, false) && restoredEnergy.Value == 41, "non-strict reader discards old fields and fills new defaults");
        Check(!restoredEnergy.TryReadDataWithDefault(new JObject { ["energy"] = "wrong" }, false), "default reader doesn't guess incompatible types");
        var missing = factory.Save(bag.Child); ((JObject)missing["components"]).Remove(Energy.Key);
        missing["components"]["removed::component/old"] = new JObject { ["old"] = 1 };
        Expect<ArgumentException>(() => factory.ApplyData(bag.Child, missing));
        using var defaultItem = factory.Restore(missing);
        var defaults = (Energy)defaultItem.Components.Get<IEnergy>();
        Check(defaults.Value == 41 && defaults.InitialValue == 41 && initializeCount == 1, "a newly added component uses restore defaults");
        Check(factory.Save(defaultItem)["components"]["removed::component/old"] == null, "unknown component isn't carried into the next save");
        var bad = (JObject)saved.DeepClone(); bad["componentSchemas"][Energy.Key] = 999;
        Expect<ArgumentException>(() => factory.Restore(bad));
        using var again = factory.Restore(latest);
        Check(((Energy)((Bag)again.Components.Get<IBag>()).Child.Components.Get<IEnergy>()).ReadVersion == 3, "failed reads release their operation context");
        var document = factory.SaveMany(new[] { bagItem, defaultItem });
        Check(document["componentSchemas"][Energy.Key] != null && document["componentSchemas"][bag.StateKey] != null && document["items"][0]["componentSchemas"] == null &&
            document["items"][1]["componentSchemas"] == null, "multiple roots and nested items share one document header");
        document["items"][0]["components"][bag.StateKey]["child"]["components"]["removed::component/old"] = new JObject();
        document["items"][1]["components"]["removed::component/old"] = new JObject();
        using var parallel = factory.PrepareRestoreManyAsync(document, 2).GetAwaiter().GetResult();
        Check(parallel.Count == 2, "parallel restore skips unavailable root and nested sections");
        var roots = factory.RestoreMany(document);
        try
        {
            Check(roots.Count == 2 && ((Energy)roots[1].Components.Get<IEnergy>()).Value == 41 &&
                ((Energy)((Bag)roots[0].Components.Get<IBag>()).Child.Components.Get<IEnergy>()).Value == 99,
                "document restore distributes the shared versions to roots and nested items");
        }
        finally { foreach (var root in roots) root.Destroy(); }
    }
    private sealed class AllItemsMarker : ItemComponent, IItemInfoProvider
    {
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) =>
            output.Add(new ItemInfoEntry("all-items-marker"));
    }
    private readonly struct Notice { }
    private static void CheckEvents()
    {
        var errors = new List<Exception>();
        using var bus = new EventBus(errors.Add);
        int calls = 0; Action<int> same = _ => calls++;
        var one = bus.Subscribe(same); var two = bus.Subscribe(same);
        one.Dispose(); one.Dispose(); bus.Publish(0);
        Check(calls == 1, "one handle only cancels its own subscription once");
        two.Dispose(); bus.Publish(0); Check(calls == 1, "other handle remains independently releasable");
        bus.Subscribe<Notice>(_ => throw new InvalidOperationException("handler fixture"));
        bus.Subscribe<Notice>(_ => calls++); bus.Publish(new Notice());
        Check(errors.Count == 1 && calls == 2, "host reports an error and remaining listeners still receive the event");
        var channel = bus.GetEvent<int>();
        var order = new List<string>(); IDisposable b = null, c = null;
        using var a = channel.Subscribe(value => {
            order.Add("a" + value);
            if (value == 1) { b.Dispose(); c = channel.Subscribe(v => order.Add("c" + v)); channel.Publish(2); }
        });
        b = channel.Subscribe(value => order.Add("b" + value));
        channel.Publish(1);
        Check(string.Join(",", order) == "a1,a2,c2,b1", "current snapshot remains stable and reentrant publish sees the new subscriptions");
        a.Dispose(); b.Dispose(); c.Dispose();
        int total = 0; using var counter = channel.Subscribe(value => total += value);
        for (int i = 0; i < 10000; i++) channel.Publish(1);
        var timer = new Stopwatch(); long bytes = GC.GetAllocatedBytesForCurrentThread(); timer.Start();
        for (int i = 0; i < 200000; i++) channel.Publish(1);
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Check(total == 210000 && bytes == 0, "bound publish has no snapshot or event boxing allocation");
        Console.WriteLine($"offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}: boundPublish=200000, listeners=1, ms={timer.Elapsed.TotalMilliseconds:F3}, bytes={bytes}");
        bus.Dispose(); counter.Dispose();
        Expect<ObjectDisposedException>(() => channel.Publish(1));
    }
    private static void Check(bool value, string contract) { if (!value) throw new Exception(contract); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new Exception("Expected " + typeof(T).Name); }
}
