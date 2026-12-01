using System.Collections.Generic;
using HarmonyLib;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Serve legacy read-only queries from the run the installed shop is hosting.</summary>
internal static class VanillaRunQueries
{
    private const string PatchId = "tinyblack.probablyoverhaul.run-queries";
    private static Harmony patches;
    private static GameRun current;

    internal static void Install()
    {
        if (patches != null) return;
        patches = new Harmony(PatchId);
        try
        {
            Patch(nameof(ModHelper.GetStartingScenarioId), nameof(ScenarioId));
            Patch(nameof(ModHelper.GetDifficultyId), nameof(DifficultyId));
            Patch(nameof(ModHelper.IsStartingPerkActive), nameof(HasPerk));
            Patch(nameof(ModHelper.GetStartingPerkIds), nameof(PerkIds));
            Patch(nameof(ModHelper.GetAppraiserRank), nameof(AppraiserRank));
            Patch(nameof(ModHelper.GetCurrentAfterhourLocationId), nameof(LocationId));
            Patch(nameof(ModHelper.IsOutsideStore), nameof(IsOutside));
        }
        catch { Uninstall(); throw; }
    }

    private static void Patch(string method, string prefix) =>
        patches.Patch(AccessTools.Method(typeof(ModHelper), method), prefix: new HarmonyMethod(typeof(VanillaRunQueries), prefix));

    internal static void Select(GameRun run) => current = run;

    internal static void Uninstall()
    {
        current = null;
        patches?.UnpatchAll(PatchId);
        patches = null;
    }

    private static string NativeId(ResourceId id) => id.Source == ResourceId.VanillaSource ? id.Id : id.FullId;

    private static bool ScenarioId(ref string __result)
    {
        if (current == null) return true;
        __result = NativeId(current.Scenario.Id);
        return false;
    }

    private static bool DifficultyId(ref string __result)
    {
        if (current == null) return true;
        __result = NativeId(current.Difficulty.Id);
        return false;
    }

    private static bool HasPerk(string id, ref bool __result)
    {
        if (current == null) return true;
        var perks = current.Player.Perks;
        for (int i = 0; i < perks.Count; i++)
            if (NativeId(perks[i].Id) == id) { __result = true; return false; }
        __result = false;
        return false;
    }

    private static bool PerkIds(ref List<string> __result)
    {
        if (current == null) return true;
        var perks = current.Player.Perks;
        var ids = new List<string>(perks.Count);
        for (int i = 0; i < perks.Count; i++) ids.Add(NativeId(perks[i].Id));
        __result = ids;
        return false;
    }

    private static bool AppraiserRank(ref int __result)
    {
        if (current == null) return true;
        __result = AppraisalClient.Rank(current.Shop);
        return false;
    }

    private static bool LocationId(ref string __result)
    {
        if (current == null) return true;
        var location = current.Player.Get<PlayerOuting>().Destination;
        __result = location.HasValue ? NativeId(location.Value) : "";
        return false;
    }

    private static bool IsOutside(ref bool __result)
    {
        if (current == null) return true;
        __result = current.Shop.IsOutside;
        return false;
    }
}
