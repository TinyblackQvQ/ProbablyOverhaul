using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;

if (args.Length != 2) throw new ArgumentException("Pass the REV13 native-localization.json export and the factory binding export.");
var source = JArray.Parse(File.ReadAllText(args[0]));
var factories = (JObject)JObject.Parse(File.ReadAllText(args[1]))["items"];
var itemIds = new HashSet<string>(factories.Properties().Select(p => p.Name), StringComparer.Ordinal);
using var texts = new I18n();
var catalog = texts.ForSource("ps");
using var assets = GameDataFiles.Standalone();
var itemFields = new NativeItemTextFields(assets, null);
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
        itemFields.CanonicalKey(pair.Key.Table, pair.Key.Key, itemIds.Contains), pair.Value)));
    catalog.Register(locale, itemFields.Project(Read));
    GameDataFiles.ImportUiText(I18n.NormalizeLocale(locale), assets, catalog);
    if (!catalog.TryGetExact(I18n.NormalizeLocale(locale), "interface/chem_finisher:preview", out var preview) ||
        string.IsNullOrWhiteSpace(preview))
        throw new InvalidOperationException(locale + " packaged finisher preview caption");
    texts.SetLocale(locale);
    string Expected(string table, string key) => rows.TryGetValue((table, key), out var value)
        ? value : english[(table, key)];
    if (endDay.Value != Expected("UI", "ui_end_day"))
        throw new InvalidOperationException(locale + " end-day caption or default locale");
    if (rows.TryGetValue(("UI", "book_ribwich_base_value_title"), out var baseValue) &&
        catalog.Get("interface/chem_finisher:base_value") != baseValue)
        throw new InvalidOperationException(locale + " finisher recipe base price must use the native caption");
    if (rows.ContainsKey(("Mechanic", "mech_use_count_refill_next")) &&
        texts.Bind("ps::item/self_refilling_neuroactive_perfume:recharge").Format(2) !=
        Read("Mechanic", "mech_use_count_refill_next", new object[] { 2 }))
        throw new InvalidOperationException(locale + " perfume refill countdown");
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
        itemFields.CanonicalKey("Mechanic", "type_backpack_tag", _ => false) != "localization/Mechanic:type_backpack_tag")
        throw new InvalidOperationException("The backpack caption must come from its declared native field.");
    if (tablet.Value != rows[("Item", "item_hydroponic_nutrient_tablet_name")] ||
        catalog.Get("item/water_test_strip:usedName") != rows[("Item", "item_used_water_testing_strip_name")])
        throw new InvalidOperationException("Localized resource or variant");
    Console.WriteLine($"{locale}: {rows.Count} exported entries, {fields} factory fields matched.");
}

// This language has a packaged base-price caption. A future nonempty native translation wins;
// an empty or absent native cell must still receive the shipped translation.
const string fieldName = "interface/chem_finisher:base_value";
using var overlay = new I18n();
var italian = overlay.ForSource("ps");
GameDataFiles.ImportUiText("it", assets, italian);
if (!italian.TryGetExact("it", fieldName, out var shipped) || string.IsNullOrWhiteSpace(shipped))
    throw new InvalidOperationException("Missing Italian base-price supplement");
foreach (var incoming in new[] { "", "Native price caption" })
{
    italian.Register("it", new[] { KeyValuePair.Create(fieldName, incoming) });
    GameDataFiles.ImportUiText("it", assets, italian);
    if (!italian.TryGetExact("it", fieldName, out var result) || result != (incoming.Length == 0 ? shipped : incoming))
        throw new InvalidOperationException("Incorrect native/supplement precedence");
}
