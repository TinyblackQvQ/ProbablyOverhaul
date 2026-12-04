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
    internal static void VerifyStartingChoices(ContentRegistration content, List<string> failures)
    {
        var menu = Assembly.Load("Assembly-CSharp").GetType("StartingPerkList", throwOnError: true);
        menu.GetMethod("InitStartingPerk").Invoke(null, null);
        var roster = (System.Collections.IEnumerable)menu.GetField("Perks").GetValue(null);
        var choices = content.Perks.Definitions.Where(p => p.Starting != null && p.Id.Source == ResourceId.VanillaSource)
            .ToDictionary(p => p.Id.Id, StringComparer.Ordinal);
        var draft = new ProbablyOverhaul.NewGame.NewGameSetup(content.NewGame, content.Perks, false);
        draft.TrySelectScenario(content.NewGame.Scenarios.First(s => s.IsAvailable).Id);
        // Known missing gameplay chains in REV13 coverage. Any additional missing menu entry is a regression.
        var awaitingGameplay = new HashSet<string>(StringComparer.Ordinal)
            { "blackmail", "illiterate", "secret_admirer", "welfare_program", "working_pipes" };
        var missing = new List<string>();
        foreach (var entry in roster)
        {
            var type = entry.GetType();
            string id = (string)type.GetField("id").GetValue(entry);
            int extra = (int)type.GetField("maxSlot").GetValue(entry);
            if (!choices.Remove(id, out var definition))
            {
                missing.Add(id);
                if (!awaitingGameplay.Remove(id)) failures.Add($"Missing REV13 starting perk {id}");
                continue;
            }
            var option = definition.Starting;
            int cost = (int)type.GetField("cost").GetValue(entry);
            string disposition = type.GetField("type").GetValue(entry).ToString();
            if (option.Cost != cost || option.ExtraSlots != extra ||
                !string.Equals(option.Disposition.ToString(), disposition, StringComparison.OrdinalIgnoreCase))
                failures.Add($"{id}: REV13 cost/slots/type {cost}/{extra}/{disposition}, PO {option.Cost}/{option.ExtraSlots}/{option.Disposition}");
            long limit = draft.PerkLimit, points = draft.RemainingPoints;
            if (!draft.TryTogglePerk(definition.Id) || draft.PerkLimit != limit + extra || draft.RemainingPoints != points - cost ||
                !draft.TryTogglePerk(definition.Id) || draft.PerkLimit != limit || draft.RemainingPoints != points)
                failures.Add($"{id}: selecting and removing the starting perk did not apply and reverse its slot and point costs");
            if (extra > 0)
            {
                var full = new ProbablyOverhaul.NewGame.NewGameSetup(content.NewGame, content.Perks, false);
                full.TrySelectScenario(draft.Scenario.Id);
                full.TryTogglePerk(definition.Id);
                foreach (var other in content.Perks.Definitions.Where(p => p.Starting?.Cost <= 0 && p.Starting.ExtraSlots == 0))
                {
                    if (full.SelectedPerks.Count == limit + extra) break;
                    full.TryTogglePerk(other.Id);
                }
                if (full.SelectedPerks.Count != limit + extra || !full.CanContinueFromPerks ||
                    !full.TryTogglePerk(definition.Id) || full.CanContinueFromPerks ||
                    !full.TryTogglePerk(definition.Id) || !full.CanContinueFromPerks)
                    failures.Add($"{id}: a full expanded selection must be valid only while the extra slots are available");
            }
        }
        foreach (var id in choices.Keys) failures.Add($"PO exposes a starting perk absent from the REV13 menu: {id}");
        foreach (var id in awaitingGameplay) failures.Add($"Remove resolved starting perk gap from the audit: {id}");
        if (missing.Count != 0) Console.WriteLine("REV13 starting perks awaiting restoration: " + string.Join(", ", missing));
    }

    internal static void Verify(ContentRegistration content, string locale, JObject table, JObject english, JObject supplements, JObject openingBindings, List<string> failures)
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

        // Normal inventory exports only instantiate the unprocessed crop. Exercise each harvest
        // size and the neutralizer, then compare the actual instance text with REV13's two fields.
        string CropText(string key) => (string)table["Item:" + key] ?? (string)english["Item:" + key]
            ?? throw new InvalidDataException("Missing native crop text " + key);
        foreach (var size in new[] { ProbablyOverhaul.Agriculture.ProduceSize.Small,
                     ProbablyOverhaul.Agriculture.ProduceSize.Normal, ProbablyOverhaul.Agriculture.ProduceSize.Large })
        {
            using var mushroom = content.ItemFactory.Create(ResourceId.Parse("ps::item/dream_cap"));
            mushroom.Get<ProbablyOverhaul.Agriculture.ISizedProduce>().SetSize(size);
            if (mushroom.Description != CropText("item_dream_cap_desc")) failures.Add($"{locale}: {size} dream cap description");
            mushroom.Get<ProbablyOverhaul.Agriculture.IMealCap>().MakeEdible();
            if (mushroom.Description != CropText("item_meal_cap_desc")) failures.Add($"{locale}: {size} meal cap description");
        }

        var visitorNames = new Dictionary<string,string>(StringComparer.Ordinal);
        // Use the shipped declaration as the oracle. Multiple targets and the native field must all survive.
        using var reader = new StreamReader(content.Assets.OpenRead(GameDataFiles.NativeTextMap));
        reader.ReadLine();
        while (reader.ReadLine() is string line)
        {
            var columns = line.Split('\t');
            const string prefix = "probablystolen::localization/";
            string nativeKey = columns[0].Substring(prefix.Length);
            if (nativeKey.StartsWith("ClientName:", StringComparison.Ordinal) &&
                columns[1].StartsWith("probablystolen::customer/", StringComparison.Ordinal) &&
                columns[1].EndsWith(":name", StringComparison.Ordinal))
                visitorNames.Add(columns[1].Substring(0, columns[1].Length - ":name".Length), nativeKey);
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
        foreach (var visitor in content.Shop.Customers)
        {
            if (!visitorNames.TryGetValue(visitor.Id.FullId, out var key))
            {
                failures.Add($"{locale} {visitor.Id}: no REV13 visitor display name mapping");
                continue;
            }
            string Native(string source, string field) => Read(source + ":" + field) ?? (string)english[source + ":" + field];
            string expected = Read(key) ?? (string)english[key];
            string displayed = visitor.LocalizedName?.ResolveIn(content.Texts, Native);
            if (string.IsNullOrWhiteSpace(expected) || displayed != expected)
                failures.Add($"{locale} {visitor.Id}: tablet expected '{expected}' ({key}), got '{displayed}'");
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
                string template = (string)table[input] ?? (string)supplements[perk.Starting.Description.LocalKey] ??
                    (string)english[input] ?? throw new InvalidDataException(input);
                var args = (object[])argumentsFor.Invoke(nativePerk, null);
                string expected = PerkDescription(content.Texts.Culture, template, args);
                string actual = perk.Starting.DisplayDescription;
                if (actual != expected || Regex.IsMatch(actual ?? "", @"\{\d+(?=[,:}])"))
                    failures.Add($"{locale} {perk.Id}: expected '{expected}', got '{actual}'");
            }
            catch (FormatException error) { failures.Add($"{locale} {perk.Id}: {error.Message}"); }
        }
    }

    internal static void VerifyVisitorAliases(ProbablyOverhaul.Shop.ShopSession shop, IReadOnlyDictionary<string,JObject> languages)
    {
        string original = shop.Texts.Locale;
        try
        {
            void CheckVisit(string customer, string field, int variant, string expected)
            {
                var id = new ResourceId("ps","customer",customer);
                using var visit = new ProbablyOverhaul.Shop.ShopVisit(id, new JObject { [field] = variant });
                if (!shop.Catalog.TryGetCustomer(id,out var definition)) throw new InvalidDataException(id.FullId);
                visit.Prepare(shop, definition);
                foreach (var (locale,native) in languages)
                {
                    shop.Texts.SetLocale(locale);
                    string Translate(string table,string entry) => (string)native[table + ":" + entry] ?? (string)languages["en"][table + ":" + entry];
                    string shown = visit.DisplayName?.ResolveIn(shop.Texts,Translate);
                    if (shown != Translate("ClientName",expected))
                        throw new InvalidDataException($"{locale} {customer} {field}={variant}: expected {expected}, got '{shown}'");
                }
            }
            string[] inspectors = { "name_security_inspector","name_shady_security_inspector","name_lazy_security_inspector" };
            string[] factions = { "name_upper_level_citizen","name_thief","name_lower_levels_citizen" };
            for (int index = 0; index < 3; index++)
            {
                CheckVisit("securityInspector", "personality", index, inspectors[index]);
                CheckVisit("aug_med", "faction", index, factions[index]);
                CheckVisit("aug_material", "faction", index, factions[index]);
            }
        }
        finally { shop.Texts.SetLocale(original); }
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
