using ProbablyOverhaul.Players;
// TEMP-PARITY: REV13 SaveFiles.RotateIntoHistory, DuplicateSlot and PlayerStore.LoadGame.
using System;
using System.IO;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;

internal static class RunSaveLibraryChecks
{
    internal static void Run(ContentRegistration content)
    {
        string directory = Path.Combine(Path.GetTempPath(), "ProbablyOverhaul-save-" + Guid.NewGuid().ToString("N"));
        try
        {
            int cleanupFailures = 0;
            var saves = new RunSaveLibrary(directory, _ => cleanupFailures++);
            var slot = Guid.NewGuid();
            var setup = new NewGameSetup(content.NewGame, content.Perks, false);
            setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
            setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
            using var run = GameRun.Create(setup.CreateRequest(), content);
            for (int day = 1; day <= 4; day++)
            {
                run.SetDay(day);
                run.Player.Get<IPlayerWallet>().SetBalance(day * 100);
                saves.Save(slot, run, "100-Rev13", day < 3 ? "en" : "zh", 3);
            }

            RunSaveSlot Read(Guid id) => saves.ListSlots().Single(s => s.Id == id);
            var original = Read(slot);
            Check(original.Revisions.Select(r => r.Day).SequenceEqual(new[] { 4, 3, 2 }) &&
                original.Revisions.All(r => r.Locale == "en" && r.Credits == r.Day * 100), "latest plus two prior saves with the opening locale");

            const string name = "2026-11-30T18:30:00Z";
            saves.Rename(slot, " " + name + " ");
            Check(Read(slot).Name == name, "literal slot name survived serialization");
            Guid copy = saves.Duplicate(slot, name + " (copy)");
            var copied = Read(copy);
            Check(copied.Name == name + " (copy)" && copied.Revisions.Select(r => r.Id).SequenceEqual(original.Revisions.Select(r => r.Id)),
                "duplicate contains the entire timeline");

            using var earlier = GameRun.Restore(saves.Load(slot, original.Revisions[2].Id), content);
            Check(earlier.Day == 2 && earlier.Player.Get<IPlayerWallet>().Balance == 200 && Read(slot).Latest.Id == original.Latest.Id,
                "reading an earlier save leaves the current version in place");
            earlier.Player.Get<IPlayerWallet>().Add(1);
            saves.Save(slot, earlier, "100-Rev13", "zh", 3);
            var branched = Read(slot);
            Check(branched.Revisions.Select(r => r.Credits).SequenceEqual(new long[] { 201, 400, 300 }) &&
                branched.Revisions[1].Id == original.Latest.Id, "saving a replayed day rotates the former latest into history");

            // A second library user holding the mutation lock cannot expose half a rename or delete.
            using (var busy = new FileStream(Path.Combine(directory, "library.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                ExpectIo(() => saves.Rename(slot, "Busy"));
                ExpectIo(() => saves.Delete(slot));
                Check(Read(slot).Name == name, "browsing keeps the committed preview during a competing operation");
            }

            if (Path.DirectorySeparatorChar == '\\')
            {
                string folder = Path.Combine(directory, slot.ToString("N"));
                using (var manifest = File.Open(Path.Combine(folder, "slot.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
                    ExpectIo(() => saves.Save(slot, run, "100-Rev13", "en", 1));
                Check(Read(slot).Latest.Id == branched.Latest.Id &&
                    Directory.GetFiles(folder, "*.json").Length == 4, "failed atomic publication keeps all three earlier versions");

                string expired = Path.Combine(folder, branched.Latest.Id.ToString("N") + ".json");
                using (var busy = File.Open(expired, FileMode.Open, FileAccess.Read, FileShare.Read))
                    saves.Save(slot, run, "100-Rev13", "en", 1);
                Check(Read(slot).Revisions.Count == 1 && cleanupFailures > 0, "cleanup failure leaves the new save committed");
                saves.Save(slot, run, "100-Rev13", "en", 1);
                Check(!File.Exists(expired), "retry collects the expired revision after the file is released");
            }

            saves.Delete(slot);
            var remaining = saves.ListSlots().Single();
            Check(remaining.Id == copy && remaining.Revisions.Count == 3, "deleting the original leaves the duplicate intact");
            foreach (var revision in remaining.Revisions)
            {
                using var restored = GameRun.Restore(saves.Load(copy, revision.Id), content);
                Check(restored.Day == revision.Day && restored.Player.Get<IPlayerWallet>().Balance == revision.Credits, "copied history loads the displayed progress");
            }
            saves.Rename(copy, "   ");
            Check(Read(copy).Name == null, "clearing a title restores the scenario name");
            Console.WriteLine("REV13 save slots: history rotation, earlier-day play, independent copy, rename, delete and file-lock handling passed.");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    private static void Check(bool condition, string behavior)
    {
        if (!condition) throw new InvalidOperationException(behavior);
    }
    private static void ExpectIo(Action operation)
    {
        try { operation(); }
        catch (IOException) { return; }
        throw new InvalidOperationException("The competing write was allowed.");
    }
}
