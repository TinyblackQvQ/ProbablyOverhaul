using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Resources;
using FileDirectory = System.IO.Directory;

namespace ProbablyOverhaul.NewGame;

/// <summary>A PO run slot. Revisions are ordered newest first, including the current save.</summary>
public class RunSaveSlot
{
    public Guid Id { get; }
    public string Name { get; }
    public IReadOnlyList<RunSaveRevision> Revisions { get; }
    public RunSaveRevision Latest => Revisions[0];
    internal RunSaveSlot(Guid id, string name, List<RunSaveRevision> revisions)
    { Id = id; Name = name; Revisions = revisions.AsReadOnly(); }
}

public class RunSaveRevision
{
    public Guid Id { get; }
    public DateTimeOffset SavedAt { get; }
    public int Day { get; }
    public long Credits { get; }
    public ResourceId Scenario { get; }
    public string Version { get; }
    public string Locale { get; }
    public string FrameworkVersion { get; }
    public IReadOnlyList<SavedModEntry> Mods { get; }
    public SaveEnvironment Environment { get; }
    internal RunSaveRevision(Guid id, DateTimeOffset savedAt, int day, long credits, ResourceId scenario, string version, string locale,
        string frameworkVersion = null, IReadOnlyList<SavedModEntry> mods = null)
    {
        Id = id; SavedAt = savedAt; Day = day; Credits = credits; Scenario = scenario; Version = version; Locale = locale;
        Environment = new SaveEnvironment(version, frameworkVersion, mods);
        FrameworkVersion = Environment.FrameworkVersion;
        Mods = Environment.Mods;
    }

    internal JObject Metadata()
    {
        var meta = new JObject
        {
            ["id"] = Id, ["utc"] = SavedAt.UtcDateTime.Ticks, ["day"] = Day,
            ["credits"] = Credits, ["scenario"] = Scenario.FullId, ["version"] = Version, ["locale"] = Locale
        };
        if (FrameworkVersion.Length > 0) meta["poVersion"] = FrameworkVersion;
        if (Mods != null)
            meta["mods"] = new JArray(Mods.Select(m => new JObject { ["id"] = m.Id, ["name"] = m.Name, ["version"] = m.Version }));
        return meta;
    }

    internal static RunSaveRevision Read(JObject o)
    {
        List<SavedModEntry> mods = null;
        if (o["mods"] is JArray array)
        {
            mods = new List<SavedModEntry>(array.Count);
            foreach (var token in array)
            {
                if (token is not JObject item) continue;
                string id = (string)item["id"];
                if (string.IsNullOrWhiteSpace(id)) continue;
                mods.Add(new SavedModEntry(id, (string)item["name"], (string)item["version"]));
            }
        }
        return new(Guid.Parse((string)o["id"]),
            new DateTimeOffset((long)o["utc"], TimeSpan.Zero), (int)o["day"], (long)o["credits"],
            ResourceId.Parse((string)o["scenario"]), (string)o["version"], (string)o["locale"],
            (string)o["poVersion"], mods);
    }
}

/// <summary>Stores immutable snapshots and atomically publishes a small manifest per slot.
/// Browsing reads only those manifests. The caller selects the save directory and history limit.</summary>
public class RunSaveLibrary
{
    private readonly string root;
    private readonly Action<Exception> reportCleanupError;
    public RunSaveLibrary(string directory, Action<Exception> reportCleanupError = null)
    {
        root = Path.GetFullPath(directory);
        this.reportCleanupError = reportCleanupError;
    }
    private string Folder(Guid slot) => Path.Combine(root, slot.ToString("N"));
    private static string Snapshot(string folder, Guid id) => Path.Combine(folder, id.ToString("N") + ".json");
    private static string Manifest(string folder) => Path.Combine(folder, "slot.json");
    // A folder may be renamed when deleting or publishing a new slot. Coordinate on its stable parent.
    private FileStream EnterLibrary()
    {
        FileDirectory.CreateDirectory(root);
        return new FileStream(Path.Combine(root, "library.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    private static JObject ReadJson(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(file, Encoding.UTF8);
        using var json = new JsonTextReader(reader) { DateParseHandling = DateParseHandling.None };
        var value = JObject.Load(json);
        if (json.Read()) throw new InvalidDataException("Unexpected trailing data in " + path);
        return value;
    }
    private static RunSaveSlot ReadSlot(Guid id, string folder)
    {
        var doc = ReadJson(Manifest(folder));
        if (doc["revisions"] is not JArray entries || entries.Count == 0) throw new InvalidDataException("Empty slot " + id);
        var list = entries.Cast<JObject>().Select(RunSaveRevision.Read).ToList();
        return new RunSaveSlot(id, (string)doc["name"], list);
    }
    public IReadOnlyList<RunSaveSlot> ListSlots(Action<Exception> damaged = null)
    {
        var slots = new List<RunSaveSlot>();
        if (FileDirectory.Exists(root))
            foreach (string folder in FileDirectory.EnumerateDirectories(root))
            {
                if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out var id) || !File.Exists(Manifest(folder))) continue;
                try { slots.Add(ReadSlot(id, folder)); }
                catch (FileNotFoundException) { } // Removed between directory enumeration and opening the manifest.
                catch (DirectoryNotFoundException) { }
                catch (Exception error) when (damaged != null) { damaged(error); }
            }
        slots.Sort((a,b) => b.Latest.SavedAt.CompareTo(a.Latest.SavedAt));
        return slots.AsReadOnly();
    }
    private static void WriteJson(string path, JObject value)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(file, new UTF8Encoding(false), 16384, leaveOpen: true);
        using var json = new JsonTextWriter(writer);
        value.WriteTo(json);
        json.Flush();
        file.Flush(true);
    }
    private void Publish(string folder, string name, IEnumerable<RunSaveRevision> revisions)
    {
        string destination = Manifest(folder);
        string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            WriteJson(temp, new JObject { ["name"] = name, ["revisions"] = new JArray(revisions.Select(r => r.Metadata())) });
            if (File.Exists(destination)) File.Replace(temp, destination, null);
            else File.Move(temp, destination);
        }
        catch { Clean(() => File.Delete(temp)); throw; }
    }
    // The commit is already durable by the time we discard an earlier revision. A locked retired
    // file can be collected on the next write without asking the player to save the same run twice.
    private void Clean(Action action)
    {
        try { action(); }
        catch (IOException error) { reportCleanupError?.Invoke(error); }
        catch (UnauthorizedAccessException error) { reportCleanupError?.Invoke(error); }
    }
    private string WorkFolder => Path.Combine(root, ".work");
    private void CollectUnpublished()
    {
        if (!FileDirectory.Exists(WorkFolder)) return;
        foreach (var folder in FileDirectory.EnumerateDirectories(WorkFolder))
            if (Guid.TryParseExact(Path.GetFileName(folder), "N", out _))
                Clean(() => FileDirectory.Delete(folder, true));
    }
    private void PublishNew(Guid id, Action<string> write)
    {
        string staging = Path.Combine(WorkFolder, Guid.NewGuid().ToString("N"));
        FileDirectory.CreateDirectory(staging);
        try
        {
            write(staging);
            FileDirectory.Move(staging, Folder(id));
        }
        catch { Clean(() => FileDirectory.Delete(staging, true)); throw; }
    }
    public void Save(Guid slot, JObject snapshot, int day, long credits, ResourceId scenario, string version, string locale, int keep) =>
        Save(slot, snapshot, day, credits, scenario, version, locale, keep, null, null);

    public void Save(Guid slot, JObject snapshot, int day, long credits, ResourceId scenario, string version, string locale, int keep,
        string frameworkVersion, IReadOnlyList<SavedModEntry> mods)
    {
        if (slot == Guid.Empty) throw new ArgumentException("A slot identifier is required.", nameof(slot));
        if (keep < 1) throw new ArgumentOutOfRangeException(nameof(keep));
        if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
        string folder = Folder(slot);
        using var guard = EnterLibrary();
        Clean(CollectUnpublished);
        var old = FileDirectory.Exists(folder) ? ReadSlot(slot, folder) : null;
        var entry = new RunSaveRevision(Guid.NewGuid(), DateTimeOffset.UtcNow, day,
            credits, scenario, version, old?.Latest.Locale ?? locale, frameworkVersion, mods);
        if (old == null)
        {
            PublishNew(slot, staging =>
            {
                WriteJson(Snapshot(staging, entry.Id), snapshot);
                Publish(staging, null, new[] { entry });
            });
            return;
        }
        var versions = new List<RunSaveRevision> { entry };
        versions.AddRange(old.Revisions.Take(keep - 1));
        string file = Snapshot(folder, entry.Id);
        try { WriteJson(file, snapshot); Publish(folder, old.Name, versions); }
        catch { Clean(() => File.Delete(file)); throw; }
        Clean(() => CollectUnreferenced(folder, versions));
    }
    private void CollectUnreferenced(string folder, List<RunSaveRevision> live)
    {
        foreach (string file in FileDirectory.EnumerateFiles(folder))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id)) continue;
            string ext = Path.GetExtension(file);
            if (ext == ".tmp" || ext == ".json" && !live.Exists(r => r.Id == id))
                Clean(() => File.Delete(file));
        }
    }
    public JObject Load(Guid slot, Guid revision)
    {
        string folder = Folder(slot);
        using var guard = EnterLibrary();
        if (!ReadSlot(slot, folder).Revisions.Any(r => r.Id == revision)) throw new FileNotFoundException("Unknown save revision.");
        return ReadJson(Snapshot(folder, revision));
    }
    public void Rename(Guid slot, string name)
    {
        string folder = Folder(slot);
        using var guard = EnterLibrary();
        Publish(folder, DisplayName(name), ReadSlot(slot, folder).Revisions);
    }
    private static string DisplayName(string name)
    {
        string trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        if (trimmed.Length <= 40) return trimmed;
        return trimmed.Substring(0, char.IsHighSurrogate(trimmed[39]) ? 39 : 40);
    }
    public Guid Duplicate(Guid slot, string name)
    {
        string source = Folder(slot);
        using var guard = EnterLibrary();
        var original = ReadSlot(slot, source);
        var id = Guid.NewGuid();
        PublishNew(id, destination =>
        {
            foreach (var rev in original.Revisions) File.Copy(Snapshot(source, rev.Id), Snapshot(destination, rev.Id));
            Publish(destination, DisplayName(name), original.Revisions);
        });
        return id;
    }
    public void Delete(Guid slot)
    {
        string folder = Folder(slot);
        using var guard = EnterLibrary();
        if (!File.Exists(Manifest(folder))) throw new FileNotFoundException("Unknown save slot.", Manifest(folder));
        // Rename first so a failed cleanup cannot leave a partially readable slot.
        FileDirectory.CreateDirectory(WorkFolder);
        string retired = Path.Combine(WorkFolder, Guid.NewGuid().ToString("N"));
        FileDirectory.Move(folder, retired);
        Clean(() => FileDirectory.Delete(retired, true));
    }
}
