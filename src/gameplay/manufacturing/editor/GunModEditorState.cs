using System;
using System.Collections.Generic;
using System.Text;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using UnityEngine;
using GunModGunRule = ProbablyOverhaul.Manufacturing.GunModGunRule;
using GunModPlacement = ProbablyOverhaul.Manufacturing.GunModPlacement;
using GunModPlacementCodec = ProbablyOverhaul.Manufacturing.GunModPlacementCodec;
using GunModPlacementRegistry = ProbablyOverhaul.Manufacturing.GunModPlacementRegistry;
using GunModPlacementSource = ProbablyOverhaul.Manufacturing.GunModPlacementSource;

namespace ProbablyOverhaul.Manufacturing.Editor;

public class GunModEditorGunInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class GunModEditorModInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Slot { get; set; } = "other";
}

public class GunModEditorPairBaseline
{
    public bool FitsByCode { get; set; }
    public GunModPlacement CodePlacement { get; set; } = new();
    public string Note { get; set; } = string.Empty;
}

public class GunModEditorTarget
{
    public string Label { get; set; } = string.Empty;
    public GunModPlacementSource Source { get; set; }
}

public readonly struct GunModStageCell
{
    public int X { get; }
    public int Y { get; }
    /// <summary>0 = gun body, 1 = other installed mod, 2 = selected mod.</summary>
    public int Kind { get; }

    public GunModStageCell(int x, int y, int kind)
    {
        X = x;
        Y = y;
        Kind = kind;
    }
}

public class GunModStageOverlay
{
    public string ModId { get; set; } = string.Empty;
    public Sprite Sprite { get; set; }
    public Vector2 Position { get; set; }
    public int Orientation { get; set; }
    public bool Flip { get; set; }
    public int Layer { get; set; }
}

/// <summary>Headless-testable state, discovery, code-baseline probing, editing, and persistence engine for the gun mod visual editor.</summary>
public class GunModEditorState : IDisposable
{
    private const string VanillaSourceId = "probablystolen";

    public static float AutosaveDelaySeconds { get; } = 0.8f;
    public static float PollIntervalSeconds { get; } = 0.25f;
    public static int MatrixMaxGuns { get; } = 10;
    public static int PreviewGridWidth { get; } = 18;
    public static int PreviewGridHeight { get; } = 8;

    public static IReadOnlyList<string> SlotOrder { get; } = Array.AsReadOnly(new[]
    {
        "stock", "rail", "magazine", "underbarrel", "barrel", "special", "other"
    });

    private static readonly ResourceId GunModCategory = StockItem.Category("gun_mod");

    private readonly IItemRegistry items;
    private readonly IItemFactory factory;
    private readonly EquipmentArtworkCatalog artwork;
    private readonly GunModPlacementRegistry registry;
    private readonly List<GunModEditorGunInfo> guns = new();
    private readonly List<GunModEditorModInfo> mods = new();
    private readonly List<GunModEditorTarget> targets = new();
    private readonly HashSet<string> extraGunIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> extraModIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GunModEditorPairBaseline> baselineCache = new(StringComparer.Ordinal);
    private IGameItem stageGun;
    private bool disposed;

    public GunModPlacementRegistry Registry => registry;
    public IReadOnlyList<GunModEditorGunInfo> Guns => guns;
    public IReadOnlyList<GunModEditorModInfo> Mods => mods;
    public IReadOnlyList<GunModEditorTarget> Targets => targets;
    public IGameItem StageGun => stageGun != null && stageGun.Lifecycle == ItemLifecycle.Alive ? stageGun : null;
    public GunModPlacementSource ActiveTarget { get; set; }
    public string SelectedGun { get; set; }
    public string SelectedMod { get; set; }
    public bool Autosave { get; set; } = true;
    public bool FootprintMode { get; set; }
    public bool ShowOutline { get; set; } = true;
    public float LastEditUnscaledTime { get; private set; }
    public string StatusMessage { get; set; } = string.Empty;

    public GunModEditorState(IItemRegistry items, IItemFactory factory, EquipmentArtworkCatalog artwork, GunModPlacementRegistry registry)
    {
        this.items = items ?? throw new ArgumentNullException(nameof(items));
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.artwork = artwork;
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public static string FormatItemKey(ResourceId id) =>
        string.Equals(id.Source, VanillaSourceId, StringComparison.Ordinal) ? id.Id : id.FullId;

    public static int SlotRank(string slot)
    {
        for (int i = 0; i < SlotOrder.Count; i++)
            if (string.Equals(SlotOrder[i], slot, StringComparison.OrdinalIgnoreCase))
                return i;
        return SlotOrder.Count;
    }

    public static string StateTag(int state, bool fromTable)
    {
        string word = state switch { 2 => "draw", 1 => "fit", _ => "no" };
        if (!fromTable) return $"<color=#8397bb>[{word}]</color>";
        string color = state == 0 ? "#be514c" : "#7a9d4a";
        return $"<color={color}>[{word.ToUpperInvariant()}]</color>";
    }

    public static string OrderLine(IEnumerable<(string ModId, int Layer)> overlays)
    {
        var sorted = new List<(string ModId, int Layer, int Order)>();
        if (overlays != null)
        {
            int seq = 0;
            foreach (var entry in overlays)
                sorted.Add((entry.ModId ?? string.Empty, entry.Layer, seq++));
        }
        sorted.Sort(static (a, b) =>
        {
            int byLayer = a.Layer.CompareTo(b.Layer);
            return byLayer != 0 ? byLayer : a.Order.CompareTo(b.Order);
        });
        var tokens = new List<string>(sorted.Count + 1);
        bool insertedGun = false;
        for (int i = 0; i < sorted.Count; i++)
        {
            if (!insertedGun && sorted[i].Layer >= 0)
            {
                tokens.Add("GUN");
                insertedGun = true;
            }
            tokens.Add(FormattableString.Invariant($"{sorted[i].ModId}({sorted[i].Layer})"));
        }
        if (!insertedGun) tokens.Add("GUN");
        return string.Join(" < ", tokens);
    }

    public static string GuessSprite(string stemOrId, IEnumerable<string> availableKeys, string preferredPrefix = null)
    {
        if (string.IsNullOrWhiteSpace(stemOrId) || availableKeys == null) return null;
        string stem = stemOrId.Trim();
        if (stem.EndsWith("_item", StringComparison.OrdinalIgnoreCase) && stem.Length > 5)
            stem = stem.Substring(0, stem.Length - 5);
        string[] candidates = { stem + "_view", stem + "_mod", stem };
        var keys = availableKeys as IList<string> ?? new List<string>(availableKeys);
        bool hasPrefix = preferredPrefix != null;
        if (hasPrefix)
        {
            string scoped = MatchCandidate(candidates, keys, preferredPrefix, requirePrefix: true);
            if (scoped != null) return scoped;
        }
        return MatchCandidate(candidates, keys, string.Empty, requirePrefix: false);
    }

    public string GuessSpriteForMod(string modId, IEnumerable<string> availableKeys)
    {
        if (string.IsNullOrWhiteSpace(modId) || availableKeys == null) return null;
        string stem = modId;
        string preferredPrefix = null;
        if (TryResolveItemId(modId, out var rid))
        {
            IGameItem probe = null;
            try
            {
                probe = factory.Create(rid);
                ShopSpriteReference art = null;
                if (probe.TryGet<IItemSpriteVariant>(out var variant)) art = variant.Art;
                else probe.TryGet(out art);
                if (art != null && TryDescribeSprite(art.Id, out string atlas, out string spriteMod, out string sprite))
                {
                    stem = sprite;
                    preferredPrefix = !string.IsNullOrEmpty(spriteMod) ? spriteMod
                        : !string.IsNullOrEmpty(atlas) ? atlas
                        : string.Empty;
                }
            }
            catch (Exception) { }
            finally { if (probe != null && probe.Lifecycle == ItemLifecycle.Alive) probe.Destroy(); }
        }
        return GuessSprite(stem, availableKeys, preferredPrefix) ?? (string.Equals(stem, modId, StringComparison.Ordinal) ? null : GuessSprite(modId, availableKeys));
    }

    public bool TryResolveItemId(string rawId, out ResourceId rid)
    {
        rid = default;
        if (string.IsNullOrWhiteSpace(rawId)) return false;
        string trimmed = rawId.Trim();
        if (trimmed.Contains("::"))
        {
            try { rid = ResourceId.Parse(trimmed); }
            catch (ArgumentException) { return false; }
            return items.TryGet(rid, out _);
        }
        var vanilla = StockItem.Item(trimmed);
        if (!items.TryGet(vanilla, out _)) return false;
        rid = vanilla;
        return true;
    }

    public bool TryDescribeSprite(ResourceId spriteId, out string atlas, out string spriteMod, out string sprite)
    {
        if (GunModPlacementCodec.TryParseSpriteResourceId(spriteId, out atlas, out spriteMod, out sprite))
            return true;
        if (registry.Environment != null && registry.Environment.TryDescribeSprite(spriteId, out atlas, out spriteMod, out sprite))
        {
            if (string.Equals(atlas, GunModPlacementCodec.DefaultAtlas, StringComparison.Ordinal))
                atlas = string.Empty;
            return !string.IsNullOrEmpty(sprite);
        }
        atlas = string.Empty;
        spriteMod = string.Empty;
        sprite = string.Empty;
        return false;
    }

    public void AddExtraId(string id, bool isGun)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        string trimmed = id.Trim();
        if (isGun) extraGunIds.Add(trimmed);
        else extraModIds.Add(trimmed);
        Discover();
    }

    public void InvalidateBaselines() => baselineCache.Clear();

    public void Discover()
    {
        guns.Clear();
        mods.Clear();
        targets.Clear();
        baselineCache.Clear();
        var gunMap = new Dictionary<string, GunModEditorGunInfo>(StringComparer.Ordinal);
        var modMap = new Dictionary<string, GunModEditorModInfo>(StringComparer.Ordinal);
        var allDefs = items is ItemRegistry reg ? reg.AllDefinitions
            : items is ItemDefinitions defs ? defs.Definitions
            : Array.Empty<ItemDefinition>();

        foreach (var def in allDefs)
        {
            IGameItem probe = null;
            try
            {
                probe = factory.Create(def.Id);
                string key = FormatItemKey(def.Id);
                bool hasGunModCat = HasCategory(def, GunModCategory);
                if (probe.TryGet<IItemSockets>(out _))
                    gunMap[key] = new GunModEditorGunInfo { Id = key, Name = def.DefaultName ?? key };
                if (hasGunModCat || probe.TryGet<IEquipmentAttachment>(out _))
                {
                    string slot = probe.TryGet<IEquipmentAttachment>(out var att)
                        ? att.Socket.ToString().ToLowerInvariant()
                        : "other";
                    modMap[key] = new GunModEditorModInfo { Id = key, Name = def.DefaultName ?? key, Slot = slot };
                }
            }
            catch (Exception) { }
            finally { if (probe != null && probe.Lifecycle == ItemLifecycle.Alive) probe.Destroy(); }
        }

        var sources = registry.Sources;
        for (int s = 0; s < sources.Count; s++)
        {
            var src = sources[s];
            for (int g = 0; g < src.Guns.Count; g++)
                EnsureGun(gunMap, src.Guns[g].Gun);
            for (int p = 0; p < src.Placements.Count; p++)
            {
                EnsureGun(gunMap, src.Placements[p].Gun);
                EnsureMod(modMap, src.Placements[p].Mod);
            }
        }
        foreach (string id in extraGunIds) EnsureGun(gunMap, id);
        foreach (string id in extraModIds) EnsureMod(modMap, id);

        guns.AddRange(gunMap.Values);
        guns.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
        mods.AddRange(modMap.Values);
        mods.Sort(static (a, b) =>
        {
            int bySlot = SlotRank(a.Slot).CompareTo(SlotRank(b.Slot));
            return bySlot != 0 ? bySlot : string.CompareOrdinal(a.Id, b.Id);
        });

        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var loaded = registry.Environment?.LoadedMods;
        if (loaded != null)
        {
            for (int i = 0; i < loaded.Count; i++)
            {
                var mod = loaded[i];
                if (!mod.IsLocal) continue;
                var editable = registry.EditableSource(mod);
                if (editable != null && seenPaths.Add(editable.FilePath))
                    targets.Add(new GunModEditorTarget { Label = $"{mod.Name} ({GunModPlacementCodec.DefaultFileName})", Source = editable });
            }
        }

        if (ActiveTarget == null || !targets.Exists(t => ReferenceEquals(t.Source, ActiveTarget)))
            ActiveTarget = targets.Count > 0 ? targets[0].Source : null;
        if (string.IsNullOrEmpty(SelectedGun) || !gunMap.ContainsKey(SelectedGun))
            SelectedGun = guns.Count > 0 ? guns[0].Id : null;
        if (string.IsNullOrEmpty(SelectedMod) || !modMap.ContainsKey(SelectedMod))
            SelectedMod = mods.Count > 0 ? mods[0].Id : null;
    }

    public GunModEditorPairBaseline ProbeBaseline(string gunId, string modId)
    {
        if (string.IsNullOrEmpty(gunId) || string.IsNullOrEmpty(modId))
            return new GunModEditorPairBaseline();
        string key = gunId + "|" + modId;
        if (baselineCache.TryGetValue(key, out var cached)) return cached;

        var info = new GunModEditorPairBaseline { CodePlacement = new GunModPlacement { Gun = gunId, Mod = modId, Blocked = true } };
        if (!TryResolveItemId(gunId, out var gunRid) || !TryResolveItemId(modId, out var modRid))
        {
            info.Note = "item missing";
            return baselineCache[key] = info;
        }

        using (registry.EnterBypass())
        {
            IGameItem gun = null;
            IGameItem mod = null;
            try
            {
                gun = factory.Create(gunRid);
                mod = factory.Create(modRid);
                if (!gun.TryGet<IItemSockets>(out var sockets))
                {
                    info.Note = "no sockets";
                    return baselineCache[key] = info;
                }
                var baseBody = gun.TryGet<EquipmentSockets>(out var eqSockets) ? eqSockets.BodyShape : gun.Shape.Grid;
                var layout = EquipmentArtwork.ResolveLayout(gun, null);
                int slotIndex = -1;
                for (int i = 0; i < sockets.Sockets.Count; i++)
                {
                    if (sockets.Sockets[i].TryInstall(mod))
                    {
                        slotIndex = i;
                        info.FitsByCode = true;
                        break;
                    }
                }
                info.CodePlacement.Blocked = !info.FitsByCode;
                if (slotIndex >= 0)
                {
                    if (EquipmentArtwork.TryLocate(artwork, null, null, layout, gun, slotIndex, out var art))
                    {
                        if (TryDescribeSprite(art.Sprite, out string atlas, out string spriteMod, out string sprite))
                        {
                            info.CodePlacement.Atlas = atlas;
                            info.CodePlacement.SpriteMod = spriteMod;
                            info.CodePlacement.Sprite = sprite;
                        }
                        info.CodePlacement.X = Mathf.RoundToInt(art.Offset.x);
                        info.CodePlacement.Y = Mathf.RoundToInt(art.Offset.y);
                        info.CodePlacement.Orientation = art.Orientation;
                        info.CodePlacement.Flip = art.Flip;
                        int defaultLayer = layout != null && slotIndex < layout.Count ? layout[slotIndex].LayerOrder : 0;
                        info.CodePlacement.Layer = art.Layer ?? defaultLayer;
                    }
                    var expanded = gun.Shape.Grid;
                    var bodyOff = eqSockets?.BodyCellOffset ?? (0, 0);
                    ExtractAddedBounds(baseBody, expanded, bodyOff, info.CodePlacement);
                }
            }
            catch (Exception ex)
            {
                info.Note = ex.Message;
            }
            finally
            {
                if (mod != null && mod.Lifecycle == ItemLifecycle.Alive && !mod.IsHeld()) mod.Destroy();
                if (gun != null && gun.Lifecycle == ItemLifecycle.Alive) gun.Destroy();
            }
        }
        return baselineCache[key] = info;
    }

    public int PairState(string gunId, string modId, out bool fromTable)
    {
        var row = registry.Find(gunId, modId);
        if (row != null)
        {
            fromTable = true;
            return row.Blocked ? 0 : row.HasSprite ? 2 : 1;
        }
        if (registry.IsListedOnly(gunId))
        {
            fromTable = true;
            return 0;
        }
        fromTable = false;
        var baseline = ProbeBaseline(gunId, modId);
        return !baseline.FitsByCode ? 0 : baseline.CodePlacement.HasSprite ? 2 : 1;
    }

    public GunModPlacement ShownRow()
    {
        if (string.IsNullOrEmpty(SelectedGun) || string.IsNullOrEmpty(SelectedMod)) return null;
        return TargetRow() ?? registry.Find(SelectedGun, SelectedMod) ?? ProbeBaseline(SelectedGun, SelectedMod).CodePlacement;
    }

    public GunModPlacement TargetRow() => ActiveTarget?.Find(SelectedGun, SelectedMod);
    public bool IsListedOnly(string gunId) => registry.IsListedOnly(gunId);

    public bool Edit(Action<GunModPlacement> change, float unscaledTime = 0f)
    {
        if (change == null || string.IsNullOrEmpty(SelectedGun) || string.IsNullOrEmpty(SelectedMod)) return false;
        if (ActiveTarget == null || !registry.CanSave(ActiveTarget))
        {
            StatusMessage = "<color=#b8855a>No writable local mod target selected.</color>";
            return false;
        }
        var row = ActiveTarget.Find(SelectedGun, SelectedMod);
        if (row == null)
        {
            var effective = registry.Find(SelectedGun, SelectedMod);
            row = effective != null ? effective.Clone() : ProbeBaseline(SelectedGun, SelectedMod).CodePlacement.Clone();
            row.Gun = SelectedGun;
            row.Mod = SelectedMod;
            row.Source = ActiveTarget.Id;
            ActiveTarget.Placements.Add(row);
        }
        change(row);
        Touch(unscaledTime);
        return true;
    }

    public bool SetFits(bool fits, float unscaledTime = 0f) => Edit(row => row.Blocked = !fits, unscaledTime);
    public bool ClearSprite(float unscaledTime = 0f) => Edit(row => row.Sprite = string.Empty, unscaledTime);
    public bool ClearFootprint(float unscaledTime = 0f) => Edit(row => { row.CellsW = 0; row.CellsH = 0; }, unscaledTime);

    public bool RevertRow(float unscaledTime = 0f)
    {
        if (ActiveTarget == null || !registry.CanSave(ActiveTarget) || string.IsNullOrEmpty(SelectedGun) || string.IsNullOrEmpty(SelectedMod))
            return false;
        int removed = ActiveTarget.Placements.RemoveAll(r =>
            string.Equals(r.Gun, SelectedGun, StringComparison.Ordinal) &&
            string.Equals(r.Mod, SelectedMod, StringComparison.Ordinal));
        if (removed == 0) return false;
        StatusMessage = $"Reverted {SelectedGun} / {SelectedMod} from {ActiveTarget.Id}.";
        Touch(unscaledTime);
        return true;
    }

    public bool SetListedOnly(bool listedOnly, float unscaledTime = 0f)
    {
        if (string.IsNullOrEmpty(SelectedGun) || ActiveTarget == null || !registry.CanSave(ActiveTarget)) return false;
        var rule = ActiveTarget.FindGun(SelectedGun);
        if (rule == null)
        {
            rule = new GunModGunRule { Gun = SelectedGun, Source = ActiveTarget.Id };
            ActiveTarget.Guns.Add(rule);
        }
        rule.ListedOnly = listedOnly;
        StatusMessage = $"{SelectedGun} listedOnly set to {(listedOnly ? "ON" : "OFF")}.";
        Touch(unscaledTime);
        return true;
    }

    public bool CaptureFromCode(float unscaledTime = 0f)
    {
        if (string.IsNullOrEmpty(SelectedGun) || string.IsNullOrEmpty(SelectedMod) ||
            ActiveTarget == null || !registry.CanSave(ActiveTarget))
            return false;
        var baseline = ProbeBaseline(SelectedGun, SelectedMod);
        var clone = baseline.CodePlacement.Clone();
        clone.Gun = SelectedGun;
        clone.Mod = SelectedMod;
        clone.Blocked = !baseline.FitsByCode;
        clone.Source = ActiveTarget.Id;
        ActiveTarget.Placements.RemoveAll(r =>
            string.Equals(r.Gun, SelectedGun, StringComparison.Ordinal) &&
            string.Equals(r.Mod, SelectedMod, StringComparison.Ordinal));
        ActiveTarget.Placements.Add(clone);
        StatusMessage = $"Captured baseline row for {SelectedGun} / {SelectedMod}.";
        Touch(unscaledTime);
        return true;
    }

    public bool CopyFromGun(string sourceGunId, float unscaledTime = 0f)
    {
        if (string.IsNullOrEmpty(sourceGunId) || string.IsNullOrEmpty(SelectedGun) || string.IsNullOrEmpty(SelectedMod) ||
            string.Equals(sourceGunId, SelectedGun, StringComparison.Ordinal) ||
            ActiveTarget == null || !registry.CanSave(ActiveTarget))
            return false;
        var srcRow = registry.Find(sourceGunId, SelectedMod);
        if (srcRow == null)
        {
            var baseline = ProbeBaseline(sourceGunId, SelectedMod);
            if (!baseline.FitsByCode) return false;
            srcRow = baseline.CodePlacement;
        }
        bool ok = Edit(dst =>
        {
            dst.Blocked = false;
            dst.Sprite = srcRow.Sprite;
            dst.Atlas = srcRow.Atlas;
            dst.SpriteMod = srcRow.SpriteMod;
            dst.X = srcRow.X;
            dst.Y = srcRow.Y;
            dst.Orientation = srcRow.Orientation;
            dst.Flip = srcRow.Flip;
            dst.Layer = srcRow.Layer;
            dst.CellsW = srcRow.CellsW;
            dst.CellsH = srcRow.CellsH;
            dst.CellsX = srcRow.CellsX;
            dst.CellsY = srcRow.CellsY;
        }, unscaledTime);
        if (ok)
        {
            FitMod(SelectedMod, quiet: true);
            StatusMessage = $"Copied {SelectedMod} placement from {sourceGunId}.";
        }
        return ok;
    }

    public int CaptureAll(float unscaledTime = 0f)
    {
        if (ActiveTarget == null || !registry.CanSave(ActiveTarget)) return 0;
        int added = 0;
        for (int g = 0; g < guns.Count; g++)
        {
            string gunId = guns[g].Id;
            for (int m = 0; m < mods.Count; m++)
            {
                string modId = mods[m].Id;
                if (ActiveTarget.Find(gunId, modId) != null) continue;
                var baseline = ProbeBaseline(gunId, modId);
                var code = baseline.CodePlacement;
                if (baseline.FitsByCode && !code.HasSprite && !code.HasFootprint) continue;
                var row = code.Clone();
                row.Gun = gunId;
                row.Mod = modId;
                row.Blocked = !baseline.FitsByCode;
                row.Source = ActiveTarget.Id;
                ActiveTarget.Placements.Add(row);
                added++;
            }
        }
        if (added > 0) Touch(unscaledTime);
        return added;
    }

    public string ParityReport()
    {
        var sb = new StringBuilder("[GunModEditor] Table against code:");
        int identical = 0, different = 0, codeOnly = 0;
        var fieldDiffs = new List<string>(10);
        for (int g = 0; g < guns.Count; g++)
        {
            string gunId = guns[g].Id;
            for (int m = 0; m < mods.Count; m++)
            {
                string modId = mods[m].Id;
                var row = registry.Find(gunId, modId);
                var baseline = ProbeBaseline(gunId, modId);
                var code = baseline.CodePlacement;
                if (row == null)
                {
                    if (baseline.FitsByCode && (code.HasSprite || code.HasFootprint))
                        codeOnly++;
                    continue;
                }
                fieldDiffs.Clear();
                bool tableFits = !row.Blocked;
                if (tableFits != baseline.FitsByCode) fieldDiffs.Add($"fit {tableFits}!={baseline.FitsByCode}");
                if (tableFits && baseline.FitsByCode)
                {
                    string ts = GunModPlacementCodec.FormatSpriteKey(row);
                    string cs = GunModPlacementCodec.FormatSpriteKey(code);
                    if (!string.Equals(ts, cs, StringComparison.Ordinal)) fieldDiffs.Add($"sprite '{ts}'!='{cs}'");
                    if (row.HasSprite || code.HasSprite)
                    {
                        if (row.X != code.X) fieldDiffs.Add($"x {row.X}!={code.X}");
                        if (row.Y != code.Y) fieldDiffs.Add($"y {row.Y}!={code.Y}");
                        if (row.NormalizedOrientation != code.NormalizedOrientation) fieldDiffs.Add($"rot {row.NormalizedOrientation}!={code.NormalizedOrientation}");
                        if (row.Flip != code.Flip) fieldDiffs.Add($"flip {row.Flip}!={code.Flip}");
                        if (row.Layer != code.Layer) fieldDiffs.Add($"layer {row.Layer}!={code.Layer}");
                    }
                    if (row.HasFootprint || code.HasFootprint)
                    {
                        if (row.CellsW != code.CellsW || row.CellsH != code.CellsH || row.CellsX != code.CellsX || row.CellsY != code.CellsY)
                            fieldDiffs.Add($"cells ({row.CellsX},{row.CellsY},{row.CellsW}x{row.CellsH})!=({code.CellsX},{code.CellsY},{code.CellsW}x{code.CellsH})");
                    }
                }
                if (fieldDiffs.Count == 0) identical++;
                else
                {
                    different++;
                    sb.Append('\n').Append($"  {gunId} / {modId}: ").Append(string.Join(", ", fieldDiffs));
                }
            }
        }
        sb.Append('\n').Append($"Summary: {identical} identical, {different} different, {codeOnly} only the code places.");
        return sb.ToString();
    }

    public List<GunModEditorModInfo> FilteredMods(string slotFilter, string searchText)
    {
        var list = new List<GunModEditorModInfo>();
        string query = (searchText ?? string.Empty).Trim();
        for (int i = 0; i < mods.Count; i++)
        {
            var mod = mods[i];
            if (!string.IsNullOrEmpty(slotFilter) && !string.Equals(mod.Slot, slotFilter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (query.Length > 0 &&
                mod.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                mod.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            list.Add(mod);
        }
        return list;
    }

    public bool SaveSource(GunModPlacementSource source)
    {
        if (source == null) return false;
        bool ok = registry.Save(source);
        StatusMessage = ok
            ? $"<color=#7a9d4a>Saved {source.FilePath}</color>"
            : $"<color=#be514c>Could not save {source.FilePath}</color>";
        return ok;
    }

    public bool SaveTarget() => SaveSource(ActiveTarget);

    public bool SaveIfDirty()
    {
        bool allSaved = true;
        bool sawActive = false;
        for (int i = 0; i < targets.Count; i++)
        {
            var src = targets[i].Source;
            if (ReferenceEquals(src, ActiveTarget)) sawActive = true;
            if (src != null && src.Dirty && !SaveSource(src))
                allSaved = false;
        }
        if (!sawActive && ActiveTarget != null && ActiveTarget.Dirty && !SaveSource(ActiveTarget))
            allSaved = false;
        return allSaved;
    }

    public bool ReloadTarget()
    {
        if (ActiveTarget == null) return false;
        bool ok = registry.Reload(ActiveTarget);
        StatusMessage = ok
            ? $"<color=#7a9d4a>Reloaded {ActiveTarget.FilePath}</color>"
            : $"<color=#be514c>Could not reload {ActiveTarget.FilePath}</color>";
        return ok;
    }

    public bool TickAutosave(float unscaledTime)
    {
        if (!Autosave || ActiveTarget == null || !ActiveTarget.Dirty || unscaledTime - LastEditUnscaledTime <= AutosaveDelaySeconds)
            return false;
        if (!SaveTarget())
        {
            Autosave = false;
            return false;
        }
        return true;
    }

    public string PairLine()
    {
        if (string.IsNullOrEmpty(SelectedGun) || string.IsNullOrEmpty(SelectedMod)) return "No pair selected.";
        int state = PairState(SelectedGun, SelectedMod, out bool fromTable);
        var effective = registry.Find(SelectedGun, SelectedMod);
        var target = TargetRow();
        string source = effective != null
            ? (string.IsNullOrEmpty(effective.Source) ? "vanilla" : effective.Source)
            : fromTable
                ? FindGunRuleSource(SelectedGun)
                : "code";
        string shadow = target != null && effective != null && !ReferenceEquals(target, effective) &&
                        !string.Equals(target.Source, effective.Source, StringComparison.Ordinal)
            ? $" <color=#b8855a>[shadowed by {effective.Source}]</color>"
            : string.Empty;
        return $"{SelectedGun} / {SelectedMod} {StateTag(state, fromTable)} ({source}){shadow}";
    }

    public string StatusLine()
    {
        bool anyDirty = ActiveTarget?.Dirty == true;
        if (!anyDirty)
            for (int i = 0; i < targets.Count; i++)
                if (targets[i].Source?.Dirty == true) { anyDirty = true; break; }
        string dirty = anyDirty ? " <color=#b8855a>[unsaved]</color>" : string.Empty;
        string target = ActiveTarget != null ? ActiveTarget.Id : "read-only";
        return string.IsNullOrEmpty(StatusMessage) ? $"Target: {target}{dirty}" : $"{StatusMessage}{dirty}";
    }

    public void RebuildStageGun()
    {
        CreateBareStageGun();
        if (!string.IsNullOrEmpty(SelectedMod)) FitMod(SelectedMod, quiet: true);
    }

    public void ReleaseStageGun() => DestroyStageGun();

    public bool FitMod(string modId, bool quiet = false)
    {
        var gun = StageGun;
        if (gun == null)
        {
            CreateBareStageGun();
            gun = StageGun;
        }
        if (gun == null || string.IsNullOrEmpty(modId) || !gun.TryGet<IItemSockets>(out var sockets)) return false;
        for (int i = 0; i < sockets.Sockets.Count; i++)
            if (sockets.Sockets[i].Installed is { } existing &&
                string.Equals(FormatItemKey(existing.Definition.Id), modId, StringComparison.Ordinal))
                return true;
        if (!TryResolveItemId(modId, out var modRid)) return false;
        var mod = factory.Create(modRid);
        var displaced = new List<(IItemSocket Slot, IGameItem Item)>();
        bool installed = false;
        try
        {
            if (TryInstallInAnySlot(sockets, mod))
            {
                installed = true;
                return true;
            }
            if (mod.TryGet<IEquipmentAttachment>(out var incoming))
            {
                var incomingType = EquipmentSocketTypes.Resolve(incoming);
                for (int i = 0; i < sockets.Sockets.Count; i++)
                {
                    var slot = sockets.Sockets[i];
                    var curItem = slot.Installed;
                    if (curItem != null && curItem.TryGet<IEquipmentAttachment>(out var cur) &&
                        EquipmentSocketTypes.Resolve(cur).Equals(incomingType) &&
                        slot.TryRemove(out var removed))
                        displaced.Add((slot, removed));
                }
                if (TryInstallInAnySlot(sockets, mod))
                {
                    installed = true;
                    return true;
                }
            }
            if (!quiet)
                StatusMessage = "<color=#b8855a>That mod does not go on this gun. Press Fits to make it fit.</color>";
            return false;
        }
        finally
        {
            if (installed)
            {
                for (int i = 0; i < displaced.Count; i++)
                    if (displaced[i].Item.Lifecycle == ItemLifecycle.Alive && !displaced[i].Item.IsHeld())
                        displaced[i].Item.Destroy();
            }
            else
            {
                for (int i = 0; i < displaced.Count; i++)
                {
                    var (slot, item) = displaced[i];
                    if (item.Lifecycle == ItemLifecycle.Alive && !slot.TryInstall(item) && !item.IsHeld())
                        item.Destroy();
                }
            }
            if (mod.Lifecycle == ItemLifecycle.Alive && !mod.IsHeld()) mod.Destroy();
        }
    }

    public void UnfitMod(string modId)
    {
        var gun = StageGun;
        if (gun == null || string.IsNullOrEmpty(modId) || !gun.TryGet<IItemSockets>(out var sockets)) return;
        for (int i = 0; i < sockets.Sockets.Count; i++)
            if (sockets.Sockets[i].Installed is { } part &&
                string.Equals(FormatItemKey(part.Definition.Id), modId, StringComparison.Ordinal) &&
                sockets.Sockets[i].TryRemove(out var removed))
                removed.Destroy();
    }

    public void StripGun()
    {
        var gun = StageGun;
        if (gun == null || !gun.TryGet<IItemSockets>(out var sockets)) return;
        for (int i = 0; i < sockets.Sockets.Count; i++)
            if (sockets.Sockets[i].Installed != null && sockets.Sockets[i].TryRemove(out var removed))
                removed.Destroy();
    }

    public string Signature()
    {
        var gun = StageGun;
        if (gun == null) return "none";
        var sb = new StringBuilder(FormatItemKey(gun.Definition.Id));
        if (gun.TryGet<IItemSockets>(out var sockets))
            for (int i = 0; i < sockets.Sockets.Count; i++)
                if (sockets.Sockets[i].Installed is { } part)
                    sb.Append('|').Append(FormatItemKey(part.Definition.Id));
        return sb.ToString();
    }

    public void CollectStageData(out ShapeGrid bodyShape, List<GunModStageCell> cells, List<GunModStageOverlay> overlays)
    {
        cells.Clear();
        overlays.Clear();
        var gun = StageGun;
        if (gun == null) { bodyShape = null; return; }
        string gunKey = FormatItemKey(gun.Definition.Id);
        bodyShape = gun.TryGet<EquipmentSockets>(out var eqSockets) ? eqSockets.BodyShape : gun.Shape.Grid;
        for (int y = 0; y < bodyShape.Height; y++)
            for (int x = 0; x < bodyShape.Width; x++)
                if (bodyShape.Contains(x, y))
                    cells.Add(new GunModStageCell(x, y, 0));
        if (!gun.TryGet<IItemSockets>(out var sockets)) return;
        for (int i = 0; i < sockets.Sockets.Count; i++)
        {
            var part = sockets.Sockets[i].Installed;
            if (part == null) continue;
            string modId = FormatItemKey(part.Definition.Id);
            bool selected = string.Equals(modId, SelectedMod, StringComparison.Ordinal);
            var row = registry.Find(gunKey, modId);
            if (row == null)
            {
                var baseline = ProbeBaseline(gunKey, modId);
                if (baseline.FitsByCode) row = baseline.CodePlacement;
            }
            if (row != null && row.HasSprite)
            {
                overlays.Add(new GunModStageOverlay
                {
                    ModId = modId,
                    Sprite = registry.Environment?.FindSprite(row.EffectiveAtlas, row.SpriteMod, row.Sprite),
                    Position = new Vector2(row.X, row.Y),
                    Orientation = row.NormalizedOrientation,
                    Flip = row.Flip,
                    Layer = row.Layer
                });
            }
            if (row != null && row.HasFootprint)
            {
                for (int dy = 0; dy < row.CellsH; dy++)
                    for (int dx = 0; dx < row.CellsW; dx++)
                        cells.Add(new GunModStageCell(row.CellsX + dx, row.CellsY + dy, selected ? 2 : 1));
            }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        DestroyStageGun();
        baselineCache.Clear();
    }

    private void CreateBareStageGun()
    {
        DestroyStageGun();
        if (!TryResolveItemId(SelectedGun, out var rid)) return;
        stageGun = factory.Create(rid);
    }

    private void DestroyStageGun()
    {
        if (stageGun != null && stageGun.Lifecycle == ItemLifecycle.Alive) stageGun.Destroy();
        stageGun = null;
    }

    private void Touch(float unscaledTime)
    {
        ActiveTarget.Dirty = true;
        LastEditUnscaledTime = unscaledTime;
        registry.NotifyChanged();
    }

    private string FindGunRuleSource(string gunId)
    {
        var sources = registry.Sources;
        for (int i = sources.Count - 1; i >= 0; i--)
        {
            var rule = sources[i].FindGun(gunId);
            if (rule != null) return string.IsNullOrEmpty(sources[i].Id) ? "vanilla" : sources[i].Id;
        }
        return "vanilla";
    }

    private static string MatchCandidate(string[] candidates, IList<string> keys, string prefix, bool requirePrefix)
    {
        for (int c = 0; c < candidates.Length; c++)
        {
            string wanted = candidates[c];
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                if (string.IsNullOrEmpty(key)) continue;
                int colon = key.LastIndexOf(':');
                string keyPrefix = colon >= 0 ? key.Substring(0, colon) : string.Empty;
                string spriteName = colon >= 0 ? key.Substring(colon + 1) : key;
                if (requirePrefix && !string.Equals(keyPrefix, prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(spriteName, wanted, StringComparison.OrdinalIgnoreCase))
                    return key;
            }
        }
        return null;
    }

    private static bool TryInstallInAnySlot(IItemSockets sockets, IGameItem mod)
    {
        for (int i = 0; i < sockets.Sockets.Count; i++)
            if (sockets.Sockets[i].TryInstall(mod)) return true;
        return false;
    }

    private static void ExtractAddedBounds(ShapeGrid baseBody, ShapeGrid expanded, (int X, int Y) offset, GunModPlacement target)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        for (int y = 0; y < expanded.Height; y++)
            for (int x = 0; x < expanded.Width; x++)
            {
                if (!expanded.Contains(x, y)) continue;
                int bx = x - offset.X, by = y - offset.Y;
                if (bx >= 0 && by >= 0 && bx < baseBody.Width && by < baseBody.Height && baseBody.Contains(bx, by)) continue;
                if (bx < minX) minX = bx;
                if (by < minY) minY = by;
                if (bx > maxX) maxX = bx;
                if (by > maxY) maxY = by;
            }
        if (minX <= maxX)
        {
            target.CellsX = minX;
            target.CellsY = minY;
            target.CellsW = maxX - minX + 1;
            target.CellsH = maxY - minY + 1;
        }
    }

    private static void EnsureGun(Dictionary<string, GunModEditorGunInfo> map, string id)
    {
        if (!string.IsNullOrEmpty(id) && !map.ContainsKey(id))
            map[id] = new GunModEditorGunInfo { Id = id, Name = id };
    }

    private static void EnsureMod(Dictionary<string, GunModEditorModInfo> map, string id)
    {
        if (!string.IsNullOrEmpty(id) && !map.ContainsKey(id))
            map[id] = new GunModEditorModInfo { Id = id, Name = id, Slot = "other" };
    }

    private static bool HasCategory(ItemDefinition def, ResourceId categoryId)
    {
        var list = def.Categories;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Id.Equals(categoryId)) return true;
        return false;
    }
}
