using System;

namespace ProbablyOverhaul.NewGame;

public static class RunSave
{
    public static void Save(this RunSaveLibrary library, Guid slot, GameRun run, string version, string locale, int keep)
    {
        if (run == null) throw new ArgumentNullException(nameof(run));
        var snapshot = run.SaveData();
        library.Save(slot, snapshot, (int)snapshot["day"], (long)snapshot["player"]["credits"], run.Scenario.Id, version, locale, keep);
    }
}
