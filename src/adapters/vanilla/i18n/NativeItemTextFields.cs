using System;
using System.Collections.Generic;
using System.IO;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Adapters.Vanilla;

// Explicit REV13 bindings are read once. Ordinary item and category names follow the native naming rules below.
internal sealed class NativeItemTextFields
{
    internal static string OpeningTable(string kind,string key) => key == "contents" || kind == "tooltip" ? null : kind switch
    {
        "module_affix" or "label" or "machine" => "Mechanic",
        "difficulty" or "difficulty_section" or "difficulty_setting" => "MainMenu",
        "item" => "Item", "mentor_note" => "UI", _ => "NewGame"
    };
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

    private readonly HashSet<string> assignedFields = new(StringComparer.Ordinal);
    private readonly HashSet<string> explicitItemFields = new(StringComparer.Ordinal);
    private readonly List<Binding> fields = new();

    private readonly CategoryRegistry categories;

    internal NativeItemTextFields(AssetCatalog assets, CategoryRegistry categories)
    {
        this.categories = categories;
        using var reader = new StreamReader(assets.OpenRead(GameDataFiles.NativeTextMap));
        if (reader.ReadLine() != "nativeRID\tresourceRID\tformatArguments") throw new InvalidDataException("Invalid localization map header.");
        while (reader.ReadLine() is string line)
        {
            var field = new Binding(line);
            fields.Add(field);
            if (!assignedFields.Add(field.Target)) throw new InvalidDataException("Duplicate localization target: " + field.Target);
            if (field.Table == "Item" && field.Target.StartsWith("item/", StringComparison.Ordinal))
                explicitItemFields.Add(field.Key);
        }
    }

    internal static string RawKey(string table, string key) => "localization/" + table + ":" + key;

    internal string ImportEntry(Dictionary<string, string> entries, string table, string key, string value, Func<string, bool> hasItem)
    {
        string target = CanonicalKey(table, key, hasItem);
        entries[target] = value;
        if (!target.StartsWith("localization/", StringComparison.Ordinal)) entries[RawKey(table, key)] = value;
        return target;
    }

    internal string CanonicalKey(string table, string key, Func<string, bool> hasItem)
    {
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
            if (categories != null && !string.IsNullOrWhiteSpace(type) && type.IndexOf(':') < 0)
            {
                var id = new ResourceId(ResourceId.VanillaSource, "category", type.ToLowerInvariant());
                if (categories.TryGet(id, out _) && !assignedFields.Contains(id.LocalId + ":name"))
                    return id.LocalId + ":name";
            }
        }
        if (table == "Item" && key.StartsWith("item_", StringComparison.Ordinal) && !explicitItemFields.Contains(key))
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

    internal IEnumerable<KeyValuePair<string, string>> Project(Func<string, string, object[], string> read)
    {
        foreach (var field in fields)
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
