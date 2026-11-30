using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.I18n;

if (args.Length != 2) throw new ArgumentException("Pass the REV13 native-localization.json export and the factory binding export.");
var source = JArray.Parse(File.ReadAllText(args[0]));
var factories = (JObject)JObject.Parse(File.ReadAllText(args[1]))["items"];
var itemIds = new HashSet<string>(factories.Properties().Select(p => p.Name), StringComparer.Ordinal);
using var texts = new I18n();
var catalog = texts.ForSource("ps");
var tablet = texts.Bind("ps::item/nutrient_tablet:name");
var endDay = texts.Bind("ps::interface/shop:end");
var recognition = texts.Bind("ps::dialogue/security/shooting:recognition");
var locales = source.GroupBy(row =>
{
    string name = (string)row["table"];
    return name.Substring(name.LastIndexOf('_') + 1);
}).ToDictionary(group => group.Key, group => group.ToDictionary(row =>
{
    string name = (string)row["table"];
    return (Table: name.Substring(0, name.LastIndexOf('_')), Key: (string)row["key"]);
}, row => (string)row["value"]));
var english = locales["en"];
foreach (var locale in locales.Keys.OrderBy(key => key != "en"))
{
    var rows = locales[locale];
    // These factory fields use literals and positional arguments. Unity formats the live StringTableEntry.
    string Read(string table, string key, object[] values)
    {
        if (!rows.TryGetValue((table, key), out var value)) return null;
        if (values.Length == 0) return value;
        var culture = CultureInfo.GetCultureInfo(locale);
        return value.Contains(":plural:", StringComparison.Ordinal)
            ? UnityEngine.Localization.SmartFormat.Smart.Format(culture, value, values)
            : string.Format(culture, value, values);
    }
    catalog.Register(locale, rows.Select(pair => KeyValuePair.Create(
        NativeItemTextFields.CanonicalKey(pair.Key.Table, pair.Key.Key, itemIds.Contains), pair.Value)));
    catalog.Register(locale, NativeItemTextFields.Project(Read));
    texts.SetLocale(locale);
    string Expected(string table, string key) => rows.TryGetValue((table, key), out var value)
        ? value : english[(table, key)];
    if (endDay.Value != Expected("UI", "ui_end_day"))
        throw new InvalidOperationException(locale + " end-day caption or default locale");
    if (english.ContainsKey(("Dialogue", "sec_shoot_wanted_1")) &&
        recognition.Value != Expected("Dialogue", "sec_shoot_wanted_1"))
        throw new InvalidOperationException(locale + " wanted dialogue or default locale");
    if (!rows.ContainsKey(("Item", "item_hydroponic_nutrient_tablet_name")))
    {
        Console.WriteLine($"{locale}: {rows.Count} exported entries, verified missing captions use original English.");
        continue;
    }
    int fields = 0;
    foreach (var item in factories.Properties())
    foreach (var (property, field) in new[] { ("name", "name"), ("shortDescription", "description"), ("flavorText", "flavor") })
    {
        if (item.Value[property] is not JObject origin) continue;
        var parameters = ((JArray)origin["args"]).Select(arg => arg is JObject type ?
            (object)rows[("Mechanic", "type_" + ((string)type["type"]).ToLowerInvariant())] : (object)(long)arg).ToArray();
        string expected = Read((string)origin["table"], (string)origin["key"], parameters);
        if (expected == null) continue;
        string key = "item/" + item.Name + ":" + field;
        if (catalog.Get(key) != expected) throw new InvalidOperationException(locale + " " + key);
        fields++;
    }
    if (fields == 0 || catalog.TryGet("item/hydroponic_nutrient_tablet:name", out _) ||
        catalog.TryGet("item/processed_juice:description", out _) || catalog.TryGet("item/processed_meat:description", out _))
        throw new InvalidOperationException("Spurious item or field");
    if (catalog.Get("category/backpack:name") != rows[("Item", "item_expedition_box_label_backpack")] ||
        NativeItemTextFields.CanonicalKey("Mechanic", "type_backpack_tag", _ => false) != "category/backpack:name")
        throw new InvalidOperationException("Native backpack tag and printed name must bind to the same category.");
    if (tablet.Value != rows[("Item", "item_hydroponic_nutrient_tablet_name")] ||
        catalog.Get("item/water_test_strip:usedName") != rows[("Item", "item_used_water_testing_strip_name")])
        throw new InvalidOperationException("Localized resource or variant");
    Console.WriteLine($"{locale}: {rows.Count} exported entries, {fields} factory fields matched.");
}
