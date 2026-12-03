using ProbablyOverhaul.Shop;
// REV13 StoreEventManager.HandleNewEventNormale only gates random ordinary market events.
// StoreOperationManager can schedule faction operations during these same introduction days.
using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;

internal static class Rev13MarketChecks
{
    internal static void Run(ContentRegistration content)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        // Make a lower-level operation eligible while ordinary random events are still gated.
        run.Shop.GetMarket().Activity.Change(unrest: 80);
        for (int day = 1; day <= 5; day++)
        {
            run.SetDay(day);
            if (run.Shop.GetMarket().Entries.Any(e => !e.Definition.Cosmetic && e.Definition.Operation == null && e.Definition.DrawRandomly))
                throw new InvalidOperationException("REV13 tutorial generated an ordinary random market event on day " + day);
        }
        if (!run.Shop.GetMarket().Entries.Any(e => e.Definition.Operation?.Faction.Equals(ProbablyOverhaul.Shop.FactionRanks.Lower) == true &&
                e.Start >= 5 && e.Start <= 9))
            throw new InvalidOperationException("The tutorial blocked the lower-level operation from being scheduled four days ahead");
    }
}
