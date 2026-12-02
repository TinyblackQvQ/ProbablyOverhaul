using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed partial class VanillaTargetTool
{
    public string StateKey => "probablystolen::component/native_tool_state";
    public int SchemaVersion => 1;
    public bool HasStoredState => changes?.Count > 0;

    // Null entries remove persistent factory defaults. The PO-owned fields are never copied.
    private Dictionary<string, TagState> changes;
    private Dictionary<string, TagState> defaults;
    private NativeItem native;
    private Predicate<string> mapped;

    internal void AttachTags(NativeItem item, Predicate<string> isMapped)
    {
        native = item;
        mapped = isMapped;
        if (!HasStoredState) return;
        RememberDefaults();
        foreach (var pair in changes) Apply(pair.Key, pair.Value);
    }

    internal void DetachTags() { native = null; mapped = null; defaults = null; }

    // SaveItemNode.OnBeforeSerialize filters on these seven fields. A disabled nonzero tag still persists.
    private static bool Persists(TagState tag) => tag.valueEnabled || tag.valueInt != 0 || tag.valueLong != 0 ||
        tag.valueFloat != 0 || tag.valueDouble != 0 || tag.valueBool || !string.IsNullOrEmpty(tag.valueString);

    private static bool Same(TagState a, TagState b) => a.identifier == b.identifier &&
        a.identifierName == b.identifierName && a.valueEnabled == b.valueEnabled && a.valueInt == b.valueInt &&
        a.valueLong == b.valueLong && a.valueFloat.Equals(b.valueFloat) && a.valueDouble.Equals(b.valueDouble) &&
        a.valueBool == b.valueBool && a.valueString == b.valueString;

    private static void Set(TagState dest, TagState value)
    {
        dest.identifier = value.identifier;
        dest.identifierName = value.identifierName;
        dest.SetEnabled(value.valueEnabled).Set(value);
    }

    private void RememberDefaults()
    {
        if (defaults != null) return;
        defaults = new(StringComparer.Ordinal);
        foreach (var pair in native.state.dict)
            if (!mapped(pair.Key) && Persists(pair.Value)) defaults.Add(pair.Key, pair.Value.Clone());
    }

    private void Apply(string key, TagState value)
    {
        if (mapped(key)) return;
        if (value == null)
        {
            if (native.state.dict.Remove(key, out var old)) old.Destroy();
            if (native.modifiedState.dict.Remove(key, out var effective)) effective.Destroy();
            return;
        }
        var entry = native.state.GetTag(key);
        Set(entry, value);
        // DecodeNodes restores both views from the base state. Preserve factory-held references.
        if (native.modifiedState.dict.TryGetValue(key, out var prior)) Set(prior, value);
        else native.modifiedState.dict.Add(key, entry);
    }

    public JObject SaveData()
    {
        var result = new JObject();
        if (changes == null) return result;
        foreach (var pair in changes)
        {
            var t = pair.Value;
            result[pair.Key] = t == null ? JValue.CreateNull() : new JObject {
                ["id"] = WriteText(t.identifier), ["display"] = WriteText(t.identifierName), ["enabled"] = t.valueEnabled,
                ["int"] = t.valueInt, ["long"] = t.valueLong, ["float"] = t.valueFloat,
                ["double"] = t.valueDouble, ["bool"] = t.valueBool, ["text"] = WriteText(t.valueString)
            };
        }
        return result;
    }

    // JObject.Parse otherwise interprets ISO dates in any string field and changes their spelling/offset.
    private static string WriteText(string value) => value == null ? null : "=" + value;
    private static string ReadText(JToken token)
    {
        if (token?.Type == JTokenType.Null) return null;
        string value = (string)token;
        if (string.IsNullOrEmpty(value) || value[0] != '=') throw new ArgumentException("Invalid native tag text.");
        return value.Substring(1);
    }

    public void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion != SchemaVersion) throw new ArgumentException("Unsupported native tool tag schema.");
        var restored = new Dictionary<string, TagState>(StringComparer.Ordinal);
        foreach (var field in data.Properties())
        {
            if (field.Value.Type == JTokenType.Null) { restored.Add(field.Name, null); continue; }
            var t = (JObject)field.Value;
            restored.Add(field.Name, new TagState(ReadText(t["id"]), ReadText(t["display"])) {
                valueEnabled = (bool)t["enabled"], valueInt = (int)t["int"], valueLong = (long)t["long"],
                valueFloat = (float)t["float"], valueDouble = (double)t["double"], valueBool = (bool)t["bool"],
                valueString = ReadText(t["text"])
            });
        }
        ReplaceChanges(restored);
    }

    public void ResetState() => ReplaceChanges(null);

    private void ReplaceChanges(Dictionary<string, TagState> restored)
    {
        if (native != null && (HasStoredState || restored?.Count > 0))
        {
            RememberDefaults();
            if (changes != null)
                foreach (string key in changes.Keys)
                    if (restored?.ContainsKey(key) != true)
                    {
                        defaults.TryGetValue(key, out var original);
                        Apply(key, original);
                    }
            if (restored != null)
                foreach (var pair in restored) Apply(pair.Key, pair.Value);
        }
        changes = restored;
    }

    internal TagEdit BeginTagEdit()
    {
        RememberDefaults();
        return new TagEdit(this);
    }

    internal sealed class TagEdit
    {
        private readonly VanillaTargetTool tool;
        private readonly Dictionary<string, (TagState Slot, TagState Copy)> before, effective;
        private readonly Dictionary<string, TagState> previous;
        private Dictionary<string, TagState> next;

        internal TagEdit(VanillaTargetTool tool)
        {
            this.tool = tool;
            previous = tool.changes;
            before = Snapshot(tool.native.state);
            effective = Snapshot(tool.native.modifiedState);
        }

        private Dictionary<string, (TagState, TagState)> Snapshot(TagSystem store)
        {
            var values = new Dictionary<string, (TagState, TagState)>(StringComparer.Ordinal);
            foreach (var pair in store.dict)
                if (!tool.mapped(pair.Key)) values.Add(pair.Key, (pair.Value, pair.Value.Clone()));
            return values;
        }

        internal bool Prepare()
        {
            var tags = tool.native.state.dict;
            foreach (var pair in tags)
            {
                if (tool.mapped(pair.Key)) continue;
                if (pair.Value == null) return false;
                if (Persists(pair.Value) &&
                    (!tool.defaults.TryGetValue(pair.Key, out var original) || !Same(original, pair.Value)))
                    (next ??= new(StringComparer.Ordinal)).Add(pair.Key, pair.Value.Clone());
            }
            foreach (string key in tool.defaults.Keys)
                if (!tags.TryGetValue(key, out var current) || !Persists(current))
                    (next ??= new(StringComparer.Ordinal)).Add(key, null);
            return true;
        }

        // Synchronous observers of the ensuing liquid/category commit can now save its private state too.
        internal void Stage() => tool.changes = next;

        internal void Finish(bool accepted)
        {
            if (accepted) return;
            tool.changes = previous;
            Restore(tool.native.state, before);
            Restore(tool.native.modifiedState, effective);
        }

        private void Restore(TagSystem store, Dictionary<string, (TagState Slot, TagState Copy)> saved)
        {
            List<string> added = null;
            foreach (string key in store.dict.Keys)
                if (!tool.mapped(key) && !saved.ContainsKey(key)) (added ??= new()).Add(key);
            if (added != null) foreach (string key in added) store.dict.Remove(key);
            foreach (var pair in saved)
            {
                Set(pair.Value.Slot, pair.Value.Copy);
                store.dict[pair.Key] = pair.Value.Slot;
            }
        }
    }
}
