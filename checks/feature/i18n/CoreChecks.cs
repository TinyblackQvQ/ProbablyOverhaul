using System;
using System.Collections.Generic;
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

for (int i = 0; i < 1000; i++) _ = title.Value;
long allocated = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 200000; i++) if (!ReferenceEquals(title.Value, "Bottle")) throw new Exception("text changed");
allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
Check(allocated == 0, "bound repeated reads allocate no memory");
texts.RemoveSource("example");
Check(title.Value == title.FullKey, "unregister clears existing bindings");
scope.Register("en", new Dictionary<string, string> { ["item/bottle:title"] = "Returned" });
Check(title.Value == "Returned", "binding survives source re-registration");
Console.WriteLine("Core contracts passed; bound reads=200000, allocatedBytes=" + allocated);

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
