using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;

internal static class CatalogChecks
{
    internal static void Verify(ContentRegistration content, string locale, JObject table, JObject english, JObject openingBindings, List<string> failures)
    {
        var texts = content.Texts.ForSource(ResourceId.VanillaSource);
        void Expect(string field, string expected)
        {
            if (expected != null && (!texts.TryGetExact(locale, field, out var actual) || actual != expected))
                failures.Add($"{locale} {field}: expected '{expected}', got '{actual}'");
        }
        string Read(string key)
        {
            string value = (string)table[key];
            return value != null && (key.StartsWith("Dialogue:", StringComparison.Ordinal) ||
                key.StartsWith("PhoneDialogue:", StringComparison.Ordinal)) ? DialogueMarkup.Translate(value) : value;
        }

        // Use the shipped declaration as the oracle. Multiple targets and the native field must all survive.
        using var reader = new StreamReader(content.Assets.OpenRead(GameDataFiles.NativeTextMap));
        reader.ReadLine();
        while (reader.ReadLine() is string line)
        {
            var columns = line.Split('\t');
            const string prefix = "probablystolen::localization/";
            string nativeKey = columns[0].Substring(prefix.Length);
            string value = Read(nativeKey);
            if (value == null) continue;
            if (columns.Length == 3)
            {
                object[] arguments;
                if (columns[2].StartsWith("[", StringComparison.Ordinal))
                    arguments = JArray.Parse(columns[2]).Values<int>().Cast<object>().ToArray();
                else if (Read(columns[2].Substring(prefix.Length)) is string argument) arguments = new object[] { argument };
                else continue;
                value = value.Contains(":plural:", StringComparison.Ordinal)
                    ? UnityEngine.Localization.SmartFormat.Smart.Format(content.Texts.Culture, value, arguments)
                    : string.Format(content.Texts.Culture, value, arguments);
            }
            Expect(columns[1].Split(new[] { "::" }, 2, StringSplitOptions.None)[1], value);
            Expect("localization/" + nativeKey, Read(nativeKey));
        }
        foreach (var entry in table.Properties().Where(p => p.Name.StartsWith("Mechanic:type_", StringComparison.Ordinal)))
        {
            string category = entry.Name.Substring("Mechanic:type_".Length).ToLowerInvariant();
            var id = new ResourceId("ps", "category", category);
            if (!content.Categories.TryGet(id, out _) && texts.TryGetExact(locale, id.LocalId + ":name", out _))
                failures.Add($"{locale} {entry.Name} published undeclared {id}");
            Expect("localization/" + entry.Name, (string)entry.Value);
        }
        for (int i = 0; i < content.Categories.Count; i++)
        {
            var category = content.Categories.At(i);
            if (Regex.IsMatch(category.Id.LocalId, @"_tags?\b", RegexOptions.IgnoreCase))
                failures.Add($"{locale} legacy tag registered as {category.Id}");
            if (!category.ShowInTooltip) continue;
            string key = category.Id.LocalId + ":name";
            if (!texts.TryGet(key, out var value) || string.IsNullOrWhiteSpace(value))
                failures.Add($"{locale} visible {key} has only a registration default");
        }
        foreach (var entry in openingBindings.Properties())
            Expect(entry.Name.Substring("probablystolen::".Length), Read((string)entry.Value));
        // The installed REV13 class selects the key and supplies the original description arguments.
        var type = Assembly.Load("Assembly-CSharp").GetType("StartingPerk", throwOnError: true);
        var nativePerk = Activator.CreateInstance(type);
        var identifier = type.GetField("id");
        var keyFor = type.GetMethod("GetDescriptionKey", BindingFlags.Instance | BindingFlags.NonPublic);
        var argumentsFor = type.GetMethod("GetDescriptionArguments", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var perk in content.Perks.Definitions)
        {
            if (perk.Starting == null) continue;
            foreach (var caption in new[] { perk.Starting.Title, perk.Starting.Description })
                if (caption == null || !texts.TryGet(caption.LocalKey, out var value) || string.IsNullOrWhiteSpace(value))
                    failures.Add($"{locale} missing starting perk text for {perk.Id}: {caption?.LocalKey}");
            try
            {
                identifier.SetValue(nativePerk, perk.Id.Id);
                string input = "PerkTable:" + (string)keyFor.Invoke(nativePerk, null);
                string template = (string)table[input] ?? (string)english[input] ?? throw new InvalidDataException(input);
                var args = (object[])argumentsFor.Invoke(nativePerk, null);
                string expected = PerkDescription(content.Texts.Culture, template, args);
                string actual = perk.Starting.DisplayDescription;
                if (actual != expected || Regex.IsMatch(actual ?? "", @"\{\d+(?=[,:}])"))
                    failures.Add($"{locale} {perk.Id}: expected '{expected}', got '{actual}'");
            }
            catch (FormatException error) { failures.Add($"{locale} {perk.Id}: {error.Message}"); }
        }
    }

    private static string PerkDescription(CultureInfo culture, string template, object[] args)
    {
        if (args.Length == 0) return template;
        if (!template.Contains(":plural:", StringComparison.Ordinal)) return string.Format(culture, template, args);
        // All REV13 negative perk arguments are distinct integer counts. Ask the original formatter
        // for the grammatical form of that magnitude, then restore the sign of the displayed count.
        var magnitudes = args.Select(a => a is int n && n < 0 ? (object)-n : a).ToArray();
        string text = UnityEngine.Localization.SmartFormat.Smart.Format(culture, template, magnitudes);
        foreach (int count in args.OfType<int>().Where(n => n < 0).Distinct())
            text = Regex.Replace(text, @"(?<!\d)" + (-count).ToString(culture) + @"(?!\d)", count.ToString(culture));
        return text;
    }
}
