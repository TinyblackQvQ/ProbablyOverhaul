using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Matter = ProbablyOverhaul.Chemistry.Chemical;

static class ChemicalDocumentChecks
{
    private static int assertions;
    private const string StateKey = "probablystolen::component/item_liquid";
    private static ResourceId Id(string name) => new ResourceId("document", "chemical", name);
    private static readonly ResourceId ItemId = new ResourceId("document", "item", "bottle");
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { assertions++; return; } throw new Exception("Expected " + typeof(T).Name); }
    internal static void Run()
    {
        var world = new World("beta", "alpha", "gamma");
        using var first = world.Factory.Create(ItemId); using var second = world.Factory.Create(ItemId);
        var a = (LiquidContainer)first.Components.Get<ILiquidContainer>(); var b = (LiquidContainer)second.Components.Get<ILiquidContainer>();
        a.SetAmount(world.Catalog.Get(Id("gamma")), 700); a.SetTemperature(37.5);
        b.SetAmount(world.Catalog.Get(Id("alpha")), 120); b.SetAmount(world.Catalog.Get(Id("gamma")), 50);
        var doc = world.Factory.SaveMany(new[] { first, second });
        Check(((JArray)doc["chemicalIds"]).Count == 2 && doc["chemicalIds"][0].Value<string>() == Id("gamma").FullId,
            "header contains only used identities in document-local order, not catalog indices");
        Check(doc["componentSchemas"][StateKey].Value<int>() == 2 && Body(doc, 0)["components"] is JArray,
            "liquid schema2 stores numeric index/amount pairs");
        Check(Body(doc, 0)["components"].Values<int>().SequenceEqual(new[] { 0, 700 }) &&
            Body(doc, 1)["components"].Values<int>().SequenceEqual(new[] { 1, 120, 0, 50 }), "shared identities reused across roots");
        Check(doc["items"].Children<JObject>().All(x => x["chemicalIds"] == null), "only document root holds identities");
        var restored = world.Factory.RestoreMany(doc);
        Check(JToken.DeepEquals(world.Factory.SaveMany(restored), doc), "multi-root roundtrip preserves normalized document");
        Destroy(restored);
        var reordered = new World("gamma", "beta", "alpha");
        var moved = reordered.Factory.RestoreMany(doc);
        Check(Liquid(moved[0]).Contents.GetAmount(reordered.Catalog.Get(Id("gamma"))) == 700 &&
            Liquid(moved[1]).Contents.GetAmount(reordered.Catalog.Get(Id("alpha"))) == 120 &&
            Liquid(moved[0]).Contents.Temperature == 37.5, "catalog registration order does not change saved identity or state");
        Check(reordered.Catalog.GetAt(0).Id.Equals(Id("gamma")) && reordered.Catalog.Get(Id("alpha")).Id.Equals(Id("alpha")),
            "published name sorting does not reorder runtime indices");
        Destroy(moved);

        var flipped = (JObject)doc.DeepClone();
        flipped["chemicalIds"] = new JArray(((JArray)doc["chemicalIds"]).Reverse());
        foreach (var item in (JArray)flipped["items"])
        {
            var pairs = (JArray)item["components"][StateKey]["components"];
            for (int i = 0; i < pairs.Count; i += 2) pairs[i] = 1 - pairs[i].Value<int>();
        }
        var one = world.Factory.PrepareRestoreManyAsync(doc, 2); var two = world.Factory.PrepareRestoreManyAsync(flipped, 2);
        Task.WhenAll(one, two).GetAwaiter().GetResult();
        using var firstBatch = one.Result; using var secondBatch = two.Result;
        var rootsA = world.Factory.Complete(firstBatch); var rootsB = world.Factory.Complete(secondBatch);
        Check(JToken.DeepEquals(world.Factory.SaveMany(rootsA), world.Factory.SaveMany(rootsB)),
            "parallel documents with reversed local identity tables remain isolated");
        Destroy(rootsA); Destroy(rootsB);

        var single = world.Factory.Save(first);
        Check(single["chemicalIds"][0].Value<string>() == Id("gamma").FullId, "single-root factory document has identity header");
        world.Factory.ApplyData(second, single);
        Check(b.Contents.Volume == 700 && b.Contents.Temperature == 37.5, "ApplyData binds its own document identity table");
        int changed = 0; b.Changed += _ => changed++;
        b.SetAmount(world.Catalog.Get(Id("gamma")), 5); changed = 0;
        b.ReadData(a.SaveData(), 2);
        Check(changed == 1 && b.Contents.Volume == 700, "standalone component document roundtrip commits once");
        var empty = new JObject { ["components"] = new JArray() };
        b.ReadData(empty, 2);
        Check(b.Contents.Volume == 0 && b.Contents.Temperature == 20, "missing identity header with no entries has default state");

        Expect<ArgumentException>(() => world.Factory.Restore(Mutate(single, body => body["components"] = new JArray(0))));
        Expect<ArgumentException>(() => world.Factory.Restore(Mutate(single, body => body["components"] = new JArray(99, 1))));
        Expect<ArgumentException>(() => world.Factory.Restore(Mutate(single, body => body["components"] = new JArray(-1, 1))));
        Expect<ArgumentException>(() => world.Factory.Restore(Mutate(single, body => body["components"] = new JArray("0", 1))));
        Expect<ArgumentOutOfRangeException>(() => world.Factory.Restore(Mutate(single, body => body["components"] = new JArray(0, -1))));
        var badHeader = (JObject)single.DeepClone(); badHeader["chemicalIds"] = "invalid";
        Expect<ArgumentException>(() => world.Factory.Restore(badHeader));
        var oldSchema = (JObject)single.DeepClone(); oldSchema["componentSchemas"][StateKey] = 1;
        Expect<ArgumentException>(() => world.Factory.Restore(oldSchema)); // old-format compatibility is a separate task
        var missing = (JObject)single.DeepClone(); missing["chemicalIds"][0] = "absent::chemical/missing";
        var originalMissing = missing.DeepClone();
        world.Factory.ApplyData(second, single);
        changed = 0;
        Expect<KeyNotFoundException>(() => world.Factory.Restore(missing));
        Expect<KeyNotFoundException>(() => world.Factory.ApplyData(second, missing));
        Check(b.Contents.Volume == 700 && changed == 0 && JToken.DeepEquals(missing, originalMissing),
            "missing chemicals leave both the saved document and existing liquid intact");
        Expect<ArgumentException>(() => world.Factory.Restore(Mutate(single, body => body["components"] = new JArray(0, 1, 0, 2))));
        var context = new ItemDataDocument(single); context.UseChemicals(world.Catalog);
        Expect<ArgumentException>(() => context.UseChemicals(reordered.Catalog));
        Expect<InvalidOperationException>(() => { var unused = world.Factory.Document; });
        var extra = new Labels();
        var writing = new ItemDataDocument();
        writing.UseChemicals(world.Catalog).GetOrAdd(world.Catalog.Get(Id("alpha")));
        writing.Use(extra, "batch").Add("second");
        var headers = new JObject();
        writing.AddHeaders(headers);
        var reading = new ItemDataDocument(headers);
        var tables = new JArray[16];
        Parallel.For(0, tables.Length, i => tables[i] = reading.Use(extra, "unused"));
        Check(tables.All(table => ReferenceEquals(table, tables[0])) && extra.Reads == 1 &&
            tables[0].Values<string>().SequenceEqual(new[] { "batch", "second" }) &&
            ReferenceEquals(reading.UseChemicals(world.Catalog).Resolve(0), world.Catalog.Get(Id("alpha"))),
            "external header coexists with chemistry and binds once across workers");
        Expect<InvalidOperationException>(() => reading.Use(new Labels(), "duplicate"));
        Measure();
        Console.WriteLine($"CHEMICAL DOCUMENT PASS {assertions} assertions: shared identities, reordered catalogs, parallel isolation and numeric format.");
    }
    private sealed class Labels : ItemDocumentSection<JArray, string>
    {
        internal int Reads;
        internal Labels() : base("test::labels") { }
        public override JArray Create(string initial) => new(initial);
        public override JArray Read(string context, JToken token)
        {
            System.Threading.Interlocked.Increment(ref Reads);
            return (JArray)token;
        }
        public override JToken Write(JArray state) => state;
    }
    private static LiquidContainer Liquid(IGameItem item) => (LiquidContainer)item.Components.Get<ILiquidContainer>();
    private static JObject Body(JObject document, int index) => (JObject)document["items"][index]["components"][StateKey];
    private static JObject Mutate(JObject document, Action<JObject> change)
    { var clone = (JObject)document.DeepClone(); change((JObject)clone["components"][StateKey]); return clone; }
    private static void Destroy(IEnumerable<IGameItem> roots) { foreach (var root in roots) root.Destroy(); }
    private sealed class World
    {
        internal readonly ChemicalCatalog Catalog = new ChemicalCatalog();
        internal readonly ItemFactory Factory;
        internal World(params string[] names)
        {
            foreach (var name in names) Catalog.Register(Id(name)); Catalog.CompleteRegistration();
            var scheduler = new ChemicalScheduler(Catalog); scheduler.CompleteRegistration();
            var registry = new ItemRegistry(); Factory = new ItemFactory(registry);
            registry.Register(new ItemDefinition(ItemId, ShapeGrid.SingleCell, builder => builder.Add<ILiquidContainer>(new LiquidContainer(scheduler))));
        }
    }
    private static void Measure()
    {
        const int count = 100, chemicals = 200, perLiquid = 100;
        var world = new World(Enumerable.Range(0, chemicals).Select(i => "chemical_" + i.ToString("D4")).ToArray());
        var roots = new IGameItem[count];
        for (int i = 0; i < count; i++)
        {
            roots[i] = world.Factory.Create(ItemId); var liquid = Liquid(roots[i]);
            for (int c = 0; c < perLiquid; c++) liquid.SetAmount(world.Catalog.GetAt((i * 37 + c) % chemicals), i + c + 1);
        }
        var document = world.Factory.SaveMany(roots); string text = document.ToString(Formatting.None);
        var check = world.Factory.RestoreMany(document);
        Check(JToken.DeepEquals(world.Factory.SaveMany(check), document), "actual method2 factory scale fixture roundtrips"); Destroy(check);
        var times = new List<double>(); var allocations = new List<long>();
        var parseTimes = new List<double>(); var parseAllocations = new List<long>();
        var saveTimes = new List<double>(); var saveAllocations = new List<long>();
        for (int sample = 0; sample < 5; sample++)
        {
            var clock = new Stopwatch(); long before = GC.GetAllocatedBytesForCurrentThread();
            clock.Start(); var loaded = world.Factory.RestoreMany(document); clock.Stop();
            allocations.Add(GC.GetAllocatedBytesForCurrentThread() - before); times.Add(clock.Elapsed.TotalMilliseconds); Destroy(loaded);
            clock = new Stopwatch(); before = GC.GetAllocatedBytesForCurrentThread();
            clock.Start(); var parsed = world.Factory.RestoreMany(JObject.Parse(text)); clock.Stop();
            parseAllocations.Add(GC.GetAllocatedBytesForCurrentThread() - before); parseTimes.Add(clock.Elapsed.TotalMilliseconds); Destroy(parsed);
            clock = new Stopwatch(); before = GC.GetAllocatedBytesForCurrentThread();
            clock.Start(); world.Factory.SaveMany(roots); clock.Stop();
            saveAllocations.Add(GC.GetAllocatedBytesForCurrentThread() - before); saveTimes.Add(clock.Elapsed.TotalMilliseconds);
        }
        double Median(List<double> values) => values.OrderBy(x => x).ElementAt(values.Count / 2);
        Console.WriteLine($"METHOD2 ACTUAL FACTORY C={chemicals}, N={count}, K={perLiquid}, U={((JArray)document["chemicalIds"]).Count}: RestoreMany median={Median(times):F4} ms range={times.Min():F4}..{times.Max():F4}, allocation={allocations.Average():F0} B; text+RestoreMany={Median(parseTimes):F4} ms/{parseAllocations.Average():F0} B; SaveMany={Median(saveTimes):F4} ms/{saveAllocations.Average():F0} B; JSON UTF8={System.Text.Encoding.UTF8.GetByteCount(text)} B. Includes actual construction/OnCreated, 5 samples, no Unity or disk/FPS claim.");
        Destroy(roots);
    }
}
