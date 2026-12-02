using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Resolves installed packages for sources declared in the PO registration batch.</summary>
internal static class VanillaModIds
{
    internal static void BindInstalled(IEnumerable<string> manifests, IEnumerable<string> sources,
        Dictionary<string, string> owners, Action<string> warn)
    {
        var requested = new HashSet<string>(sources, StringComparer.OrdinalIgnoreCase);
        requested.ExceptWith(owners.Keys);
        var groups = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var manifest in manifests)
        {
            if (!requested.Contains(manifest)) continue;
            string source = ResourceId.NormalizeSource(manifest);
            if (source == ResourceId.VanillaSource) continue;
            if (!groups.TryGetValue(source, out var group)) groups.Add(source, group = new(StringComparer.Ordinal));
            group.Add(manifest);
        }
        foreach (var entry in groups)
        {
            if (entry.Value.Count == 1) owners.Add(entry.Key, entry.Value.Min);
            else warn?.Invoke("Multiple installed packages match PO source '" + entry.Key + "': " + string.Join(", ", entry.Value) + ".");
        }
    }

    internal static void ImportTexts(LoadedMod mod, string source, I18n.I18n texts)
    {
        var target = texts.ForSource(source);
        foreach (var language in mod.Localization)
            target.Register(language.Key, Entries(language.Value, mod.Manifest.ID));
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
}
