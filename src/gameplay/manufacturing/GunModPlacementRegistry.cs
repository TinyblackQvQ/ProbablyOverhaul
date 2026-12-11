using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Per-catalog layered registry for vanilla, mod JSON, content-flow, and runtime gun mod placements.</summary>
public class GunModPlacementRegistry
{
    private readonly List<GunModPlacementSource> sources = new();
    private readonly Dictionary<string, Dictionary<string, GunModPlacement>> effective = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GunModGunRule> gunRules = new(StringComparer.Ordinal);
    private readonly HashSet<string> warnedBuildFiles = new(StringComparer.Ordinal);
    private readonly Func<string> embeddedVanillaLoader;
    private readonly Action<string> logWarning;
    private readonly Action<string> logError;
    private IGunModEnvironment environment;
    private bool vanillaLoaded;
    private bool stale = true;
    private int version;

    public bool Bypass { get; set; }
    public int Version { get { EnsureCurrent(); return version; } }
    public IGunModEnvironment Environment => environment;
    public event Action Changed;

    public GunModPlacementRegistry(
        IEnumerable<GunModPlacementContribution> contributions = null,
        IGunModEnvironment environment = null,
        Func<string> vanillaJsonLoader = null,
        Action<string> logWarning = null,
        Action<string> logError = null)
    {
        this.environment = environment;
        embeddedVanillaLoader = vanillaJsonLoader ?? LoadEmbeddedVanillaJson;
        this.logWarning = logWarning;
        this.logError = logError;
        if (contributions != null)
        {
            foreach (var entry in contributions)
            {
                if (entry == null || string.IsNullOrEmpty(entry.SourceId)) continue;
                var code = GetOrCreateCodeSourceRaw(entry.SourceId);
                for (int i = 0; i < entry.Guns.Count; i++)
                {
                    var clone = entry.Guns[i].Clone();
                    clone.Source = entry.SourceId;
                    code.Guns.Add(clone);
                }
                for (int i = 0; i < entry.Placements.Count; i++)
                {
                    var clone = entry.Placements[i].Clone();
                    clone.Source = entry.SourceId;
                    code.Placements.RemoveAll(r => string.Equals(r.Gun, clone.Gun, StringComparison.Ordinal) &&
                                                   string.Equals(r.Mod, clone.Mod, StringComparison.Ordinal));
                    code.Placements.Add(clone);
                }
            }
        }
    }

    public IReadOnlyList<GunModPlacementSource> Sources
    {
        get
        {
            EnsureCurrent();
            return sources;
        }
    }

    public GunModPlacementSource VanillaSource
    {
        get
        {
            EnsureCurrent();
            return sources.Count > 0 && sources[0].IsVanilla ? sources[0] : null;
        }
    }

    /// <summary>Attaches a host environment (loaded mods, Unity vanilla TextAsset, sprite lookup) and refreshes layered tables.</summary>
    public void AttachEnvironment(IGunModEnvironment hostEnvironment, bool loadModFolders = true)
    {
        environment = hostEnvironment;
        sources.RemoveAll(static s => s.IsVanilla || s.IsFileBacked);
        vanillaLoaded = false;
        var loadedMods = loadModFolders ? hostEnvironment?.LoadedMods : null;
        if (loadedMods != null)
        {
            for (int i = 0; i < loadedMods.Count; i++)
                LoadMod(loadedMods[i]);
        }
        NotifyChanged();
    }

    /// <summary>Temporarily bypasses placement-table resolution so callers can probe C# baseline rules safely.</summary>
    public IDisposable EnterBypass() => new BypassScope(this);

    private sealed class BypassScope : IDisposable
    {
        private readonly GunModPlacementRegistry owner;
        private readonly bool previous;
        private bool disposed;
        internal BypassScope(GunModPlacementRegistry owner)
        {
            this.owner = owner;
            previous = owner.Bypass;
            owner.Bypass = true;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            owner.Bypass = previous;
        }
    }

    public GunModPlacement Find(string gunId, string modId)
    {
        if (Bypass || string.IsNullOrEmpty(gunId) || string.IsNullOrEmpty(modId)) return null;
        EnsureCurrent();
        return effective.TryGetValue(gunId, out var byMod) && byMod.TryGetValue(modId, out var row) ? row : null;
    }

    public bool IsListedOnly(string gunId)
    {
        if (Bypass || string.IsNullOrEmpty(gunId)) return false;
        EnsureCurrent();
        return gunRules.TryGetValue(gunId, out var rule) && rule.ListedOnly;
    }

    public GunModFit GetFit(string gunId, string modId)
    {
        var row = Find(gunId, modId);
        if (row != null) return row.Blocked ? GunModFit.No : GunModFit.Yes;
        return IsListedOnly(gunId) ? GunModFit.No : GunModFit.Unknown;
    }

    public void NotifyChanged()
    {
        stale = true;
        version++;
        Changed?.Invoke();
    }

    public void LoadMod(GunModLoadedMod mod)
    {
        if (mod == null || string.IsNullOrEmpty(mod.Id) || string.IsNullOrEmpty(mod.FolderPath)) return;
        int removed = sources.RemoveAll(s => string.Equals(s.Id, mod.Id, StringComparison.Ordinal) && s.IsFileBacked);
        var folders = mod.GunModFolders;
        var candidateFiles = new List<string>();
        if (folders != null)
        {
            for (int f = 0; f < folders.Count; f++)
            {
                string folder = folders[f];
                if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder)) continue;
                AppendFolderFiles(folder, mod.IsReplacedByBuild, candidateFiles);
            }
        }
        else
        {
            string dir = Path.Combine(mod.FolderPath, GunModPlacementCodec.FolderName);
            if (System.IO.Directory.Exists(dir))
                AppendFolderFiles(dir, mod.IsReplacedByBuild, candidateFiles);
        }
        if (candidateFiles.Count == 0)
        {
            if (removed > 0) NotifyChanged();
            return;
        }
        for (int i = 0; i < candidateFiles.Count; i++)
        {
            string file = candidateFiles[i];
            var source = new GunModPlacementSource
            {
                Id = mod.Id,
                FilePath = Path.GetFullPath(file)
            };
            try
            {
                string json = File.ReadAllText(file, Encoding.UTF8);
                GunModPlacementCodec.Parse(json, source, logError, logWarning);
            }
            catch (Exception ex)
            {
                logError?.Invoke($"[GunMods] Cannot read {file}: {ex.Message}");
                continue;
            }
            sources.Add(source);
        }
        if (removed > 0 || candidateFiles.Count > 0) NotifyChanged();
    }

    public GunModPlacement Register(string modId, GunModPlacement row)
    {
        if (string.IsNullOrEmpty(modId) || row == null || string.IsNullOrEmpty(row.Gun) || string.IsNullOrEmpty(row.Mod))
            return null;
        EnsureCurrent();
        var source = GetOrCreateCodeSourceRaw(modId);
        source.Placements.RemoveAll(r => string.Equals(r.Gun, row.Gun, StringComparison.Ordinal) &&
                                         string.Equals(r.Mod, row.Mod, StringComparison.Ordinal));
        row.Source = modId;
        source.Placements.Add(row);
        NotifyChanged();
        return row;
    }

    public void RegisterFit(string modId, string gunId, string modItemId, bool fits)
    {
        if (string.IsNullOrEmpty(modId) || string.IsNullOrEmpty(gunId) || string.IsNullOrEmpty(modItemId)) return;
        EnsureCurrent();
        var source = GetOrCreateCodeSourceRaw(modId);
        var row = source.Find(gunId, modItemId);
        if (row == null)
        {
            var existing = Find(gunId, modItemId);
            row = existing != null ? existing.Clone() : new GunModPlacement { Gun = gunId, Mod = modItemId };
            row.Source = modId;
            source.Placements.Add(row);
        }
        row.Blocked = !fits;
        NotifyChanged();
    }

    public void RegisterListedOnly(string modId, string gunId, bool listedOnly)
    {
        if (string.IsNullOrEmpty(modId) || string.IsNullOrEmpty(gunId)) return;
        EnsureCurrent();
        var source = GetOrCreateCodeSourceRaw(modId);
        var rule = source.FindGun(gunId);
        if (rule == null)
        {
            rule = new GunModGunRule { Gun = gunId, Source = modId };
            source.Guns.Add(rule);
        }
        rule.ListedOnly = listedOnly;
        NotifyChanged();
    }

    public int RemoveRegistered(string modId)
    {
        if (string.IsNullOrEmpty(modId)) return 0;
        int removed = 0;
        for (int i = 0; i < sources.Count; i++)
            if (string.Equals(sources[i].Id, modId, StringComparison.Ordinal) && !sources[i].IsFileBacked)
                removed += sources[i].Placements.Count + sources[i].Guns.Count;
        sources.RemoveAll(s => string.Equals(s.Id, modId, StringComparison.Ordinal) && !s.IsFileBacked);
        if (removed > 0) NotifyChanged();
        return removed;
    }

    public GunModPlacementSource EditableSource(GunModLoadedMod mod)
    {
        if (mod == null || !mod.IsLocal || string.IsNullOrEmpty(mod.Id) || string.IsNullOrEmpty(mod.FolderPath))
            return null;
        EnsureCurrent();
        string fullPath = Path.GetFullPath(Path.Combine(mod.FolderPath, GunModPlacementCodec.FolderName, GunModPlacementCodec.DefaultFileName));
        for (int i = 0; i < sources.Count; i++)
        {
            var s = sources[i];
            if (string.Equals(s.Id, mod.Id, StringComparison.Ordinal) && s.IsFileBacked && PathsEqual(s.FilePath, fullPath))
                return s;
        }
        if (mod.IsReplacedByBuild?.Invoke(fullPath) == true)
        {
            if (warnedBuildFiles.Add(mod.Id))
                logWarning?.Invoke($"[GunMods] {mod.Name}: the build for game {mod.ActiveBuildKey} ships its own GunMods/placements.json, so the Gun Mod Editor cannot edit this mod on this game version. Edit that build's file by hand, or run the editor on a game version that loads the mod's own file.");
            return null;
        }
        var created = new GunModPlacementSource { Id = mod.Id, FilePath = fullPath };
        sources.Add(created);
        stale = true;
        return created;
    }

    /// <summary>Validates that <paramref name="source"/> targets <c>&lt;ModsRootPath&gt;/&lt;modFolder&gt;/GunMods/&lt;file&gt;.json</c> inside a loaded local mod.</summary>
    public bool IsAllowedPath(GunModPlacementSource source, out string fullPath)
    {
        fullPath = null;
        try
        {
            if (source == null || source.IsVanilla || !source.IsFileBacked) return false;
            string modsRoot = environment?.ModsRootPath;
            if (string.IsNullOrEmpty(modsRoot)) return false;
            fullPath = Path.GetFullPath(source.FilePath);
            if (!fullPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return false;
            string rootFull = EnsureTrailingSeparator(Path.GetFullPath(modsRoot));
            if (!fullPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return false;
            string relative = fullPath.Substring(rootFull.Length);
            string[] segments = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length != 3) return false;
            if (!string.Equals(segments[1], GunModPlacementCodec.FolderName, StringComparison.OrdinalIgnoreCase)) return false;
            var loaded = environment.LoadedMods;
            if (loaded == null) return false;
            for (int i = 0; i < loaded.Count; i++)
            {
                var mod = loaded[i];
                if (!string.Equals(mod.Id, source.Id, StringComparison.Ordinal)) continue;
                if (!mod.IsLocal || string.IsNullOrEmpty(mod.FolderPath)) return false;
                string gunModsDir = EnsureTrailingSeparator(Path.GetFullPath(Path.Combine(mod.FolderPath, GunModPlacementCodec.FolderName)));
                return fullPath.StartsWith(gunModsDir, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }
        catch
        {
            fullPath = null;
            return false;
        }
    }

    public bool CanSave(GunModPlacementSource source) => IsAllowedPath(source, out _);

    public bool Save(GunModPlacementSource source)
    {
        if (!IsAllowedPath(source, out string fullPath))
        {
            logError?.Invoke($"[GunMods] Refusing to write '{source?.FilePath}': not the placement file of a local mod.");
            return false;
        }
        try
        {
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
                System.IO.Directory.CreateDirectory(dir);
            File.WriteAllText(fullPath, GunModPlacementCodec.Serialize(source));
            source.Dirty = false;
            return true;
        }
        catch (Exception ex)
        {
            logError?.Invoke($"[GunMods] Cannot write {fullPath}: {ex.Message}");
            return false;
        }
    }

    public bool Reload(GunModPlacementSource source)
    {
        if (source == null || !source.IsFileBacked) return false;
        var parsed = new GunModPlacementSource { Id = source.Id, FilePath = source.FilePath };
        try
        {
            if (!GunModPlacementCodec.Parse(File.ReadAllText(source.FilePath, Encoding.UTF8), parsed, logError, logWarning))
                return false;
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex)
        {
            logError?.Invoke($"[GunMods] Cannot read {source.FilePath}: {ex.Message}");
            return false;
        }
        source.Placements.Clear();
        source.Placements.AddRange(parsed.Placements);
        source.Guns.Clear();
        source.Guns.AddRange(parsed.Guns);
        source.Dirty = false;
        NotifyChanged();
        return true;
    }

    /// <summary>Expands <paramref name="body"/> by the signed rectangle <c>(cellsX, cellsY, cellsW, cellsH)</c> and reports where <paramref name="body"/>'s origin moves.</summary>
    public static ShapeGrid ApplyPlacementFootprint(ShapeGrid body, int cellsW, int cellsH, int cellsX, int cellsY, out (int X, int Y) inputOffset)
    {
        if (body == null) throw new ArgumentNullException(nameof(body));
        if (cellsW <= 0 || cellsH <= 0)
        {
            inputOffset = (0, 0);
            return body;
        }
        int minX = Math.Min(0, cellsX);
        int minY = Math.Min(0, cellsY);
        int maxX = Math.Max(body.Width, checked(cellsX + cellsW));
        int maxY = Math.Max(body.Height, checked(cellsY + cellsH));
        int width = checked(maxX - minX);
        int height = checked(maxY - minY);
        int ox = -minX;
        int oy = -minY;
        var cells = new byte[checked(width * height)];
        for (int y = 0; y < body.Height; y++)
            for (int x = 0; x < body.Width; x++)
                if (body.Contains(x, y))
                    cells[(y + oy) * width + (x + ox)] = 1;
        int rx = cellsX + ox;
        int ry = cellsY + oy;
        for (int dy = 0; dy < cellsH; dy++)
            for (int dx = 0; dx < cellsW; dx++)
                cells[(ry + dy) * width + (rx + dx)] = 1;
        inputOffset = (ox, oy);
        return new ShapeGrid(width, height, cells);
    }

    private GunModPlacementSource GetOrCreateCodeSourceRaw(string modId)
    {
        for (int i = 0; i < sources.Count; i++)
            if (string.Equals(sources[i].Id, modId, StringComparison.Ordinal) && !sources[i].IsFileBacked)
                return sources[i];
        var created = new GunModPlacementSource { Id = modId };
        sources.Add(created);
        return created;
    }

    private void EnsureCurrent()
    {
        if (!vanillaLoaded) LoadVanilla();
        if (stale) Rebuild();
    }

    private void LoadVanilla()
    {
        vanillaLoaded = true;
        var source = new GunModPlacementSource { Id = string.Empty };
        string json = environment?.LoadVanillaJson();
        if (string.IsNullOrEmpty(json)) json = embeddedVanillaLoader?.Invoke();
        if (!string.IsNullOrEmpty(json))
            GunModPlacementCodec.Parse(json, source, logError, logWarning);
        sources.Insert(0, source);
        stale = true;
    }

    private void Rebuild()
    {
        stale = false;
        effective.Clear();
        gunRules.Clear();
        var loaded = environment?.LoadedMods;
        var ordered = sources
            .OrderBy(s => SourceRank(s, loaded))
            .ThenBy(static s => s.IsFileBacked ? 0 : 1)
            .ToList();
        sources.Clear();
        sources.AddRange(ordered);
        for (int s = 0; s < sources.Count; s++)
        {
            var source = sources[s];
            for (int g = 0; g < source.Guns.Count; g++)
            {
                var rule = source.Guns[g];
                gunRules[rule.Gun] = rule;
            }
            for (int p = 0; p < source.Placements.Count; p++)
            {
                var row = source.Placements[p];
                if (!effective.TryGetValue(row.Gun, out var byMod))
                {
                    byMod = new Dictionary<string, GunModPlacement>(StringComparer.Ordinal);
                    effective[row.Gun] = byMod;
                }
                byMod[row.Mod] = row;
            }
        }
    }

    private static int SourceRank(GunModPlacementSource source, IReadOnlyList<GunModLoadedMod> loaded)
    {
        if (source.IsVanilla) return -1;
        if (loaded != null)
            for (int i = 0; i < loaded.Count; i++)
                if (string.Equals(loaded[i].Id, source.Id, StringComparison.Ordinal))
                    return i;
        return int.MaxValue;
    }

    private static string EnsureTrailingSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
            ? path
            : path + Path.DirectorySeparatorChar;

    private static bool PathsEqual(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static void AppendFolderFiles(string dir, Func<string, bool> isReplacedByBuild, List<string> target)
    {
        string[] files = System.IO.Directory.GetFiles(dir, "*.json");
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < files.Length; i++)
        {
            string file = files[i];
            if (isReplacedByBuild?.Invoke(file) == true) continue;
            target.Add(file);
        }
    }

    public static string LoadEmbeddedVanillaJson()
    {
        var assembly = typeof(GunModPlacementRegistry).Assembly;
        using var stream = assembly.GetManifestResourceStream(GunModPlacementCodec.EmbeddedVanillaResourceName);
        if (stream == null) return null;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
