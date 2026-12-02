using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Unity;

internal static class HoverChecks
{
    internal static readonly Regex Unresolved = new(@"\{\d+(?:[,}:])|[\w.-]+::[\w/.-]+:|\b(?:tooltip|mech|ui|item|intel)_[A-Za-z0-9_]+");

    internal static ShopViewResources Visuals(ContentRegistration content, Func<string, string> native)
    {
        string Format(string key, params object[] args) => string.Format(content.Texts.Culture, native(key), args);
        return new ShopViewResources(null, 1, null, null, null, null, null, null, null, default, null, null, null, default)
        {
            UiText = VanillaLocalizationSource.BindShopUi(content.Texts),
            Translate = (t,k) => native(t + ":" + k),
            EstimatedValue = (v,b) => Format("Mechanic:mech_tooltip_est_value",v,b),
            BoughtAt = v => Format("Mechanic:mech_tooltip_bought_at",v),
            OpenItemHint = () => native("Mechanic:mech_container_tooltip")
        };
    }

    internal static int Verify(ContentRegistration content, IEnumerable<ItemDefinition> definitions,
        IReadOnlyDictionary<string,JObject> languages, IReadOnlyDictionary<string,JObject> supplements, string output)
    {
        using var snapshots = File.CreateText(Path.Combine(output, "shop-hover.jsonl"));
        using var differences = File.CreateText(Path.Combine(output, "shop-hover-differences.jsonl"));
        int count = 0, failed = 0;
        var rows = new ShopItemInfoRows();
        foreach (var (locale, table) in languages)
        {
            content.Texts.SetLocale(locale);
            string Native(string key)
            {
                string translated = (string)table[key];
                return string.IsNullOrEmpty(translated) ? (string)languages["en"][key] : translated;
            }
            string Format(string key, params object[] args) => string.Format(content.Texts.Culture, Native(key), args);
            var visuals = Visuals(content, Native);
            foreach (var definition in definitions)
            {
                void Difference(string reason, string actual)
                {
                    differences.WriteLine(JsonConvert.SerializeObject(new { locale, item = definition.Id.Id, reason, actual }));
                    failed++;
                }
                try
                {
                    using var item = content.ItemFactory.Create(definition.Id);
                    rows.Read(item, ItemInfoView.Details, true, true, visuals);
                    string rendered = rows.FormatText();
                    snapshots.WriteLine(JsonConvert.SerializeObject(new { locale, item = definition.Id.Id, rendered }));
                    count++;
                    if (Unresolved.IsMatch(rendered)) Difference("unresolved player-visible text",rendered);
                    foreach (var category in item.Categories.Enumerate().Where(c => c.ShowInTooltip))
                    {
                        string key = category.Id.Id == "backpack" ? "Item:item_expedition_box_label_backpack" : "Mechanic:type_" + category.Id.Id;
                        string expected = (string)table[key] ?? (string)supplements[locale][category.Id.LocalId + ":name"] ?? Native(key);
                        if (expected == null || !rendered.Contains("[" + expected + "]", StringComparison.Ordinal))
                            Difference("missing REV13 category " + key, rendered);
                    }
                    if (item.TryGet<ProbablyOverhaul.Nutrition.IItemCalories>(out var food) && food.Calories is int kcal)
                    {
                        bool meat = item.TryGet<ProbablyOverhaul.Agriculture.IAnimalFood>(out var kind) && kind.Meat;
                        string key = meat ? "Mechanic:mech_food_calories_meat" : "Mechanic:mech_food_calories";
                        string expected = "<color=#42a2aa> " + Format(key, kcal) + "</color>";
                        if (rendered.Split('\n').Count(line => line.TrimEnd('\r') == expected) != 1)
                            Difference("REV13 food tooltip " + expected, rendered);
                    }
                    if (definition.Id.Id == "black_lamp")
                    {
                        var lamp = item.Get<ProbablyOverhaul.Shop.IDisplayVisitor>() as IItemStateComponent;
                        string[] names = { "food_thief", "petty_thief", "thief" };
                        for (int i = 0; i < names.Length; i++)
                        {
                            lamp.ReadData(new JObject { ["signal"] = i }, lamp.SchemaVersion);
                            rows.Read(item, ItemInfoView.Details, true, true, visuals);
                            string expected = Format("Mechanic:mech_black_lamp_signaling", Native("ClientName:name_" + names[i]));
                            if (!rows.FormatText().Contains(expected, StringComparison.Ordinal)) Difference(expected, rows.FormatText());
                        }
                    }
                    if (definition.Id.Id == "animal_cage")
                    {
                        string gauge = Native("Mechanic:husbandry_cage_durability") + "[==========] (100/100)";
                        if (!rendered.Contains(gauge, StringComparison.Ordinal) ||
                            rendered.Contains("[" + visuals.UiText("tooltip_machine_status") + "]", StringComparison.Ordinal) ||
                            rendered.LastIndexOf(visuals.OpenItemHint(), StringComparison.Ordinal) < rendered.IndexOf(item.Description, StringComparison.Ordinal))
                            Difference("REV13 cage gauge, native rows and final open hint", rendered);
                    }
                    if (definition.Id.Id == "moisture_farm")
                    {
                        string expected = Format("Mechanic:mech_moisture_farm_tooltip",850,Native("Mechanic:mech_condition_ghostwater"));
                        if (!rendered.Contains(expected, StringComparison.Ordinal)) Difference(expected, rendered);
                    }
                }
                catch (Exception error) { Difference("could not render hovered item", error.ToString()); }
            }
        }
        content.Texts.SetLocale("en");
        Console.WriteLine($"{count} full shop hover texts in {languages.Count} locales, {failed} differences (shop-hover-differences.jsonl)");
        return failed;
    }
}
