using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity;

internal static class PanelInputChecks
{
    internal static void VerifyEstimates(string path)
    {
        var panel = JObject.Parse(File.ReadAllText(path));
        foreach (var button in panel["estimateSteps"])
        {
            int expected = (int)button["nativeDelta"];
            if (!VanillaInspectionArtwork.TryReadEstimateStep((string)button["caption"],out int actual) || actual != expected ||
                !InspectionWindow.TryStepEstimate("305",actual,out int next) || next != 305 + expected)
                throw new InvalidOperationException($"Appraisal button {button["object"]} must apply its native callback amount {expected}.");
        }
        if (InspectionWindow.TryStepEstimate("",100,out _) || InspectionWindow.TryStepEstimate("-",-100,out _))
            throw new InvalidOperationException("An empty or partially typed appraisal is not a starting amount.");
    }

    internal static void VerifyCalendar(ContentRegistration content,JObject locale,JObject english,JObject supplements)
    {
        string Native(string key,string supplementalField = null)
        {
            var value = (string)locale[key];
            if (string.IsNullOrEmpty(value) && supplementalField != null) value = (string)supplements[supplementalField];
            return !string.IsNullOrEmpty(value) ? value : (string)english[key] ?? throw new InvalidDataException(key);
        }
        string Category(string id) => Native("Mechanic:type_" + id,"category/" + id + ":name");
        string Effects(string id) => content.Shop.Results.Get(BuiltInFlows.MarketEvents).Single(e => e.Id.Id == id).CalendarDetail();
        void Expect(string id,string expected)
        {
            var actual = Effects(id);
            if (actual != expected) throw new InvalidOperationException($"{content.Texts.Locale} calendar {id}: {actual} != {expected}");
        }
        // REV13 OperationListLL.Riot(), OperationListRev and EventListNormal.CreateMeteorShower()
        // contribute these NegociationData entries in this order to StoreEvent.GetEventPriceEffect().
        Expect("ll_riot","+30% " + Category("food") + "\n+50% " + Category("weapon") + "\n+50% " + Category("ammunition") + "\n");
        Expect("rev_raid_upper_level","-30% " + Category("household_good") + "\n");
        Expect("meteor_shower","+50% " + Category("material") + "\n");
        Expect("evidence_locker_break_in","");
        foreach (var (id,r,g,b) in new[] { ("ll_riot",156,55,56), ("rev_raid_upper_level",92,111,70),
            ("evidence_locker_break_in",204,119,85) })
        {
            var color = ShopCalendarWindow.MarketColor(content.Shop.Results.Get(BuiltInFlows.MarketEvents).Single(e => e.Id.Id == id).PriceDirection);
            if (color.r != r || color.g != g || color.b != b)
                throw new InvalidOperationException($"{id}: event band does not match REV13 CalendarEventElement.HandleColor.");
        }

        string points = Native("PerkTable:perk_points","interface/calendar:perk_points");
        var pointsLabel = content.Texts.Bind(new ResourceId("ps","interface","calendar"),"perk_points").Value;
        foreach (var perk in content.Perks.Definitions.Where(p => p.Id.Source == ResourceId.VanillaSource && p.Starting != null))
        {
            var option = perk.Starting;
            string expected = Native("PerkTable:perk_" + perk.Id.Id + "_name",perk.Id.LocalId + ":title") + "\n" + option.DisplayDescription +
                "\n" + option.Cost + " " + points;
            if (ShopCalendarWindow.PerkHint(perk,pointsLabel) != expected)
                throw new InvalidOperationException($"{content.Texts.Locale}: incomplete active calendar perk tooltip for {perk.Id}");
        }
    }
}
