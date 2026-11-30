using System;
using System.Collections.Generic;
using System.IO;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Adapters.Vanilla;

// Explicit REV13 bindings are read once. Ordinary item and category names follow the native naming rules below.
internal static class NativeItemTextFields
{
    private sealed class Binding
    {
        internal readonly string Table, Key, Target, ArgumentTable, ArgumentKey;
        internal readonly object[] Arguments = Array.Empty<object>();

        internal Binding(string line)
        {
            var columns = line.Split('\t');
            if (columns.Length < 2 || columns.Length > 3) throw new InvalidDataException("Invalid localization mapping: " + line);
            (Table, Key) = NativeField(columns[0]);
            var (resource, field) = ParseField(columns[1]);
            Target = resource.LocalId + ":" + field;
            if (columns.Length == 2) return;

            string format = columns[2];
            if (format.StartsWith("[", StringComparison.Ordinal))
            {
                var values = Newtonsoft.Json.JsonConvert.DeserializeObject<int[]>(format);
                Arguments = Array.ConvertAll(values, value => (object)value);
            }
            else (ArgumentTable, ArgumentKey) = NativeField(format);
        }

        private static (string, string) NativeField(string fullKey)
        {
            var (resource, field) = ParseField(fullKey);
            if (resource.Kind != "localization") throw new InvalidDataException("Expected a Unity string table: " + fullKey);
            return (resource.Id, field);
        }

        private static (ResourceId, string) ParseField(string fullKey)
        {
            int split = fullKey.LastIndexOf(':');
            if (split <= fullKey.IndexOf("::", StringComparison.Ordinal) + 1) throw new InvalidDataException("Expected a text field: " + fullKey);
            var resource = ResourceId.Parse(fullKey.Substring(0, split));
            if (resource.Source != ResourceId.VanillaSource) throw new InvalidDataException("Unexpected source: " + fullKey);
            string field = fullKey.Substring(split + 1);
            ResourceId.ValidatePart(field, nameof(field), false);
            return (resource, field);
        }
    }

    private static readonly Dictionary<(string, string), string> inputKeys = new();
    private static readonly HashSet<string> assignedFields = new(StringComparer.Ordinal);
    private static readonly List<Binding> Fields = new();

    static NativeItemTextFields()
    {
        string directory = Path.GetDirectoryName(typeof(NativeItemTextFields).Assembly.Location);
        using var reader = File.OpenText(Path.Combine(directory, "assets", "i18n", "vanilla-map.tsv"));
        if (reader.ReadLine() != "nativeRID\tresourceRID\tformatArguments") throw new InvalidDataException("Invalid localization map header.");
        while (reader.ReadLine() is string line)
        {
            var field = new Binding(line);
            Fields.Add(field);
            bool template = field.ArgumentKey != null || field.Arguments.Length > 0;
            inputKeys.TryAdd((field.Table, field.Key), template ? RawKey(field.Table, field.Key) : field.Target);
            assignedFields.Add(field.Target);
        }
    }

    private static string RawKey(string table, string key) => "localization/" + table + ":" + key;

    internal static string CategoryId(string nativeTag)
    {
        var key = nativeTag.ToLowerInvariant();
        return key == "backpack_tag" ? "backpack" : key;
    }

    internal static string CanonicalKey(string table, string key, Func<string, bool> hasItem)
    {
        if (inputKeys.TryGetValue((table, key), out var mapped)) return mapped;
        if (table == "RepPerkTable" && key.StartsWith("rep_perk_", StringComparison.Ordinal))
        {
            int split = key.LastIndexOf('_');
            if (split > 9)
            {
                string field = key.Substring(split + 1);
                if (field is "name" or "desc" or "flavor")
                    return "faction_rank/" + key.Substring(9, split - 9).ToLowerInvariant() + ":" + (field == "desc" ? "description" : field);
            }
        }
        if (table == "Mechanic" && key.StartsWith("plant_trait_",StringComparison.Ordinal) && key.EndsWith("_name",StringComparison.Ordinal) && key.Length > 17)
            return "plant_gene/" + key.Substring(12,key.Length-17) + ":name";
        if (table == "Mechanic" && key.StartsWith("plant_trait_",StringComparison.Ordinal) && key.EndsWith("_desc",StringComparison.Ordinal) && key.Length > 17)
            return "plant_gene/" + key.Substring(12,key.Length-17) + ":description";
        if (table == "Mechanic" && key.StartsWith("type_", StringComparison.Ordinal) && key.Length > 5)
        {
            string type = key.Substring(5);
            return "category/" + CategoryId(type) + ":name";
        }
        if (table == "Item" && key.StartsWith("item_", StringComparison.Ordinal))
        {
            int split = key.LastIndexOf('_');
            if (split > 5)
            {
                string field = key.Substring(split + 1);
                string id = key.Substring(5, split - 5);
                if ((field == "name" || field == "desc" || field == "flavor") && hasItem(id))
                {
                    string target = "item/" + id + ":" + (field == "desc" ? "description" : field);
                    if (!assignedFields.Contains(target)) return target;
                }
            }
        }
        return RawKey(table, key);
    }

    internal static IEnumerable<KeyValuePair<string, string>> Project(Func<string, string, object[], string> read)
    {
        foreach (var field in Fields)
        {
            var arguments = field.Arguments;
            if (field.ArgumentKey != null)
            {
                string type = read(field.ArgumentTable, field.ArgumentKey, Array.Empty<object>());
                if (type == null) continue;
                arguments = new object[] { type };
            }
            string value = read(field.Table, field.Key, arguments);
            if (value != null) yield return new(field.Target, value);
        }
    }
}
