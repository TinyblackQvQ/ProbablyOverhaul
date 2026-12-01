using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;

internal static class Program
{
    private static readonly ResourceId OtherLucky = new("addon", "perk", "lucky");
    private sealed class ExtraPerk : ContentMod
    {
        internal ExtraPerk() : base("addon") { }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnRegister(BuiltInFlows.Perks, writer => writer.Register(new PerkDefinition(OtherLucky)));
    }

    // Ordinary calls from the same caller on both sides, including after the caller has already run once.
    private static JObject Query() => new()
    {
        ["scenario"] = ModHelper.GetStartingScenarioId(),
        ["matches"] = new JArray(ModHelper.IsStartingScenario("apprentice"), ModHelper.IsStartingScenario("APPRENTICE"),
            ModHelper.IsStartingScenario(""), ModHelper.IsStartingScenario(null)),
        ["difficulty"] = ModHelper.GetDifficultyId(),
        ["active"] = new JArray(ModHelper.IsStartingPerkActive("lucky"), ModHelper.IsStartingPerkActive("unlucky"),
            ModHelper.IsStartingPerkActive(OtherLucky.FullId), ModHelper.IsStartingPerkActive(null)),
        ["perks"] = new JArray(ModHelper.GetStartingPerkIds()),
        ["rank"] = ModHelper.GetAppraiserRank(),
        ["location"] = ModHelper.GetCurrentAfterhourLocationId(),
        ["outside"] = ModHelper.IsOutsideStore()
    };

    private static void Compare(JObject expected, string step)
    {
        var actual = Query();
        if (!JToken.DeepEquals(actual, expected)) throw new Exception(step + "\nREV13 " + expected + "\nPO " + actual);
    }

    private static void Main()
    {
        var nativeField = AccessTools.Field(typeof(PlayerStore), "instance");
        var previousPlayer = nativeField.GetValue(null);
        var mapField = AccessTools.Field(typeof(MapUIManager), "<Instance>k__BackingField");
        var previousMap = mapField.GetValue(null);
        var locationField = AccessTools.Field(typeof(MapUIManager), "<Current>k__BackingField");
        var native = (PlayerStore)FormatterServices.GetUninitializedObject(typeof(PlayerStore));
        var map = (MapUIManager)FormatterServices.GetUninitializedObject(typeof(MapUIManager));
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(map, new IntPtr(1));
        try
        {
            nativeField.SetValue(null, native);
            mapField.SetValue(null, map);
            native.startScenarioId = "apprentice";
            native.difficultyId = "hard";
            native.startingPerks = new List<StartingPerk> { new() { id = "lucky" }, new() { id = OtherLucky.FullId } };
            var inside = Query();
            native.startingPerks.RemoveAt(0);
            native.startingPerks.Add(new StartingPerk { id = "unlucky" });
            native.appraiserLevel = 8;
            locationField.SetValue(map, new DumpingGroundLocation());
            var outside = Query();
            locationField.SetValue(map, null);
            var returned = Query();
            native.startScenarioId = "chemist";
            native.difficultyId = "cozy";
            native.appraiserLevel = 1;
            native.startingPerks.Clear();
            var otherSlot = Query();
            // Leave different native state underneath the adapter to detect leaks.
            using var events = new EventBus(error => throw error);
            var content = new ContentRegistration(new ItemRegistry(), events);
            content.Load(new ContentMod[] { new BaseGameContent(liquidSprites: content.Assets), new ExtraPerk() });
            var request = new NewGameRequest(content.NewGame.GetScenario(ResourceId.Parse("ps::scenario/apprentice")),
                content.NewGame.GetDifficulty(ResourceId.Parse("ps::difficulty/hard")),
                new[] { ResourceId.Parse("ps::perk/lucky"), OtherLucky }, true, false);
            VanillaRunQueries.Install();
            Compare(otherSlot, "Before opening a run");
            using var run = GameRun.Create(request, content);
            VanillaRunQueries.Select(run);
            Compare(inside, "Opening");
            ModHelper.GetStartingPerkIds().Clear();
            Compare(inside, "Caller-owned list");
            run.Player.TryRemovePerk(ResourceId.Parse("ps::perk/lucky"));
            run.Player.TryAddPerk(ResourceId.Parse("ps::perk/unlucky"));
            run.Player.Get<StoryFlags>().Set("appraisal.rank", 8);
            Compare(returned, "Live perk and rank changes");
            // Start the travel check after closing time, without playing through the unrelated visitor queue.
            var closed = run.SaveData();
            closed["shop"]["closedForDay"] = true;
            using var evening = GameRun.Restore(closed, content);
            VanillaRunQueries.Select(evening);
            if (!evening.Shop.TryTravelTo(ResourceId.Parse("ps::outside_destination/dumping_ground"))) throw new Exception("Travel failed.");
            Compare(outside, "At destination");
            using var restored = GameRun.Restore(evening.SaveData(), content);
            VanillaRunQueries.Select(restored);
            Compare(outside, "Restored outside");
            if (!restored.Shop.TryReturnFromOutside()) throw new Exception("Return failed.");
            Compare(returned, "Returned to shop");
            var secondRequest = new NewGameRequest(content.NewGame.GetScenario(ResourceId.Parse("ps::scenario/chemist")),
                content.NewGame.GetDifficulty(ResourceId.Parse("ps::difficulty/cozy")), Array.Empty<ResourceId>(), false, false);
            using var second = GameRun.Create(secondRequest, content);
            second.Player.Get<StoryFlags>().Set("appraisal.rank", 1);
            VanillaRunQueries.Select(second);
            Compare(otherSlot, "Different scenario and difficulty");
            VanillaRunQueries.Select(null);
            Compare(otherSlot, "After leaving the PO run");
            VanillaRunQueries.Uninstall();
            Compare(otherSlot, "After unload");
            Console.WriteLine("PASS REV13 run queries A/B, live changes, restored destination and unload.");
        }
        finally
        {
            VanillaRunQueries.Uninstall();
            mapField.SetValue(null, previousMap);
            nativeField.SetValue(null, previousPlayer);
        }
    }
}
