using ProbablyOverhaul.Diagnostics;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Shop;

/// <summary>A component can expose a typed data model for authoring, including nested objects, lists and dictionaries.</summary>
public interface IItemCommandData : IItemComponent
{
    object GetCommandData();
    void ApplyCommandData(object data);
}

internal sealed class ShopConsoleCommands
{
    private readonly ShopSession shop;
    private readonly RuntimeLoop loop;
    private readonly ItemRuntimeContext runtime;
    private readonly Func<bool> toggleGunModEditor;
    internal ShopConsoleCommands(ShopSession shop, ItemRuntimeContext runtime, Func<bool> toggleGunModEditor = null)
    {
        this.shop = shop;
        loop = runtime.Loop;
        this.runtime = runtime;
        this.toggleGunModEditor = toggleGunModEditor;
    }

    internal string Execute(string line, IGameItem pointer)
    {
        string rest = line.Trim();
        string Word()
        {
            int end = 0;
            while (end < rest.Length && !char.IsWhiteSpace(rest[end])) end++;
            string word = rest.Substring(0, end);
            rest = rest.Substring(end).TrimStart();
            return word;
        }
        string command = Word().TrimStart('/').ToLowerInvariant();
        if (command == "tick")
        {
            string operation = Word().ToLowerInvariant();
            switch (operation)
            {
                case "set" when double.TryParse(rest, NumberStyles.Float, CultureInfo.InvariantCulture, out double rate):
                    loop.SetTickRate(rate);
                    return FormattableString.Invariant($"Target {rate:G} TPS");
                case "pause" when rest.Length == 0:
                case "resume" when rest.Length == 0:
                    loop.SetPaused(operation == "pause");
                    return loop.IsPaused ? "Paused" : "Resumed";
                case "step":
                    int count = 1;
                    if (rest.Length != 0 && !int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out count))
                        throw new FormatException("Usage: /tick step [count]");
                    loop.Step(count);
                    return FormattableString.Invariant($"Queued {count} ticks");
                default: throw new FormatException("Usage: /tick set <TPS> | pause | resume | step [count]");
            }
        }
        if (command == "debug")
        {
            string operation = Word().ToLowerInvariant();
            if ((operation != "show" && operation != "hide") || !Word().Equals("stats", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Usage: /debug show|hide stats [FPS,TPS]");
            var metrics = RuntimeStat.None;
            if (rest.Length == 0) metrics = RuntimeStat.All;
            else foreach (string metric in rest.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (metric.Equals("fps", StringComparison.OrdinalIgnoreCase)) metrics |= RuntimeStat.FPS;
                else if (metric.Equals("tps", StringComparison.OrdinalIgnoreCase)) metrics |= RuntimeStat.TPS;
                else throw new FormatException("Unknown statistic: " + metric);
            }
            if (metrics == RuntimeStat.None) throw new FormatException("Expected FPS or TPS.");
            if (!runtime.TryGet<RuntimeStatsDisplay>(out var stats))
                throw new InvalidOperationException("This runtime has no statistics display.");
            stats.SetVisible(metrics, operation == "show");
            return "Stats: " + stats.Visible;
        }
        if (command == "rmlayout") return RuinedMachineLayoutCommand.Read(shop, pointer, rest);
        if (command == "gunmodeditor")
        {
            if (rest.Length != 0) throw new FormatException("Usage: /gunmodeditor");
            if (toggleGunModEditor == null)
                throw new InvalidOperationException("Gun Mod Editor is unavailable in this host.");
            return toggleGunModEditor() ? "Gun Mod Editor opened." : "Gun Mod Editor closed.";
        }
        string target = rest.StartsWith("@", StringComparison.Ordinal) ? Word() : command == "data" ? "@p" : "@s";
        if (target != "@s" && (target != "@p" || command != "data")) throw new FormatException("Unknown target " + target);
        switch (command)
        {
            case "help": return "/give [@s] item [count] [JSON]\n/setMoney [@s] amount\n/setDay [@s] day\n/createCalendarEvent day title\n/data [@p | @s]\n/tick set <TPS> | pause | resume | step [count]\n/debug show|hide stats [FPS,TPS]\n/gunmodeditor\n" + RuinedMachineLayoutCommand.Usage;
            case "setmoney":
                long money = long.Parse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture);
                if (money < 0) throw new FormatException("Money must be nonnegative.");
                shop.Player.AddCredits(checked(money - shop.Player.Credits));
                return shop.Player.Credits.ToString(CultureInfo.InvariantCulture);
            case "setday":
                shop.SetConsoleDay(int.Parse(rest, CultureInfo.InvariantCulture));
                return shop.Day.ToString(CultureInfo.InvariantCulture);
            case "createcalendarevent":
                int day = int.Parse(Word(), CultureInfo.InvariantCulture);
                shop.Get<ShopCalendar>().AddCalendarNote(day, rest);
                return day + " · " + rest;
            case "data":
                if (rest.Length != 0) throw new FormatException("Usage: /data [@p | @s]");
                if (target == "@s")
                {
                    var components = new JObject();
                    foreach (var entry in shop.Player.Contracts)
                        components[entry.Key.FullName] = new JObject {
                            ["type"] = entry.Value.GetType().FullName,
                            ["data"] = entry.Value is Story.StoryFlags flags ? flags.Save() : null
                        };
                    return new JObject { ["this"] = shop.Player.SaveData(), ["components"] = components }.ToString(Formatting.Indented);
                }
                if (pointer?.Lifecycle != ItemLifecycle.Alive) throw new InvalidOperationException("No item under pointer.");
                return Inspect(pointer).ToString(Formatting.Indented);
            case "give":
                string key = Word();
                var id = ResourceId.Parse(key.Contains("::") ? key : "ps::item/" + key);
                int count = rest.Length == 0 || rest[0] == '{' ? 1 : int.Parse(Word(), CultureInfo.InvariantCulture);
                if (count < 1 || count > shop.Storage.Width * shop.Storage.Height) throw new FormatException("Invalid inventory count.");
                var fields = rest.Length == 0 ? null : JObject.Parse(rest, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                shop.GiveConsoleItems(id, count, item => { if (fields != null) Apply(item, fields); });
                return count + " × " + id.FullId;
            default: throw new FormatException("Unknown command. /help");
        }
    }

    private JObject Inspect(IGameItem item)
    {
        var snapshot = shop.ItemFactory.Save(item);
        var values = new JObject();
        foreach (var binding in item.Components.Contracts)
        {
            var component = binding.Value;
            values[binding.Key.Name] = new JObject {
                ["type"] = component.GetType().Name,
                ["data"] = component is IItemCommandData editable ? JToken.FromObject(editable.GetCommandData()) :
                    component is ILiquidContainer liquid ? new JObject { ["Contents"] = DescribeLiquid(liquid) } :
                    component is IItemStateComponent state ? snapshot["components"]?[state.StateKey]?.DeepClone() : null
            };
        }
        return new JObject { ["id"] = item.Definition.Id.FullId, ["this"] = new JObject {
            ["UnitValue"] = item.UnitValue, ["CustomName"] = item.CustomName, ["CustomDescription"] = item.CustomDescription
        }, ["components"] = values };
    }

    private static JObject DescribeLiquid(ILiquidContainer container)
    {
        var liquid = container.Contents;
        var amounts = new JObject();
        for (int i = 0; i < liquid.Catalog.Count; i++)
        {
            var chemical = liquid.Catalog.GetAt(i);
            int amount = liquid.GetAmount(chemical);
            if (amount > 0) amounts[chemical.Id.FullId] = amount;
        }
        return new JObject { ["Temperature"] = liquid.Temperature, ["components"] = amounts };
    }

    private static void Apply(IGameItem item, JObject fields)
    {
        foreach (var field in fields.Properties())
        {
            try
            {
                var data = field.Value as JObject;
                if (field.Name == "this")
                {
                    if (data == null) throw new FormatException("Expected an object.");
                    foreach (var p in data.Properties())
                        switch (p.Name)
                        {
                            case "UnitValue" when p.Value.Type is JTokenType.Integer or JTokenType.Null:
                                if (item is not IItemValueOverride editableValue)
                                    throw new FormatException("This item does not support overriding its unit value.");
                                editableValue.CustomUnitValue = p.Value.Value<long?>();
                                break;
                            case "CustomName" when IsText(p.Value): item.CustomName = (string)p.Value; break;
                            case "CustomDescription" when IsText(p.Value): item.CustomDescription = (string)p.Value; break;
                            default: throw new FormatException("Unknown field or invalid value at " + p.Path);
                        }
                    continue;
                }
                var matches = item.Components.Contracts.Where(pair => pair.Key.Name == field.Name || pair.Key.FullName == field.Name ||
                    pair.Value is IItemStateComponent state && state.StateKey == field.Name).Select(pair => pair.Value).Distinct().ToArray();
                if (matches.Length != 1) throw new FormatException("Unknown or ambiguous component.");
                if (matches[0] is IItemCommandData editable)
                {
                    editable.ApplyCommandData(CommandDataPatch.Apply(editable.GetCommandData(), field.Value));
                }
                else if (data == null) throw new FormatException("Expected an object.");
                else if (matches[0] is ILiquidContainer bottle) ApplyLiquid(bottle, data);
                else if (matches[0] is IItemStateComponent state)
                {
                    var saved = state.SaveData();
                    Patch(saved, data);
                    state.ReadData(saved, state.SchemaVersion);
                }
                else throw new FormatException("This component exposes no writable state.");
            }
            catch (Exception error) { throw new FormatException(field.Path + " · " + error.Message, error); }
        }
    }

    private static bool IsText(JToken token) => token.Type is JTokenType.String or JTokenType.Null;

    private static void Patch(JToken target, JToken patch)
    {
        if (target is JObject obj && patch is JObject changes)
        {
            foreach (var p in changes.Properties())
            {
                if (obj[p.Name] is not { } child) throw new FormatException("Unknown field " + p.Path);
                Patch(child, p.Value);
            }
        }
        else if (target is JArray items && patch is JArray incoming)
        {
            var next = new JArray();
            for (int i = 0; i < incoming.Count; i++)
            {
                if (items.Count == 0) { next.Add(incoming[i].DeepClone()); continue; }
                var value = items[Math.Min(i, items.Count - 1)].DeepClone();
                next.Add(value);
                Patch(value, incoming[i]);
            }
            target.Replace(next);
        }
        else if (target.Type == JTokenType.Null || target is JValue &&
                 (target.Type == patch.Type || target.Type == JTokenType.Float && patch.Type == JTokenType.Integer))
            target.Replace(patch.DeepClone());
        else throw new FormatException("Invalid value at " + patch.Path);
    }

    private static void ApplyLiquid(ILiquidContainer bottle, JObject data)
    {
        var current = bottle.Contents;
        var next = new GameLiquid(current.Catalog, current.Temperature);
        next.CopyFrom(current);
        foreach (var p in data.Properties())
        {
            if (p.Name is not ("Contents" or "IGameLiquid" or "IItemLiquid") || p.Value is not JObject sample)
                throw new FormatException("Unknown field " + p.Path);
            foreach (var part in sample.Properties())
            {
                if (part.Name == "Temperature" && part.Value.Type is JTokenType.Float or JTokenType.Integer)
                { next.SetTemperature((double)part.Value); continue; }
                if (part.Name != "components" || part.Value is not JObject amounts) throw new FormatException("Unknown field " + part.Path);
                foreach (var entry in amounts.Properties())
                {
                    try
                    {
                        var id = ResourceId.Parse(entry.Name);
                        if (id.Kind == "liquid") id = new ResourceId(id.Source, "chemical", id.Id);
                        var chemical = current.Catalog.Get(id);
                        string value = entry.Value.ToString();
                        decimal scale = 1;
                        if (value.EndsWith("mL", StringComparison.OrdinalIgnoreCase)) { scale = 1000; value = value.Substring(0, value.Length - 2); }
                        else if (value.EndsWith("µL") || value.EndsWith("μL") || value.EndsWith("uL")) value = value.Substring(0, value.Length - 2);
                        else if (value.EndsWith("L")) { value = value.Substring(0, value.Length - 1); scale = 1000000; }
                        decimal amount = decimal.Parse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) * scale;
                        if (amount < 0 || amount != decimal.Truncate(amount)) throw new FormatException("Expected whole microlitres.");
                        next.SetAmount(chemical, checked((int)amount));
                    }
                    catch (Exception error) { throw new FormatException(entry.Path + " · " + error.Message, error); }
                }
            }
        }
        if (!bottle.SetContents(next) && (next.Temperature != current.Temperature ||
            Enumerable.Range(0, current.Catalog.Count).Any(i => next.GetAmount(current.Catalog.GetAt(i)) != current.GetAmount(current.Catalog.GetAt(i)))))
            throw new FormatException("Container refused the requested contents.");
    }
}
