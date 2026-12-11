using System;
using System.Linq;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;

internal static class SaveEnvironmentChecks
{
    internal static void Run()
    {
        if (SaveCompatibility.CompareGameVersions("VERSION 100-Rev16", "VERSION 100-Rev13") != VersionRelation.Downgrade ||
            SaveCompatibility.CompareGameVersions("VERSION 100-Rev13", "VERSION 100-Rev16") != VersionRelation.Upgrade ||
            SaveCompatibility.CompareGameVersions("VERSION 100-Rev16", "VERSION 101-Rev2") != VersionRelation.Upgrade ||
            SaveCompatibility.CompareGameVersions("100-Rev13", "VERSION 100-Rev13") != VersionRelation.Equal ||
            SaveCompatibility.CompareGameVersions("1.0.2", "1.0.10") != VersionRelation.Upgrade ||
            SaveCompatibility.CompareGameVersions("1.1.0-rev1", "1.0.0-rev13") != VersionRelation.Downgrade ||
            SaveCompatibility.CompareGameVersions("custom-a", "custom-b") != VersionRelation.Different ||
            SaveCompatibility.CompareGameVersions(null, "VERSION 100-Rev13") != VersionRelation.Unknown)
            throw new Exception("SaveCompatibility.CompareGameVersions failed.");
        if (SaveCompatibility.CompareSemVer("0.1.0+stable.100-rev13", "0.1.0+beta.100-rev16") != VersionRelation.Equal ||
            SaveCompatibility.CompareSemVer("0.2.0", "0.2.0-beta.1") != VersionRelation.Downgrade ||
            SaveCompatibility.CompareSemVer("0.2.0-beta.2", "0.2.0-beta.10") != VersionRelation.Upgrade ||
            SaveCompatibility.CompareSemVer("0.2.0-nightly.20261209", "0.2.0-nightly.20261208") != VersionRelation.Downgrade ||
            SaveCompatibility.CompareSemVer("0.1.2-hotfix.4", "0.1.2-hotfix.5") != VersionRelation.Upgrade ||
            SaveCompatibility.CompareSemVer("", "0.1.0") != VersionRelation.Unknown)
            throw new Exception("SaveCompatibility.CompareSemVer failed.");
        string saveDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "po-save-compat-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lib = new RunSaveLibrary(saveDir);
            var legacySlot = Guid.NewGuid();
            var modernSlot = Guid.NewGuid();
            var scenario = ResourceId.Parse("ps::scenario/apprentice");
            lib.Save(legacySlot, new Newtonsoft.Json.Linq.JObject { ["day"] = 1 }, 1, 100, scenario, "VERSION 100-Rev16", "zh-CN", 2);
            var currentRev16 = new SaveEnvironment("VERSION 100-Rev16", "0.2.0+beta.100-rev16",
                new[] { new SavedModEntry("mod.a", "Mod A", "1.0.0") });
            var legacyRev = lib.ListSlots().Single(s => s.Id == legacySlot).Latest;
            if (legacyRev.Mods != null || SaveCompatibility.Compare(legacyRev.Environment, currentRev16).Severity != SaveCompatibilitySeverity.Compatible)
                throw new Exception("Legacy save without poVersion/mods should remain compatible when game version matches.");
            var currentRev13 = new SaveEnvironment("VERSION 100-Rev13", "0.2.0+stable.100-rev13", Array.Empty<SavedModEntry>());
            if (SaveCompatibility.Compare(legacyRev.Environment, currentRev13).Severity != SaveCompatibilitySeverity.Danger)
                throw new Exception("Game version downgrade on legacy save must report Danger.");
            lib.Save(modernSlot, new Newtonsoft.Json.Linq.JObject { ["day"] = 2 }, 2, 250, scenario, "VERSION 100-Rev16", "zh-CN", 2,
                "0.2.0-beta.1+beta.100-rev16", new[]
                {
                    new SavedModEntry("mod.missing", "Missing Mod", "1.0.0"),
                    new SavedModEntry("mod.changed", "Old Name", "1.0.0"),
                    new SavedModEntry("mod.same", "Same", "2.0.0")
                });
            var modernRev = lib.ListSlots().Single(s => s.Id == modernSlot).Latest;
            var currentModern = new SaveEnvironment("VERSION 101-Rev2", "0.2.0+beta.101-rev2", new[]
            {
                new SavedModEntry("mod.changed", "New Name", "1.1.0"),
                new SavedModEntry("mod.same", "Same", "2.0.0"),
                new SavedModEntry("mod.added", "Added Mod", "0.5.0")
            });
            var diff = SaveCompatibility.Compare(modernRev.Environment, currentModern);
            if (diff.Severity != SaveCompatibilitySeverity.Notice ||
                diff.GameVersion != VersionRelation.Upgrade ||
                diff.FrameworkVersion != VersionRelation.Upgrade ||
                diff.MissingMods.Count != 1 || diff.MissingMods[0].Id != "mod.missing" ||
                diff.AddedMods.Count != 1 || diff.AddedMods[0].Id != "mod.added" ||
                diff.ChangedMods.Count != 1 || diff.ChangedMods[0].DisplayName != "New Name" || diff.ChangedMods[0].Relation != VersionRelation.Upgrade)
                throw new Exception("Modern save environment diff mismatch.");
            var emptyModsSlot = Guid.NewGuid();
            lib.Save(emptyModsSlot, new Newtonsoft.Json.Linq.JObject { ["day"] = 1 }, 1, 0, scenario, "VERSION 101-Rev2", "en", 1,
                "0.2.0", Array.Empty<SavedModEntry>());
            var emptyRev = lib.ListSlots().Single(s => s.Id == emptyModsSlot).Latest;
            if (emptyRev.Mods == null || emptyRev.Mods.Count != 0 ||
                SaveCompatibility.Compare(emptyRev.Environment, currentModern).AddedMods.Count != 3)
                throw new Exception("Recorded empty mod list must stay distinct from missing legacy metadata.");
            var metaA = new SaveEnvironment("VERSION 101-Rev2", "0.2.0", new[] { new SavedModEntry("mod.x", "X", "1.0.0+a") });
            var metaB = new SaveEnvironment("VERSION 101-Rev2", "0.2.0", new[] { new SavedModEntry("mod.x", "X", "1.0.0+b") });
            if (SaveCompatibility.Compare(metaA, metaB).Severity != SaveCompatibilitySeverity.Compatible)
                throw new Exception("Build-metadata-only mod version change must compare as Compatible.");
            var lower = new SaveEnvironment("101-Rev2", "0.2.0", new[] { new SavedModEntry("mod.x", "X", "1.0.0-rc.1") });
            var upper = new SaveEnvironment("101-Rev2", "0.2.0", new[] { new SavedModEntry("mod.x", "X", "1.0.0-RC.1") });
            var caseChange = SaveCompatibility.Compare(lower, upper);
            if (!caseChange.RequiresConfirmation || caseChange.ChangedMods.Single().Relation != VersionRelation.Downgrade)
                throw new Exception("Case-sensitive prerelease precedence must be reported for mods.");
        }
        finally
        {
            if (System.IO.Directory.Exists(saveDir)) System.IO.Directory.Delete(saveDir, true);
        }
    }
}
