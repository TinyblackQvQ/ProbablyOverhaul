using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.NewGame;

public static class RunSave
{
    public static void Save(this RunSaveLibrary library, Guid slot, GameRun run, string version, string locale, int keep) =>
        Save(library, slot, run, version, locale, keep, null, null);

    public static void Save(this RunSaveLibrary library, Guid slot, GameRun run, string version, string locale, int keep,
        string frameworkVersion, IReadOnlyList<SavedModEntry> mods)
    {
        if (run == null) throw new ArgumentNullException(nameof(run));
        var snapshot = run.SaveData();
        library.Save(slot, snapshot, (int)snapshot["day"], PlayerWallet.ReadSavedBalance((JObject)snapshot["player"]), run.Get<RunOpening>().Scenario.Id, version, locale, keep,
            frameworkVersion, mods);
    }
}
