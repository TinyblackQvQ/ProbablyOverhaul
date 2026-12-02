using System;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Items;

public interface IDefaultItemStateComponent : IItemStateComponent
{
    ItemStateSchema DataSchema { get; }
}

/// <summary>Explicit current fields and restore defaults. Arrays remain component-owned formats.</summary>
public sealed class ItemStateSchema
{
    private readonly JObject defaults;
    public ItemStateSchema(JObject defaults)
    { this.defaults = (JObject)(defaults ?? throw new ArgumentNullException(nameof(defaults))).DeepClone(); }
    public bool TryReadDataWithDefault(JObject data, out JObject current, bool strictMode = true)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        return Normalize(data, defaults, strictMode, out current);
    }
    private static bool Normalize(JObject input, JObject fields, bool strict, out JObject result)
    {
        result = null;
        if (strict)
            foreach (var field in input.Properties()) if (fields.Property(field.Name) == null) return false;
        var current = new JObject();
        foreach (var field in fields.Properties())
        {
            var supplied = input.Property(field.Name);
            if (supplied == null) { current.Add(field.Name, field.Value.DeepClone()); continue; }
            if (field.Value is JObject nested)
            {
                if (!(supplied.Value is JObject value) || !Normalize(value, nested, strict, out var normalized)) return false;
                current.Add(field.Name, normalized);
            }
            else
            {
                bool numeric = field.Value.Type == JTokenType.Float && supplied.Value.Type == JTokenType.Integer;
                if (supplied.Value.Type != field.Value.Type && !numeric) return false;
                current.Add(field.Name, supplied.Value.DeepClone());
            }
        }
        result = current;
        return true;
    }
}

public static class DefaultItemStateReader
{
    public static bool TryReadDataWithDefault(this IDefaultItemStateComponent component, JObject data, bool strictMode = true)
    {
        if (component == null) throw new ArgumentNullException(nameof(component));
        if (!component.DataSchema.TryReadDataWithDefault(data, out var current, strictMode)) return false;
        component.ReadData(current, component.SchemaVersion);
        return true;
    }
}
