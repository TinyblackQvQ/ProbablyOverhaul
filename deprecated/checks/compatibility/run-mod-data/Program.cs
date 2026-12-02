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
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class Program
{
    private static void Check(bool ok, string operation)
    {
        if (!ok) throw new Exception(operation);
    }

    private static JArray Exercise()
    {
        ModHelper.SetModData("store", "text", null);
        ModHelper.SetModDataInt("store", "int", -14);
        ModHelper.SetModDataFloat("store", "float", 1.125f);
        ModHelper.SetModDataBool("store", "bool", true);
        ModHelper.SetModData("other", "text", "leave alone");
        var results = new JArray(ModHelper.GetModData("store", "text"), ModHelper.GetModData("store", "absent", "?"),
            ModHelper.GetModDataInt("store", "int"), ModHelper.GetModDataFloat("store", "float"),
            ModHelper.GetModDataBool("store", "bool"), ModHelper.GetModDataInt("store", "bool", 42),
            ModHelper.HasModData("store", "text"), new JArray(ModHelper.GetModDataKeys("store")),
            ModHelper.RemoveModData("store", "int"), ModHelper.ClearModData("store"),
            ModHelper.GetModData("other", "text"));
        return results;
    }

    private static void Main()
    {
        // Only supply the singleton normally constructed by Unity. A calls the original ModHelper methods.
        var singleton = AccessTools.Field(typeof(PlayerStore), "instance");
        var original = singleton.GetValue(null);
        var native = (PlayerStore)FormatterServices.GetUninitializedObject(typeof(PlayerStore));
        native.modData = new Dictionary<string, string>();
        singleton.SetValue(null, native);
        try
        {
            var expected = Exercise();
            native.modData.Clear();
            native.modData.Add("native:only", "menu");
            using var events = new EventBus(error => throw error);
            var content = new ContentRegistration(new ItemRegistry(), events);
            content.Load(new[] { new BaseGameContent(liquidSprites: content.Assets) });
            var setup = new NewGameSetup(content.NewGame, content.Perks, false);
            setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
            setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
            ShopSession Attach(GameRun run, VanillaRunModData data)
            {
                var shop = ShopSession.ForRun(run, content, ShopSession.StoreScene);
                shop.Set(data);
                return shop;
            }

            JObject first, second;
            using (var store = VanillaRunModData.Open())
            using (var run = GameRun.Create(setup.CreateRequest(), content, r => Attach(r, store)))
            {
                Check(!ModHelper.HasModData("native", "only"), "PO read the native singleton.");
                Check(JToken.DeepEquals(expected, Exercise()), "ModHelper differs from REV13.");
                ModHelper.SetModDataInt("store", "day", 1);
                first = run.SaveData();
                ModHelper.SetModDataInt("store", "day", 2);
                second = run.SaveData();
            }
            using (var store = VanillaRunModData.Open())
            using (GameRun.Create(setup.CreateRequest(), content, r => Attach(r, store)))
                Check(!ModHelper.HasModData("store", "day"), "A new slot inherited another slot's data.");
            void Load(JObject snapshot, int day)
            {
                using var store = VanillaRunModData.Open();
                using var run = GameRun.Restore(snapshot, content, r => Attach(r, store));
                Check(ModHelper.GetModDataInt("store", "day") == day &&
                    ModHelper.GetModData("other", "text") == "leave alone", "Wrong run revision.");
            }
            Load(second, 2);
            Load(first, 1);
            Check(native.modData.Count == 1 && ModHelper.GetModData("native", "only") == "menu", "Menu state was modified.");
            Console.WriteLine("PASS REV13 ModHelper data A/B, new run isolation and two snapshot revisions.");
        }
        finally { singleton.SetValue(null, original); }
    }
}
