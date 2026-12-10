using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;

// Core contracts only. No original API, Harmony, Unity, filesystem input, or compatibility oracle.
using var texts = new I18n();
var scope = texts.ForSource("example");
var title = texts.Bind(new ResourceId("example", "item", "bottle"), "title");
scope.Register("en", new Dictionary<string, string> {
    ["item/bottle:title"] = "Bottle", ["item/bottle:desc"] = "A container"
});
scope.Register("zh", new Dictionary<string, string> { ["example::item/bottle:title"] = "瓶子" });
Check(title.Value == "Bottle", "default text");
Check(ReferenceEquals(texts.ForSource("ps"), texts.ForSource("probablystolen")), "reserved source alias");
Check(texts.Bind("ps::item/bottle:title").FullKey == "probablystolen::item/bottle:title", "complete resource binding");

var child = new Node();
var root = new Node(child);
using var mounted = texts.MountRoot(root);
int before = child.Notifications;
Check(texts.SetLocale("zh-cn"), "language selection");
Check(root.Notifications == 2 && child.Notifications == before + 1, "root propagates once to children");
Check(child.SeenLocale == "zh" && title.Value == "瓶子", "new table selected before notification");
Check(texts.Bind(new ResourceId("example", "item", "bottle"), "desc").Value == "A container", "default fallback");
Check(!texts.SetLocale("zh") && root.Notifications == 2, "same language does not notify");

scope.Register("zh", new Dictionary<string, string> { ["item/bottle:title"] = "水瓶" });
Check(title.Value == "水瓶" && root.Notifications == 2, "registration does not publish per entry");
texts.Publish();
Check(root.Notifications == 3 && child.Notifications == 3, "explicit batch publication");
mounted.Dispose();
texts.SetLocale("en");
Check(root.Notifications == 3, "unmounted root does not receive events");

Check(title.Value == "Bottle", "bound text follows the switch back to English");
texts.RemoveSource("example");
Check(title.Value == title.FullKey, "unregister clears existing bindings");
scope.Register("en", new Dictionary<string, string> { ["item/bottle:title"] = "Returned" });
Check(title.Value == "Returned", "binding survives source re-registration");
Console.WriteLine("Core contracts passed");

// Warm the exact measured path; the first read after a catalog revision is not a cache hit.
const int reads = 200_000;
const string expected = "Returned";
for (int i = 0; i < 4; i++) ReadBoundBatch(title, expected, reads);
long beforeRead = GC.GetAllocatedBytesForCurrentThread();
ReadBoundBatch(title, expected, reads);
long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeRead;
Console.WriteLine($"Warm bound reads={reads}, allocatedBytes={allocated}");
Check(allocated == 0, $"bound repeated reads allocate no memory (actual: {allocated} B)");

[MethodImpl(MethodImplOptions.NoInlining)]
static void ReadBoundBatch(TextRef title, string expected, int reads)
{
    for (int i = 0; i < reads; i++)
        if (!ReferenceEquals(title.Value, expected))
            throw new Exception("bound text reference changed without a catalog revision");
}

static void Check(bool condition, string contract) { if (!condition) throw new Exception(contract); }

sealed class Node : ILanguageRoot
{
    private readonly Node[] children;
    public int Notifications;
    public string SeenLocale;
    public Node(params Node[] children) { this.children = children; }
    public void OnLanguageChanged(LanguageChange change)
    {
        Notifications++;
        SeenLocale = change.Locale;
        foreach (var child in children) child.OnLanguageChanged(change);
    }
}
