using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Story;

/// <summary>Saved player flags. Any contributor can read or write the same key.</summary>
public sealed class StoryFlags : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("ps", "component", "flags");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    JObject IHostStateComponent.SaveState(IItemFactory factory) => Save();
    void IHostStateComponent.RestoreState(JObject state, IItemFactory factory) => Read(state);

    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);
    public event Action<string> Changed;
    public T Get<T>(string id, T fallback = default)
    {
        if (!values.TryGetValue(id, out string value) || value == null) return fallback;
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return (T)(type.IsEnum ? Enum.Parse(type, value) : Convert.ChangeType(value, type, CultureInfo.InvariantCulture));
    }
    public void Set<T>(string id, T value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture);
        if (values.TryGetValue(id, out var previous) && text == previous) return;
        values[id] = text;
        Changed?.Invoke(id);
    }
    public bool Remove(string id)
    {
        if (!values.Remove(id)) return false;
        Changed?.Invoke(id);
        return true;
    }
    internal JObject Save() => JObject.FromObject(values);

    internal void Read(JToken data)
    {
        if (data == null) return;
        if (data is not JObject saved) throw new ArgumentException("Invalid story flags.");
        foreach (var field in saved.Properties()) values[field.Name] = Text(field.Value);
        Changed?.Invoke(null);
    }
    private static string Text(JToken value) => value.Type == JTokenType.String ? (string)value :
        value.Type == JTokenType.Null ? null : value.ToString(Formatting.None);
}
