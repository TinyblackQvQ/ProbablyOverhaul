using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>One mapping for the enabled native manifests in a registration batch.</summary>
internal sealed class VanillaModIds
{
    private readonly Dictionary<string, string> owners = new(StringComparer.Ordinal);
    internal VanillaModIds(IEnumerable<string> rawIds, Action<string> warn)
    {
        var groups = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var raw in rawIds)
        {
            string source = ResourceId.NormalizeSource(raw);
            if (!groups.TryGetValue(source, out var group)) groups.Add(source, group = new(StringComparer.Ordinal));
            group.Add(raw);
        }
        foreach (var entry in groups)
        {
            if (entry.Key == ResourceId.VanillaSource || entry.Value.Count != 1)
            {
                unavailable.Add(entry.Key);
                warn?.Invoke("Cannot import native namespace '" + entry.Key + "' from " + string.Join(", ", entry.Value) + ".");
            }
            else owners.Add(entry.Key, entry.Value.Min);
        }
    }
    private readonly HashSet<string> unavailable = new(StringComparer.Ordinal);
    internal bool Unavailable(string source) => source == ResourceId.VanillaSource || unavailable.Contains(source);
    internal bool TrySource(string manifest, out string source)
    {
        source = ResourceId.NormalizeSource(manifest);
        return owners.TryGetValue(source, out var raw) && raw == manifest;
    }
    internal void ImportTexts(LoadedMod mod, I18n.I18n texts, bool replace = false)
    {
        if (!TrySource(mod.Manifest.ID, out var source)) return;
        var target = texts.ForSource(source);
        foreach (var language in mod.Localization)
            target.Register(language.Key, Entries(language.Value, mod.Manifest.ID), replace);
    }
    private static IEnumerable<KeyValuePair<string, string>> Entries(Dictionary<string, string> table, string manifest)
    {
        foreach (var pair in table)
        {
            if (pair.Value == null || string.IsNullOrEmpty(pair.Key)) continue;
            int separator = pair.Key.IndexOf("::", StringComparison.Ordinal);
            if (separator < 0) yield return pair;
            else if (separator == manifest.Length && pair.Key.StartsWith(manifest, StringComparison.OrdinalIgnoreCase) && pair.Key.Length > separator + 2)
                yield return new KeyValuePair<string, string>(pair.Key.Substring(separator + 2), pair.Value);
        }
    }
    internal bool TryManifest(string source, out string manifest) => owners.TryGetValue(source, out manifest);
}
