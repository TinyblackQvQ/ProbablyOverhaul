using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;

namespace ProbablyOverhaul.NewGame;

/// <summary>Snapshot of one enabled mod recorded alongside a saved run revision.</summary>
public sealed class SavedModEntry
{
    public string Id { get; }
    public string Name { get; }
    public string Version { get; }
    public string DisplayName => Name.Length > 0 ? Name : Id;

    public SavedModEntry(string id, string name, string version)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("A mod identifier is required.", nameof(id));
        Id = id.Trim();
        Name = name?.Trim() ?? "";
        Version = version?.Trim() ?? "";
    }
}

/// <summary>Runtime version and enabled non-framework mod set captured when saving or loading a run.
/// A null <see cref="Mods"/> list indicates an older manifest that did not record active mods.</summary>
public sealed class SaveEnvironment
{
    public string GameVersion { get; }
    public string FrameworkVersion { get; }
    public IReadOnlyList<SavedModEntry> Mods { get; }

    public SaveEnvironment(string gameVersion, string frameworkVersion, IReadOnlyList<SavedModEntry> mods)
    {
        GameVersion = gameVersion?.Trim() ?? "";
        FrameworkVersion = frameworkVersion?.Trim() ?? "";
        if (mods == null)
        {
            Mods = null;
            return;
        }
        var unique = new Dictionary<string, SavedModEntry>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < mods.Count; i++)
        {
            var entry = mods[i];
            if (entry != null && !unique.ContainsKey(entry.Id))
                unique.Add(entry.Id, entry);
        }
        var ordered = unique.Values.OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToList();
        Mods = new ReadOnlyCollection<SavedModEntry>(ordered);
    }
}

/// <summary>Ordering of a saved version relative to the currently running environment.</summary>
public enum VersionRelation
{
    Unknown,
    Equal,
    Upgrade,
    Downgrade,
    Different
}

/// <summary>Overall risk tier when opening a saved revision in the active runtime environment.</summary>
public enum SaveCompatibilitySeverity
{
    Compatible,
    Notice,
    Danger
}

/// <summary>Version discrepancy for a mod present in both the saved revision and current environment.</summary>
public sealed class SaveModVersionChange
{
    public string Id { get; }
    public string Name { get; }
    public string SavedVersion { get; }
    public string CurrentVersion { get; }
    public VersionRelation Relation { get; }
    public string DisplayName => Name.Length > 0 ? Name : Id;

    public SaveModVersionChange(string id, string name, string savedVersion, string currentVersion, VersionRelation relation)
    {
        Id = id ?? "";
        Name = name ?? "";
        SavedVersion = savedVersion ?? "";
        CurrentVersion = currentVersion ?? "";
        Relation = relation;
    }
}

/// <summary>Result of comparing a saved revision's environment metadata against the active runtime.</summary>
public sealed class SaveCompatibilityReport
{
    public VersionRelation GameVersion { get; }
    public VersionRelation FrameworkVersion { get; }
    public IReadOnlyList<SavedModEntry> MissingMods { get; }
    public IReadOnlyList<SavedModEntry> AddedMods { get; }
    public IReadOnlyList<SaveModVersionChange> ChangedMods { get; }
    public SaveCompatibilitySeverity Severity { get; }
    public bool RequiresConfirmation => Severity != SaveCompatibilitySeverity.Compatible;

    public SaveCompatibilityReport(
        VersionRelation gameVersion,
        VersionRelation frameworkVersion,
        IReadOnlyList<SavedModEntry> missingMods,
        IReadOnlyList<SavedModEntry> addedMods,
        IReadOnlyList<SaveModVersionChange> changedMods,
        SaveCompatibilitySeverity severity)
    {
        GameVersion = gameVersion;
        FrameworkVersion = frameworkVersion;
        MissingMods = missingMods ?? Array.Empty<SavedModEntry>();
        AddedMods = addedMods ?? Array.Empty<SavedModEntry>();
        ChangedMods = changedMods ?? Array.Empty<SaveModVersionChange>();
        Severity = severity;
    }
}

/// <summary>Compares game versions, SemVer 2.0.0 framework versions, and enabled mod lists across save revisions.</summary>
public static class SaveCompatibility
{
    private static readonly Regex RevPattern = new(
        @"(?<![\d.])(\d+(?:\.\d+)*)\s*[-_ ]*rev\s*(\d+)(?!\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TuplePattern = new(
        @"(?<![\d.])\d+(?:\.\d+){1,3}(?![\d.])",
        RegexOptions.CultureInvariant);

    private static readonly Regex SemVerPattern = new(
        @"^[vV]?(\d+)\.(\d+)(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$",
        RegexOptions.CultureInvariant);

    public static VersionRelation CompareGameVersions(string saved, string current)
    {
        string left = saved?.Trim() ?? "";
        string right = current?.Trim() ?? "";
        if (left.Length == 0 || right.Length == 0) return VersionRelation.Unknown;
        if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase)) return VersionRelation.Equal;

        bool leftRev = TryParseRev(left, out var leftPrefix, out var leftBuild);
        bool rightRev = TryParseRev(right, out var rightPrefix, out var rightBuild);
        if (leftRev && rightRev)
        {
            int prefixCmp = CompareTupleTokens(leftPrefix, rightPrefix);
            int cmp = prefixCmp != 0 ? prefixCmp : CompareNumericToken(leftBuild, rightBuild);
            return ToRelation(cmp);
        }
        if (!leftRev && !rightRev && TryParseTuple(left, out var leftParts) && TryParseTuple(right, out var rightParts))
            return ToRelation(CompareTupleTokens(leftParts, rightParts));
        return VersionRelation.Different;
    }

    public static VersionRelation CompareSemVer(string saved, string current)
    {
        string left = saved?.Trim() ?? "";
        string right = current?.Trim() ?? "";
        if (left.Length == 0 || right.Length == 0) return VersionRelation.Unknown;

        var leftMatch = SemVerPattern.Match(left);
        var rightMatch = SemVerPattern.Match(right);
        if (!leftMatch.Success || !rightMatch.Success)
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
                ? VersionRelation.Equal
                : VersionRelation.Different;

        for (int g = 1; g <= 3; g++)
        {
            string a = leftMatch.Groups[g].Success ? leftMatch.Groups[g].Value : "0";
            string b = rightMatch.Groups[g].Success ? rightMatch.Groups[g].Value : "0";
            int cmp = CompareNumericToken(a, b);
            if (cmp != 0) return ToRelation(cmp);
        }

        string leftPre = leftMatch.Groups[4].Success ? leftMatch.Groups[4].Value : "";
        string rightPre = rightMatch.Groups[4].Success ? rightMatch.Groups[4].Value : "";
        if (leftPre.Length == 0 && rightPre.Length == 0) return VersionRelation.Equal;
        if (leftPre.Length == 0) return VersionRelation.Downgrade;
        if (rightPre.Length == 0) return VersionRelation.Upgrade;

        string[] leftIds = leftPre.Split('.');
        string[] rightIds = rightPre.Split('.');
        int len = Math.Min(leftIds.Length, rightIds.Length);
        for (int i = 0; i < len; i++)
        {
            string a = leftIds[i];
            string b = rightIds[i];
            if (string.Equals(a, b, StringComparison.Ordinal)) continue;
            bool aNum = IsAsciiDigits(a);
            bool bNum = IsAsciiDigits(b);
            int cmp = aNum && bNum
                ? CompareNumericToken(a, b)
                : aNum
                    ? -1
                    : bNum
                        ? 1
                        : string.CompareOrdinal(a, b);
            if (cmp != 0) return ToRelation(cmp);
        }
        return ToRelation(leftIds.Length.CompareTo(rightIds.Length));
    }

    public static SaveCompatibilityReport Compare(SaveEnvironment saved, SaveEnvironment current)
    {
        var game = CompareGameVersions(saved?.GameVersion, current?.GameVersion);
        var framework = CompareSemVer(saved?.FrameworkVersion, current?.FrameworkVersion);
        var missing = new List<SavedModEntry>();
        var added = new List<SavedModEntry>();
        var changed = new List<SaveModVersionChange>();

        if (saved?.Mods != null && current?.Mods != null)
        {
            var currentById = new Dictionary<string, SavedModEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < current.Mods.Count; i++)
                currentById[current.Mods[i].Id] = current.Mods[i];

            var savedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < saved.Mods.Count; i++)
            {
                var prior = saved.Mods[i];
                savedIds.Add(prior.Id);
                if (!currentById.TryGetValue(prior.Id, out var active))
                {
                    missing.Add(prior);
                    continue;
                }
                var relation = CompareSemVer(prior.Version, active.Version);
                if (relation != VersionRelation.Equal &&
                    !string.Equals(prior.Version, active.Version, StringComparison.OrdinalIgnoreCase))
                {
                    string display = active.Name.Length > 0 ? active.Name : prior.Name;
                    changed.Add(new SaveModVersionChange(
                        prior.Id,
                        display,
                        prior.Version,
                        active.Version,
                        relation));
                }
            }
            for (int i = 0; i < current.Mods.Count; i++)
            {
                var active = current.Mods[i];
                if (!savedIds.Contains(active.Id))
                    added.Add(active);
            }
        }

        var severity = game == VersionRelation.Downgrade || framework == VersionRelation.Downgrade
            ? SaveCompatibilitySeverity.Danger
            : IsMismatch(game) || IsMismatch(framework) || missing.Count > 0 || added.Count > 0 || changed.Count > 0
                ? SaveCompatibilitySeverity.Notice
                : SaveCompatibilitySeverity.Compatible;

        return new SaveCompatibilityReport(
            game,
            framework,
            new ReadOnlyCollection<SavedModEntry>(missing),
            new ReadOnlyCollection<SavedModEntry>(added),
            new ReadOnlyCollection<SaveModVersionChange>(changed),
            severity);
    }

    private static bool IsMismatch(VersionRelation relation) =>
        relation != VersionRelation.Equal && relation != VersionRelation.Unknown;

    private static VersionRelation ToRelation(int savedComparedToCurrent) =>
        savedComparedToCurrent < 0 ? VersionRelation.Upgrade :
        savedComparedToCurrent > 0 ? VersionRelation.Downgrade :
        VersionRelation.Equal;

    private static bool TryParseRev(string value, out string[] prefix, out string rev)
    {
        var match = RevPattern.Match(value);
        if (!match.Success)
        {
            prefix = null;
            rev = null;
            return false;
        }
        prefix = match.Groups[1].Value.Split('.');
        rev = match.Groups[2].Value;
        return true;
    }

    private static int CompareTupleTokens(string[] leftParts, string[] rightParts)
    {
        int count = Math.Max(leftParts.Length, rightParts.Length);
        for (int i = 0; i < count; i++)
        {
            string a = i < leftParts.Length ? leftParts[i] : "0";
            string b = i < rightParts.Length ? rightParts[i] : "0";
            int cmp = CompareNumericToken(a, b);
            if (cmp != 0) return cmp;
        }
        return 0;
    }

    private static bool TryParseTuple(string value, out string[] parts)
    {
        var match = TuplePattern.Match(value);
        if (!match.Success)
        {
            parts = null;
            return false;
        }
        parts = match.Value.Split('.');
        return true;
    }

    private static bool IsAsciiDigits(string token)
    {
        if (token.Length == 0) return false;
        for (int i = 0; i < token.Length; i++)
            if (token[i] < '0' || token[i] > '9')
                return false;
        return true;
    }

    private static int CompareNumericToken(string left, string right)
    {
        string a = left.TrimStart('0');
        string b = right.TrimStart('0');
        if (a.Length != b.Length) return a.Length.CompareTo(b.Length);
        return string.CompareOrdinal(a, b);
    }
}
