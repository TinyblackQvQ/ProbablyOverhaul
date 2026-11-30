using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace ProbablyOverhaul.Shop;

/// <summary>Apply a partial object to an isolated component data model. Lists in a command denote complete lists.</summary>
internal static class CommandDataPatch
{
    internal static object Apply(object current, JToken patch)
    {
        if (current == null) throw new ArgumentException("The component must supply its data model type.");
        var serializer = JsonSerializer.Create(new JsonSerializerSettings {
            MissingMemberHandling = MissingMemberHandling.Error,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            ObjectCreationHandling = ObjectCreationHandling.Replace
        });
        Type type = current.GetType();
        var merged = Merge(JToken.FromObject(current, serializer), patch, type, serializer);
        return merged.ToObject(type, serializer);
    }

    private static JToken Merge(JToken prior, JToken patch, Type type, JsonSerializer serializer)
    {
        Type actual = Nullable.GetUnderlyingType(type) ?? type;
        var contract = serializer.ContractResolver.ResolveContract(actual);
        if (patch.Type == JTokenType.Null)
        {
            if (actual == type && type.IsValueType) throw new FormatException("Null at " + patch.Path);
            return JValue.CreateNull();
        }
        if (contract.Converter != null || contract is JsonLinqContract || actual == typeof(object))
            return patch.DeepClone();
        if (contract is JsonDictionaryContract map && patch is JObject entries)
        {
            var result = prior as JObject ?? new JObject();
            foreach (var entry in entries.Properties())
                result[entry.Name] = Merge(result[entry.Name], entry.Value, map.DictionaryValueType ?? typeof(object), serializer);
            return result;
        }
        if (contract is JsonObjectContract model && patch is JObject changes)
        {
            var result = prior as JObject ?? new JObject();
            foreach (var property in changes.Properties())
            {
                var member = model.Properties.GetClosestMatchProperty(property.Name);
                if (member == null || member.Ignored || !member.Writable && model.CreatorParameters.GetClosestMatchProperty(property.Name) == null)
                    throw new FormatException("Unknown or read-only field " + property.Path);
                result[member.PropertyName] = member.Converter == null ?
                    Merge(result[member.PropertyName], property.Value, member.PropertyType, serializer) : property.Value.DeepClone();
            }
            return result;
        }
        if (contract is JsonArrayContract array && patch is JArray entriesArray)
        {
            var result = new JArray();
            foreach (var element in entriesArray)
                result.Add(Merge(null, element, array.CollectionItemType ?? typeof(object), serializer));
            return result;
        }
        if (patch is not JValue || contract is JsonDictionaryContract or JsonArrayContract or JsonObjectContract)
            throw new FormatException("Expected " + type.Name + " at " + patch.Path);
        try
        {
            var value = patch.ToObject(type, serializer);
            return value == null ? JValue.CreateNull() : JToken.FromObject(value, serializer);
        }
        catch (Exception error) { throw new FormatException(patch.Path + " · " + error.Message, error); }
    }
}
