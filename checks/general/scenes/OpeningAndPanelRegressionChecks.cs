using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using UnityEngine;

internal static class OpeningAndPanelRegressionChecks
{
    private static readonly ResourceId SyntheticDefaultScenario = ResourceId.Parse("synthetic::scenario/default_kit");
    private static readonly ResourceId SyntheticOptOutScenario = ResourceId.Parse("synthetic::scenario/empty_kit");

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Regression check failed: " + label);
    }

    internal static void Run(EventBus bus)
    {
        CheckExternalScenarioOpeningKit(bus);
        CheckEmptyCommandsOmittedFromMachineSection();
        CheckReputationTitleColorParsing();
        CheckVanillaMapNoteEntry();
        BarterAndOutputDragRegressionChecks.Run(bus);
        Console.WriteLine("OPENING & PANEL REGRESSION PASS external scenario kit, empty IItemCommands, faction title colors, interface/shop:note.");
    }

    private static void CheckExternalScenarioOpeningKit(EventBus bus)
    {
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(), new SyntheticScenarioMod() });

        bool Has(ShopSession shop, ShopArea area, string itemId) =>
            shop.GetGrid(area).Placed.Any(p => p.Item.Definition.Id.Equals(new ResourceId("ps", "item", itemId)));

        GameRun Start(ResourceId scenario, bool skipIntro)
        {
            var setup = new NewGameSetup(content.NewGame, content.Perks, false);
            Check(setup.TrySelectScenario(scenario), "select scenario " + scenario);
            setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
            setup.TrySetSkipIntro(skipIntro);
            return GameRun.Create(setup.CreateRequest(), content);
        }

        using (var introRun = Start(SyntheticDefaultScenario, false))
        {
            Check(Has(introRun.Shop, ShopArea.Dossier, "mentor_contract"), "external scenario receives mentor_contract without skipIntro");
            Check(Has(introRun.Shop, ShopArea.CassetteStorage, "cassette3d"), "external scenario receives standard tapes");
        }

        using (var skipRun = Start(SyntheticDefaultScenario, true))
        {
            Check(Has(skipRun.Shop, ShopArea.Dossier, "mentor_contract"), "external skipIntro receives mentor_contract");
            Check(Has(skipRun.Shop, ShopArea.Dossier, "joe_card"), "external skipIntro receives joe_card");
            Check(Has(skipRun.Shop, ShopArea.Dossier, "intel_sec"), "external skipIntro receives intel_sec");
            Check(Has(skipRun.Shop, ShopArea.Dossier, "tutorial_book"), "external skipIntro receives tutorial_book");
            Check(Has(skipRun.Shop, ShopArea.Dossier, "cigarette_guide"), "external skipIntro receives cigarette_guide");
            Check(Has(skipRun.Shop, ShopArea.Storage, "magnifier"), "external skipIntro receives magnifier");
            Check(Has(skipRun.Shop, ShopArea.CassetteStorage, "cassette6d"), "external skipIntro receives cassette6d");
        }

        using (var optOut = Start(SyntheticOptOutScenario, true))
        {
            Check(!optOut.Shop.GetGrid(ShopArea.Dossier).Placed.Any(), "opt-out scenario receives empty dossier");
            Check(!optOut.Shop.GetGrid(ShopArea.CassetteStorage).Placed.Any(), "opt-out scenario receives no tapes");
            Check(!Has(optOut.Shop, ShopArea.Storage, "magnifier"), "opt-out scenario receives no starter tools");
            Check(optOut.Player.Get<ProbablyOverhaul.Story.StoryFlags>().Get<bool>(ProbablyOverhaul.Story.Content.ShopStoryContent.StampsIntroduced),
                "opt-out skipIntro scenario preserves StampsIntroduced progression flag");
        }

        using (var rockBottom = Start(ResourceId.Parse("ps::scenario/rock_bottom"), true))
        {
            Check(Has(rockBottom.Shop, ShopArea.Dossier, "mentor_contract"), "rock_bottom keeps mentor_contract");
            Check(Has(rockBottom.Shop, ShopArea.Dossier, "tutorial_book"), "rock_bottom keeps tutorial_book");
            Check(!Has(rockBottom.Shop, ShopArea.Storage, "magnifier"), "rock_bottom skips starter supplies");
            Check(!rockBottom.Shop.GetGrid(ShopArea.CassetteStorage).Placed.Any(), "rock_bottom skips starter tapes");
        }
    }

    private static void CheckEmptyCommandsOmittedFromMachineSection()
    {
        var panel = new StubMachinePanel(4);
        var withoutCommands = MachineSection.Standard(panel, null);
        var withEmptyCommands = MachineSection.Standard(panel, new StubCommands(0));
        var withOneCommand = MachineSection.Standard(panel, new StubCommands(1));
        Check(withoutCommands.Length == 4, "null commands yields section count only");
        Check(withEmptyCommands.Length == 4, "zero-count IItemCommands must not append blank action section");
        Check(withOneCommand.Length == 5, "non-empty IItemCommands appends action section");
    }

    private static void CheckReputationTitleColorParsing()
    {
        static bool Close(Color a, Color b) =>
            Math.Abs(a.r - b.r) < 0.005f && Math.Abs(a.g - b.g) < 0.005f &&
            Math.Abs(a.b - b.b) < 0.005f && Math.Abs(a.a - b.a) < 0.005f;

        var fallback = ShopReputationWindow.DefaultTitleColor;
        Check(Close(ShopReputationWindow.ResolveTitleColor("98454D"), new Color(0x98 / 255f, 0x45 / 255f, 0x4D / 255f, 1f)), "bare 6-digit hex");
        Check(Close(ShopReputationWindow.ResolveTitleColor("#98454D"), new Color(0x98 / 255f, 0x45 / 255f, 0x4D / 255f, 1f)), "prefixed #RRGGBB hex");
        Check(Close(ShopReputationWindow.ResolveTitleColor("  #4f7a78  "), new Color(0x4F / 255f, 0x7A / 255f, 0x78 / 255f, 1f)), "trimmed lowercase hex");
        Check(Close(ShopReputationWindow.ResolveTitleColor("#f0a"), new Color(1f, 0f, 0xAA / 255f, 1f)), "3-digit shorthand hex");
        Check(Close(ShopReputationWindow.ResolveTitleColor(null), fallback), "null color uses dark ink fallback");
        Check(Close(ShopReputationWindow.ResolveTitleColor(""), fallback), "empty color uses dark ink fallback");
        Check(Close(ShopReputationWindow.ResolveTitleColor("##98454D"), fallback), "double hash uses dark ink fallback");
        Check(Close(ShopReputationWindow.ResolveTitleColor("invalid"), fallback), "malformed color uses dark ink fallback");
    }

    private static void CheckVanillaMapNoteEntry()
    {
        string mapPath = Path.Combine("assets", "i18n", "vanilla-map.tsv");
        Check(File.Exists(mapPath), "vanilla-map.tsv exists");
        bool hasNote = File.ReadLines(mapPath).Any(line =>
            line.EndsWith("\tprobablystolen::interface/shop:note", StringComparison.Ordinal));
        Check(hasNote, "probablystolen::interface/shop:note mapping present");
    }

    private sealed class SyntheticScenarioMod : ContentMod
    {
        internal SyntheticScenarioMod() : base("synthetic") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.StartingScenarios, writer =>
            {
                writer.Register(new StartingScenarioDefinition(SyntheticDefaultScenario));
                writer.Register(new StartingScenarioDefinition(SyntheticOptOutScenario)
                {
                    IncludeStandardDossier = false,
                    IncludeStandardSupplies = false
                });
            });
        }
    }

    private sealed class StubMachinePanel : IMachineInventoryPanel
    {
        public int SectionCount { get; }
        public int Revision => 0;
        internal StubMachinePanel(int sections) => SectionCount = sections;
        public SlotGrid Region(int section) => new(section, 1, 1);
        public int VisibleWidth(int section) => 1;
        public string SectionTitleKey(int section) => "s" + section;
        public ShopSpriteReference SocketBackdrop(int section) => null;
        public ShopSpriteReference HeaderIcon(int section) => null;
        public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) { placement = default; return false; }
    }

    private sealed class StubCommands : IItemCommands
    {
        public int Count { get; }
        internal StubCommands(int count) => Count = count;
        public string Label(int index) => "Run";
        public string LabelKey(int index) => null;
        public bool CanExecute(int index) => true;
        public bool Execute(int index) => true;
    }
}
