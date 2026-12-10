using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;

SaveEnvironmentChecks.Run();

string root = Path.Combine(Path.GetTempPath(), "po-save-library-" + Guid.NewGuid().ToString("N"));
try
{
    int cleanupFailures = 0;
    var saves = new RunSaveLibrary(root, _ => cleanupFailures++);
    var slot = Guid.NewGuid();
    var scenario = new ResourceId("test", "scenario", "save_library");
    const string version = "fixture-version";
    void Save(int day, int credits, string locale = "en", int keep = 3) =>
        saves.Save(slot, new JObject { ["day"] = day, ["credits"] = credits }, day, credits, scenario, version, locale, keep);
    RunSaveSlot Read(Guid id) => saves.ListSlots().Single(s => s.Id == id);

    for (int day = 1; day <= 4; day++) Save(day, day * 100, day < 3 ? "en" : "zh");
    var original = Read(slot);
    Check(original.Revisions.Select(r => r.Day).SequenceEqual(new[] { 4, 3, 2 }) &&
        original.Revisions.All(r => r.Locale == "en" && r.Credits == r.Day * 100),
        "Keep the latest and two previous revisions, including their original locale.");

    const string title = "User save 1";
    saves.Rename(slot, " " + title + " ");
    Check(Read(slot).Name == title, "A user title survives serialization.");
    Guid copy = saves.Duplicate(slot, "Copy");
    Check(Read(copy).Name == "Copy" &&
        Read(copy).Revisions.Select(r => r.Id).SequenceEqual(original.Revisions.Select(r => r.Id)),
        "The copied slot has the original timeline.");
    var previous = saves.Load(slot, original.Revisions[2].Id);
    Check(previous.Value<int>("day") == 2 && previous.Value<int>("credits") == 200 &&
        Read(slot).Latest.Id == original.Latest.Id, "Reading an earlier revision must not change the current one.");
    Save(2, 201, "zh");
    var branch = Read(slot);
    Check(branch.Revisions.Select(r => r.Credits).SequenceEqual(new long[] { 201, 400, 300 }) &&
        branch.Revisions[1].Id == original.Latest.Id, "Saving a replay rotates history without rewriting preceding revisions.");

    string folder = Path.Combine(root, slot.ToString("N"));
    string manifestPath = Path.Combine(folder, "slot.json");
    var committed = Directory.GetFiles(folder, "*.json").ToDictionary(x => x, File.ReadAllBytes);
    using (File.Open(Path.Combine(root, "library.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        ExpectIo(() => saves.Rename(slot, "Busy"));
        ExpectIo(() => saves.Delete(slot));
        Check(Read(slot).Name == title, "Concurrent browse sees the previously committed manifest.");
    }
    CheckUnchanged(folder, committed);

    if (OperatingSystem.IsWindows())
    {
        using (File.Open(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            ExpectIo(() => Save(7, 700, keep: 1));
        CheckUnchanged(folder, committed);
        Check(Read(slot).Latest.Id == branch.Latest.Id, "Publication failure cannot advance the latest revision.");
        string retired = Path.Combine(folder, branch.Latest.Id.ToString("N") + ".json");
        using (File.Open(retired, FileMode.Open, FileAccess.Read, FileShare.Read))
            Save(7, 700, keep: 1);
        Check(Read(slot).Revisions.Count == 1 && Read(slot).Latest.Credits == 700 && cleanupFailures > 0,
            "A locked retired file does not make a committed save fail.");
        Save(8, 800, keep: 1);
        Check(!File.Exists(retired), "The next write collects the unlocked retired file.");
    }
    else Console.WriteLine("SKIP: Windows-only deny-delete sharing and atomic replacement failure fixture.");

    saves.Delete(slot);
    var remaining = saves.ListSlots().Single();
    Check(remaining.Id == copy && remaining.Revisions.Count == 3, "Delete only the original, not its copy.");
    foreach (var revision in remaining.Revisions)
    {
        var snapshot = saves.Load(copy, revision.Id);
        Check(snapshot.Value<int>("day") == revision.Day && snapshot.Value<long>("credits") == revision.Credits,
            $"Copy revision {revision.Id}: content agrees with its manifest.");
    }
    saves.Rename(copy, " ");
    Check(Read(copy).Name == null, "A blank title resets to the scenario name.");
    Console.WriteLine("Save library: rotation, independent copies, byte preservation and competing writers passed.");
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

static void CheckUnchanged(string folder, System.Collections.Generic.Dictionary<string, byte[]> committed)
{
    var current = Directory.GetFiles(folder, "*.json");
    Check(current.Length == committed.Count, "Failed publication must not leave an extra snapshot or delete a committed one.");
    foreach (var path in current)
        Check(committed.TryGetValue(path, out var original) && File.ReadAllBytes(path).SequenceEqual(original),
            $"Failed write changed committed file {Path.GetFileName(path)}.");
}

static void Check(bool valid, string failure)
{
    if (!valid) throw new InvalidOperationException(failure);
}

static void ExpectIo(Action operation)
{
    try { operation(); }
    catch (IOException) { return; }
    throw new InvalidOperationException("Unexpected success while a competing handle held the write lock.");
}
