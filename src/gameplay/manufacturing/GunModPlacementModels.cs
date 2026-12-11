using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Result of consulting layered gun mod placement tables for a (gun, mod) pair.</summary>
public enum GunModFit
{
    Unknown,
    Yes,
    No
}

/// <summary>Data-driven placement row overriding compatibility, overlay sprite, layer, transform, and footprint for one (gun, mod) pair.</summary>
public class GunModPlacement
{
    public string Gun { get; set; } = string.Empty;
    public string Mod { get; set; } = string.Empty;
    public string Sprite { get; set; } = string.Empty;
    public string Atlas { get; set; } = string.Empty;
    public string SpriteMod { get; set; } = string.Empty;
    public bool Blocked { get; set; }
    public bool Flip { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Orientation { get; set; }
    public int Layer { get; set; }
    public int CellsW { get; set; }
    public int CellsH { get; set; }
    public int CellsX { get; set; }
    public int CellsY { get; set; }
    public string Source { get; set; } = string.Empty;

    public bool HasSprite => !string.IsNullOrEmpty(Sprite);
    public bool HasFootprint => CellsW > 0 && CellsH > 0;
    public string EffectiveAtlas => string.IsNullOrEmpty(Atlas) ? GunModPlacementCodec.DefaultAtlas : Atlas;
    public int NormalizedOrientation => NormalizeOrientation(Orientation);

    public static int NormalizeOrientation(int orientation) => (orientation % 4 + 4) % 4;

    /// <summary>Top-left-anchored pivot keeping the rotated and optionally mirrored sprite pinned to (X, Y) under CCW rotation.</summary>
    public static Vector2 ComputePivot(int orientation, bool flip)
    {
        float fx = flip ? 1f : 0f;
        return NormalizeOrientation(orientation) switch
        {
            0 => new Vector2(fx, 1f),
            1 => new Vector2(1f - fx, 1f),
            2 => new Vector2(1f - fx, 0f),
            _ => new Vector2(fx, 0f)
        };
    }

    public virtual GunModPlacement Clone() => new()
    {
        Gun = Gun,
        Mod = Mod,
        Sprite = Sprite,
        Atlas = Atlas,
        SpriteMod = SpriteMod,
        Blocked = Blocked,
        Flip = Flip,
        X = X,
        Y = Y,
        Orientation = Orientation,
        Layer = Layer,
        CellsW = CellsW,
        CellsH = CellsH,
        CellsX = CellsX,
        CellsY = CellsY,
        Source = Source
    };

    public ResourceId? ToSpriteResourceId()
    {
        if (!HasSprite) return null;
        if (!string.IsNullOrEmpty(SpriteMod))
            return new ResourceId(ResourceId.VanillaSource, "sprite", "mod_sprite/" + SpriteMod + "/" + Sprite);
        return new ResourceId(ResourceId.VanillaSource, "sprite", "atlas/" + EffectiveAtlas + "/" + Sprite);
    }
}

/// <summary>Per-gun table policy declaring whether unlisted attachments are blocked.</summary>
public class GunModGunRule
{
    public string Gun { get; set; } = string.Empty;
    public bool ListedOnly { get; set; }
    public string Source { get; set; } = string.Empty;

    public virtual GunModGunRule Clone() => new()
    {
        Gun = Gun,
        ListedOnly = ListedOnly,
        Source = Source
    };
}

/// <summary>One layered placement source (vanilla table, mod JSON file, or runtime/code contribution).</summary>
public class GunModPlacementSource
{
    public string Id { get; set; } = string.Empty;
    public string FilePath { get; set; }
    public bool Dirty { get; set; }
    public List<GunModPlacement> Placements { get; } = new();
    public List<GunModGunRule> Guns { get; } = new();

    public bool IsVanilla => string.IsNullOrEmpty(Id);
    public bool IsFileBacked => !string.IsNullOrEmpty(FilePath);

    public GunModPlacement Find(string gunId, string modId)
    {
        for (int i = 0; i < Placements.Count; i++)
        {
            var row = Placements[i];
            if (string.Equals(row.Gun, gunId, StringComparison.Ordinal) &&
                string.Equals(row.Mod, modId, StringComparison.Ordinal))
                return row;
        }
        return null;
    }

    public GunModGunRule FindGun(string gunId)
    {
        for (int i = 0; i < Guns.Count; i++)
        {
            var rule = Guns[i];
            if (string.Equals(rule.Gun, gunId, StringComparison.Ordinal))
                return rule;
        }
        return null;
    }
}

/// <summary>Content-flow definition registered into <see cref="Content.BuiltInFlows.GunModPlacements"/> by mods.</summary>
public class GunModPlacementContribution : IContentDefinition
{
    public ResourceId Id { get; }
    public string SourceId { get; }
    public List<GunModPlacement> Placements { get; } = new();
    public List<GunModGunRule> Guns { get; } = new();

    public GunModPlacementContribution(ResourceId id, string sourceId = null)
    {
        Id = id;
        SourceId = string.IsNullOrEmpty(sourceId) ? id.Source : sourceId;
    }
}

/// <summary>Lightweight descriptor of a loaded external mod for placement ordering and local save validation.</summary>
public class GunModLoadedMod
{
    public string Id { get; }
    public string Name { get; }
    public string FolderPath { get; }
    public bool IsLocal { get; }
    public string ActiveBuildKey { get; }
    public IReadOnlyList<string> GunModFolders { get; }
    public Func<string, bool> IsReplacedByBuild { get; }

    public GunModLoadedMod(string id, string name, string folderPath, bool isLocal,
        string activeBuildKey = null, IReadOnlyList<string> gunModFolders = null, Func<string, bool> isReplacedByBuild = null)
    {
        Id = id ?? string.Empty;
        Name = name ?? string.Empty;
        FolderPath = folderPath;
        IsLocal = isLocal;
        ActiveBuildKey = activeBuildKey ?? string.Empty;
        GunModFolders = gunModFolders;
        IsReplacedByBuild = isReplacedByBuild;
    }
}

/// <summary>Host adapter supplying Unity vanilla placement text, loaded mod metadata, and sprite lookups without coupling gameplay to <c>ModLoader</c>.</summary>
public interface IGunModEnvironment
{
    string ModsRootPath { get; }
    IReadOnlyList<GunModLoadedMod> LoadedMods { get; }
    string LoadVanillaJson();
    Sprite FindSprite(string atlas, string spriteMod, string sprite);
    bool TryDescribeSprite(ResourceId spriteId, out string atlas, out string spriteMod, out string sprite);
    IReadOnlyList<(string Key, Sprite Sprite)> EnumerateSprites();
}

/// <summary>Parser, sprite-key helper, and canonical LF 2-space single-line JSON serializer matching vanilla <c>GunModPlacements</c>.</summary>
public static class GunModPlacementCodec
{
    public static string FormatItemKey(ResourceId id) => id.Source == ResourceId.VanillaSource ? id.Id : id.FullId;

    public static string FolderName { get; } = "GunMods";
    public static string DefaultFileName { get; } = "placements.json";
    public static string DefaultAtlas { get; } = "Items/items_mod";
    public static string VanillaResourcePath { get; } = "Data/gun_mod_placements";
    public static string EmbeddedVanillaResourceName { get; } = "ProbablyOverhaul.Data.gun_mod_placements.json";

    public static bool TryParseSpriteResourceId(ResourceId spriteId, out string atlas, out string spriteMod, out string sprite)
    {
        atlas = string.Empty;
        spriteMod = string.Empty;
        sprite = string.Empty;
        string raw = spriteId.Id;
        if (string.IsNullOrEmpty(raw)) return false;
        const string atlasPrefix = "atlas/";
        if (raw.StartsWith(atlasPrefix, StringComparison.Ordinal))
        {
            string rest = raw.Substring(atlasPrefix.Length);
            int slash = rest.LastIndexOf('/');
            if (slash > 0 && slash < rest.Length - 1)
            {
                string parsedAtlas = rest.Substring(0, slash);
                atlas = string.Equals(parsedAtlas, DefaultAtlas, StringComparison.Ordinal) ? string.Empty : parsedAtlas;
                sprite = rest.Substring(slash + 1);
                return true;
            }
        }
        const string modPrefix = "mod_sprite/";
        if (raw.StartsWith(modPrefix, StringComparison.Ordinal))
        {
            string rest = raw.Substring(modPrefix.Length);
            int slash = rest.IndexOf('/');
            if (slash > 0 && slash < rest.Length - 1)
            {
                spriteMod = rest.Substring(0, slash);
                sprite = rest.Substring(slash + 1);
                return true;
            }
        }
        return false;
    }

    public static void ParseSpriteKey(string key, out string atlas, out string spriteMod, out string sprite)
    {
        atlas = string.Empty;
        spriteMod = string.Empty;
        sprite = (key ?? string.Empty).Trim();
        int colon = sprite.LastIndexOf(':');
        if (colon < 0) return;
        string prefix = sprite.Substring(0, colon).Trim();
        sprite = sprite.Substring(colon + 1).Trim();
        if (prefix.Contains("/"))
            atlas = string.Equals(prefix, DefaultAtlas, StringComparison.Ordinal) ? string.Empty : prefix;
        else
            spriteMod = prefix;
    }

    public static string FormatSpriteKey(GunModPlacement row)
    {
        if (row == null || !row.HasSprite) return string.Empty;
        if (!string.IsNullOrEmpty(row.SpriteMod)) return row.SpriteMod + ":" + row.Sprite;
        if (!string.IsNullOrEmpty(row.Atlas) && !string.Equals(row.Atlas, DefaultAtlas, StringComparison.Ordinal))
            return row.Atlas + ":" + row.Sprite;
        return row.Sprite;
    }

    public static bool Parse(string json, GunModPlacementSource target, Action<string> onError = null, Action<string> onWarning = null)
    {
        if (target == null || string.IsNullOrWhiteSpace(json)) return false;
        JObject root;
        try
        {
            root = JObject.Parse(json);
        }
        catch (Exception ex)
        {
            onError?.Invoke(ex.Message);
            return false;
        }
        if (root["guns"] is JArray guns)
        {
            foreach (var token in guns)
            {
                if (token is not JObject obj) continue;
                string gun = ReadString(obj, "gun");
                if (string.IsNullOrEmpty(gun)) continue;
                target.Guns.Add(new GunModGunRule
                {
                    Gun = gun,
                    ListedOnly = ReadBool(obj, "listedOnly"),
                    Source = target.Id
                });
            }
        }
        if (root["placements"] is JArray rows)
        {
            foreach (var token in rows)
            {
                if (token is not JObject obj) continue;
                string gun = ReadString(obj, "gun");
                string mod = ReadString(obj, "mod");
                if (string.IsNullOrEmpty(gun) || string.IsNullOrEmpty(mod))
                {
                    onWarning?.Invoke("Placement without \"gun\" or \"mod\" skipped.");
                    continue;
                }
                target.Placements.Add(new GunModPlacement
                {
                    Gun = gun,
                    Mod = mod,
                    Sprite = ReadString(obj, "sprite"),
                    Atlas = ReadString(obj, "atlas"),
                    SpriteMod = ReadString(obj, "spriteMod"),
                    Blocked = ReadBool(obj, "blocked"),
                    Flip = ReadBool(obj, "flip"),
                    X = ReadInt(obj, "x"),
                    Y = ReadInt(obj, "y"),
                    Orientation = ReadInt(obj, "orientation"),
                    Layer = ReadInt(obj, "layer"),
                    CellsW = ReadInt(obj, "cellsW"),
                    CellsH = ReadInt(obj, "cellsH"),
                    CellsX = ReadInt(obj, "cellsX"),
                    CellsY = ReadInt(obj, "cellsY"),
                    Source = target.Id
                });
            }
        }
        return true;
    }

    public static string Serialize(GunModPlacementSource source)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        var guns = new List<GunModGunRule>();
        for (int i = 0; i < source.Guns.Count; i++)
            if (source.Guns[i].ListedOnly)
                guns.Add(source.Guns[i]);
        guns.Sort(static (a, b) => string.CompareOrdinal(a.Gun, b.Gun));

        var rows = new List<GunModPlacement>(source.Placements);
        rows.Sort(static (a, b) =>
        {
            int byGun = string.CompareOrdinal(a.Gun, b.Gun);
            return byGun != 0 ? byGun : string.CompareOrdinal(a.Mod, b.Mod);
        });

        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        sb.Append("{\n  \"guns\": [");
        for (int i = 0; i < guns.Count; i++)
        {
            sb.Append(i == 0 ? "\n" : ",\n");
            sb.Append("    { \"gun\": ").Append(Quote(guns[i].Gun)).Append(", \"listedOnly\": true }");
        }
        sb.Append(guns.Count > 0 ? "\n  ],\n" : "],\n");
        sb.Append("  \"placements\": [");
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            sb.Append(i == 0 ? "\n" : ",\n");
            sb.Append("    { \"gun\": ").Append(Quote(row.Gun)).Append(", \"mod\": ").Append(Quote(row.Mod));
            if (row.Blocked) sb.Append(", \"blocked\": true");
            if (row.HasSprite)
            {
                sb.Append(", \"sprite\": ").Append(Quote(row.Sprite));
                if (!string.IsNullOrEmpty(row.Atlas) && !string.Equals(row.Atlas, DefaultAtlas, StringComparison.Ordinal))
                    sb.Append(", \"atlas\": ").Append(Quote(row.Atlas));
                if (!string.IsNullOrEmpty(row.SpriteMod))
                    sb.Append(", \"spriteMod\": ").Append(Quote(row.SpriteMod));
                sb.Append(", \"x\": ").Append(row.X.ToString(inv)).Append(", \"y\": ").Append(row.Y.ToString(inv));
                if (row.Orientation != 0) sb.Append(", \"orientation\": ").Append(row.Orientation.ToString(inv));
                if (row.Flip) sb.Append(", \"flip\": true");
                if (row.Layer != 0) sb.Append(", \"layer\": ").Append(row.Layer.ToString(inv));
            }
            if (row.HasFootprint)
            {
                sb.Append(", \"cellsW\": ").Append(row.CellsW.ToString(inv)).Append(", \"cellsH\": ").Append(row.CellsH.ToString(inv));
                sb.Append(", \"cellsX\": ").Append(row.CellsX.ToString(inv)).Append(", \"cellsY\": ").Append(row.CellsY.ToString(inv));
            }
            sb.Append(" }");
        }
        sb.Append(rows.Count > 0 ? "\n  ]\n}\n" : "]\n}\n");
        return sb.ToString();
    }

    private static string Quote(string value) =>
        "\"" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string ReadString(JObject obj, string key) =>
        obj[key]?.Type == JTokenType.String ? obj[key].Value<string>() : string.Empty;

    private static bool ReadBool(JObject obj, string key) =>
        obj[key]?.Type == JTokenType.Boolean && obj[key].Value<bool>();

    private static int ReadInt(JObject obj, string key)
    {
        try
        {
            var token = obj[key];
            if (token?.Type == JTokenType.Integer)
            {
                long raw = token.Value<long>();
                return raw is >= int.MinValue and <= int.MaxValue ? (int)raw : 0;
            }
            if (token?.Type == JTokenType.Float)
            {
                double raw = Math.Round(token.Value<double>(), MidpointRounding.ToEven);
                return double.IsFinite(raw) && raw is >= int.MinValue and <= int.MaxValue ? (int)raw : 0;
            }
        }
        catch { }
        return 0;
    }
}
