using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class OutingTextChecks
{
    internal static void Verify(GameRun run, ContentRegistration content, IReadOnlyDictionary<string, JObject> languages)
    {
        var shop = run.Shop;
        var dump = ResourceId.Parse("ps::outside_destination/dumping_ground");
        foreach (var day in new[] { 2, 3, 4, 10 })
        {
            run.SetDay(day);
            var fresh = run.Shop.GetMarket().ActiveOutings(shop, dump).Any(e => e.Id.Id == "fresh_dump");
            if (fresh != (day % 7 == (int)DayOfWeek.Wednesday))
                throw new InvalidOperationException("Unexpected fresh dump availability on day " + day);
        }
        var events = shop.Catalog.Results.Get(BuiltInFlows.OutingEvents);
        foreach (var (locale, native) in languages)
        {
            content.Texts.SetLocale(locale);
            string Mechanic(string key) => (string)native["Mechanic:" + key] ?? (string)languages["en"]["Mechanic:" + key]
                ?? throw new InvalidOperationException("Missing native mechanic text " + key);
            void Match(string actual, string expected)
            {
                if (actual != expected) throw new InvalidOperationException($"{locale} outing text: expected {expected}, got {actual}");
            }
            // Original text fields and arguments from VanillaAfterhourEvents.Register.
            void Event(string id, string nativeId, bool description, params (string Field, int? Value)[] effects)
            {
                var evt = events[ResourceId.Parse("ps::outing_event/" + id)];
                Match(evt.Title.ResolveIn(content.Texts, shop.Text), Mechanic("mech_afterhour_event_" + nativeId + "_title"));
                if (description)
                    Match(evt.Description.ResolveIn(content.Texts, shop.Text), Mechanic("mech_afterhour_event_" + nativeId + "_desc"));
                if (evt.Details.Count != effects.Length) throw new InvalidOperationException(id + " effect count");
                for (int i = 0; i < effects.Length; i++)
                {
                    var (field, value) = effects[i];
                    string expected = Mechanic("mech_afterhour_effect_" + field);
                    if (value.HasValue) expected = expected.Contains(":plural:", StringComparison.Ordinal)
                        ? UnityEngine.Localization.SmartFormat.Smart.Format(content.Texts.Culture, expected, value.Value)
                        : string.Format(content.Texts.Culture, expected, value.Value);
                    Match(evt.Details[i].Text.ResolveIn(content.Texts, shop.Text), expected);
                }
            }
            Event("fresh_dump", "fresh_dump", true, ("junk_less", 50), ("injury_more", 25));
            Event("georgio_assistance", "georgio", true, ("no_injuries", null), ("extra_attempts", 5));
            Event("jackson_closed", "jackson_closed", true);
            Event("special_stock", "special_stock", false, ("rare_stock", null), ("prices_higher", 150));
            Event("jackson_discount", "discount", false, ("prices_lower", 10));
            Event("commissary_burglary", "burglary", true, ("reduced_stock", null));
            Event("fresh_restock", "fresh_restock", false, ("restock_percent", 35));
        }
        content.Texts.SetLocale("en");
        Console.WriteLine($"Transit cards: all seven events matched REV13 in {languages.Count} locales, including the Wednesday dump and the following day.");
    }
}
