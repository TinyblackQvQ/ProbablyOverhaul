using ProbablyOverhaul.Shop;
// TEMP-PARITY: REV13 — the chemist opening schedules the cartel introduction first.
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

static class Program
{
    static void Main()
    {
        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new[] { new BaseGameContent(liquidSprites: content.Assets) });
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/chemist"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        setup.TrySetSkipIntro(false);
        using var run = GameRun.Create(setup.CreateRequest(), content);
        var runtime = new ItemRuntimeContext(events);
        RunSaveLibraryChecks.Run(content);
        Rev13ReviewChecks.Run(content, runtime);
        Rev13MarketChecks.Run(content);
        run.Mount(runtime);
        run.Shop.Mount(runtime);
        run.Shop.Get<ShopStorefront>().SetShutterOpen(true);
        if (!run.Shop.Get<ShopVisitQueue>().TryCallNext() || run.Shop.CurrentVisit?.Customer.Equals(ResourceId.Parse("ps::customer/cartelIntro")) != true)
            throw new InvalidOperationException("REV13 chemist day-one visitor differs.");
    }
}
