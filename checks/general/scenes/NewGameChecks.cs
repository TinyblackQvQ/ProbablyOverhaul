using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

static class NewGameChecks
{
    private static readonly ResourceId Apprentice = ResourceId.Parse("ps::scenario/apprentice");
    private static readonly ResourceId Skip = ResourceId.Parse("ps::scenario/skip");
    private static readonly ResourceId Hard = ResourceId.Parse("ps::difficulty/hard");
    private static readonly ResourceId Buff = ResourceId.Parse("ps::perk/buff");
    private static readonly ResourceId Exclusive = ResourceId.Parse("ps::perk/exclusive");
    private static readonly ResourceId Costly = ResourceId.Parse("ps::perk/costly");
    private static readonly ResourceId Faction = ResourceId.Parse("ps::faction/upper_level");

    internal static void Run()
    {
        using var bus = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var baseContent = new OpeningContent();
        content.Load(new[] { baseContent });

        var custom = new ContentRegistration(new ItemRegistry(),bus);
        var extension = new WaterOpeningMod(plan =>
        {
            plan.OnPostRegister(BuiltInFlows.StartingScenarios, w =>
            {
                w.SetStartingPerkBudget(2);
                w.SetStartingPerkLimit(2);
            });
            plan.OnRegister(BuiltInFlows.Perks,w => w.Register(new PerkDefinition(ResourceId.Parse("sample::perk/refund"),
                null,null,new StartingPerkOption(-1))));
        });
        custom.Load(new ContentMod[] { new OpeningContent(),extension });
        var customDraft = new NewGameSetup(custom.NewGame,custom.Perks,false);
        Check(customDraft.PerkLimit == 2 && new NewGameSetup(content.NewGame, content.Perks, false).PerkLimit == 4,
            "perk slots follow the published catalog for this draft");
        customDraft.TrySelectScenario(Apprentice); customDraft.SelectDifficulty(Hard);
        Check(customDraft.TryTogglePerk(Costly) && customDraft.RemainingPoints == -1 && !customDraft.CanContinueFromPerks,"registered budget blocks overspend");
        try { customDraft.CreateRequest(); throw new Exception("Over-budget request accepted"); } catch (InvalidOperationException) { }
        Check(customDraft.TryTogglePerk(ResourceId.Parse("sample::perk/refund")) && customDraft.RemainingPoints == 0 &&
            customDraft.CreateRequest().Perks.Count == 2 && content.NewGame.StartingPerkBudget == 3,"negative cost restores eligibility at the exact budget");

        var first = new NewGameSetup(content.NewGame, content.Perks, true);
        Check(!first.TrySelectScenario(Skip) && first.TrySelectScenario(Apprentice), "first run confirmation precedes selection");
        Check(!first.TryTogglePerk(Buff) && first.CanContinueFromPerks, "first-run perks are locked");
        Check(!first.TrySetSkipIntro(true) && first.TrySetSkipIntro(true, true), "confirm a first-run intro skip");

        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Check(setup.TrySelectScenario(Skip) && setup.SkipIntro && !setup.TrySetSkipIntro(false), "forced skip survives option actions");
        Check(setup.TryTogglePerk(Buff) && !setup.TryTogglePerk(Exclusive), "mutually exclusive choice is rejected");
        Check(setup.TryTogglePerk(Costly) && !setup.CanContinueFromPerks, "over-budget draft stays editable");
        Check(setup.TryTogglePerk(Costly) && setup.CanContinueFromPerks, "removing a perk restores eligibility");
        setup.SelectDifficulty(Hard);
        setup.Endless = true;
        var request = setup.CreateRequest();
        setup.TryTogglePerk(Buff);
        Check(request.Difficulty.Id.Equals(Hard) && request.Perks.Count == 1 && request.SkipIntro && request.Endless,
            "request is an independent snapshot of confirmed choices");

        var runtime = new ItemRuntimeContext(bus);
        using var run = GameRun.Create(request, content);
        var player = run.Player;
        Check(baseContent.ScenarioStarts == 1, "a starting scenario can initialize a new player");
        run.Mount(runtime);
        run.Mount(runtime);
        var reputation = player.Get<PlayerReputation>().ForFaction(Faction);
        reputation.Change(8);
        reputation.Change(-4);
        bus.Publish(new Pulse());
        Check(reputation.Amount == 17.5 && baseContent.Pulses == 1, "difficulty and perk modifiers apply once at mount");
        var otherFaction = player.Get<PlayerReputation>().ForFaction(ResourceId.Parse("ps::faction/other"));
        using (otherFaction.AddLossMultiplier(0.5)) otherFaction.Change(-8);
        Check(otherFaction.Amount == -5, "a faction loss multiplier combines with difficulty");
        otherFaction.Change(-4);
        Check(otherFaction.Amount == -10, "a bound loss multiplier can be removed");
        run.Unmount();
        bus.Publish(new Pulse());
        Check(baseContent.Pulses == 1, "unmount releases difficulty subscription");
        var saved = run.SaveData().ToString();
        using var restoredRun = GameRun.Restore(JObject.Parse(saved), content);
        Check(baseContent.ScenarioStarts == 1, "loading does not replay the starting scenario callback");
        Check(restoredRun.Get<RunOpening>().Scenario.Id.Equals(Skip) && restoredRun.Get<RunOpening>().Difficulty.Id.Equals(Hard) && restoredRun.Get<RunOpening>().SkipIntro && restoredRun.Get<RunOpening>().Endless,
            "loading preserves all confirmed opening choices");
        restoredRun.Mount(runtime);
        var restored = restoredRun.Player;
        var restoredReputation = restored.Get<PlayerReputation>().ForFaction(Faction);
        restoredReputation.Change(8);
        Check(restoredReputation.Amount == 25, "restored session binds difficulty without repeating the opening award");
        restoredRun.Unmount();
        restored.Mount(runtime);
        restoredReputation.Change(8);
        Check(restoredReputation.Amount == 35, "difficulty modifiers release with the binding");

        Check(restoredRun.Get<RunOpening>().StartingPerks.Count == 1 && restoredRun.Get<RunOpening>().StartingPerks[0].Equals(Buff),
            "the original selection is kept separately from current effects");
        Check(restored.Get<PlayerPerks>().TryRemove(Buff) && restored.Get<PlayerPerks>().TryAdd(Exclusive), "change acquired perks after starting");
        var changed = restoredRun.SaveData();
        using (var savedOpening = GameRun.Restore(changed, content))
            Check(savedOpening.Shop.Get<RunOpening>().StartingPerks.Count == 1 && savedOpening.Shop.Get<RunOpening>().StartingPerks[0].Equals(Buff),
                "summary keeps the original selection after live perk changes and a restore");
        changed.Remove("startingPerks");
        using (var oldOpening = GameRun.Restore(changed, content))
            Check(oldOpening.Shop.Get<RunOpening>().StartingPerks.Count == 0 && oldOpening.Player.Get<PlayerPerks>().TryRemove(Exclusive),
                "a save without an opening selection must not misreport a later perk as an original choice");
        CheckWaterOpening(bus);
        BaseOpeningChecks.Run(bus);
        OpeningAndPanelRegressionChecks.Run(bus);
        Console.WriteLine("NEW GAME PASS choices, first-run locks, run snapshot, difficulty binding and restore.");
    }

    private sealed class OpeningAbility : IComponent { }
    private sealed class WaterOpeningMod : ContentMod
    {
        private readonly Action<RegistrationPlan> register;
        internal WaterOpeningMod(Action<RegistrationPlan> register) : base("sample") => this.register = register;
        public override void ConfigureRegistration(RegistrationPlan plan) => register(plan);
    }

    private static void CheckWaterOpening(EventBus bus)
    {
        var catalog = new ContentRegistration(new ItemRegistry(), bus);
        var merchant = ResourceId.Parse("sample::scenario/water_merchant");
        var bottle = ResourceId.Parse("ps::item/large_bottled_water");
        var jug = ResourceId.Parse("ps::item/water_jug");
        var perk = ResourceId.Parse("sample::perk/stock");
        var service = ResourceId.Parse("sample::store_service/start");
        var order = new System.Collections.Generic.List<string>();
        var content = new WaterOpeningMod(plan =>
        {
            plan.OnRegister(BuiltInFlows.Difficulties, w => w.Register(new DifficultyDefinition(Hard,
                initializeNew: run => run.Shop.Get<ShopServiceAccess>().IntroduceService(service))));
            plan.OnRegister(BuiltInFlows.Perks, w => w.Register(new PerkDefinition(perk, null, null, new StartingPerkOption(1),
                beforeStartingItems: run => order.Add("before"), afterStartingItems: run => order.Add("after"))));
            plan.OnRegister(BuiltInFlows.StartingScenarios, w => w.Register(new StartingScenarioDefinition(merchant,
                assemblePlayer: player => player.Set(new OpeningAbility()), initializeNew: run =>
                {
                    Check(run.Shop.Get<ShopServiceAccess>().IsServiceIntroduced(service), "difficulty initializes the actual shop before starting stock");
                    order.Add("stock");
                    run.Player.Get<IPlayerWallet>().SetBalance(400);
                    void GiveWater(ResourceId id, int volume, int pure)
                    {
                        run.Shop.AddStartingItem(id, prepare: item => {
                            var holder = item.Get<ILiquidContainer>();
                            var sample = new GameLiquid(holder.Contents.Catalog);
                            sample.SetAmount(catalog.Chemicals.Get(ResourceId.Parse("ps::chemical/water")), pure);
                            sample.SetAmount(catalog.Chemicals.Get(ResourceId.Parse("ps::chemical/mineral")), volume - pure);
                            Check(holder.SetContents(sample), "fill the granted item before placement");
                        });
                    }
                    GiveWater(bottle, 2000000, 1930000);
                    GiveWater(jug, 6000000, 5460000);
                    run.Shop.AddStartingItem(bottle, ShopArea.Counter);
                    // Exercise a real restored machine with a preloaded cell.
                    run.Shop.AddStartingItem(PurifierRules.PurifierId, ShopArea.DisplayCase, item =>
                    {
                        var cell = catalog.ItemFactory.Create("ps::item/energy_credit");
                        var machine = item.Get<IPurifierMachine>();
                        if (cell.Get<IItemPower>().TrySupply(75) && machine.TryPutItem(cell, PurifierDefinition.BatteryIndex)) return;
                        cell.Destroy();
                        throw new InvalidOperationException("Could not prepare the opening machine.");
                    });
                })));
        });
        catalog.Load(new ContentMod[] { new BaseGameContent(), content });
        var setup = new NewGameSetup(catalog.NewGame, catalog.Perks, false);
        setup.TrySelectScenario(merchant); setup.SelectDifficulty(Hard); setup.TryTogglePerk(perk);
        JObject saved;
        using (var run = GameRun.Create(setup.CreateRequest(), catalog))
        using (var visitor = Player.CreateNew(catalog))
        using (var otherShop = new ShopSession(visitor, catalog.ItemFactory))
        {
            otherShop.AddStartingItem(jug);
            var shop = run.Shop;
            Check(run.Player.Get<IPlayerWallet>().Balance == 400 && string.Join(",", order) == "before,stock,after", "opening order and wallet");
            Check(shop.Storage.GetItem(0, 0).Get<ILiquidContainer>().Contents.Volume == 2000000 &&
                shop.Storage.GetItem(2, 0).Get<ILiquidContainer>().Contents.Volume == 6000000, "multiple independently filled items fit");
            Check(shop.GetGrid(ShopArea.Storage, visitor) == visitor.Inventory && shop.Storage != visitor.Inventory &&
                shop.GetGrid(ShopArea.Counter, visitor) == shop.Counter && otherShop.Counter != shop.Counter,
                "two players share viewed fixtures while both private inventories and both shops remain distinct");
            saved = run.SaveData();
            Check(saved["player"]["inventory"] != null && saved["shop"]["storage"] == null, "a single owner saves the inventory");
            using var alone = Player.Restore(catalog, (JObject)saved["player"]);
            Check(alone.Inventory.GetItem(2, 0).Get<ILiquidContainer>().Contents.Volume == 6000000,
                "a player restores inventory independently of any shop");
        }
        using (var restored = GameRun.Restore(saved, catalog))
        {
            var machine = restored.Shop.GetGrid(ShopArea.DisplayCase).GetItem(0, 0).Get<IPurifierMachine>();
            var power = machine.GetSlot(PurifierDefinition.BatteryIndex).Item.Get<IItemPower>();
            Check(power.CanSupply(25) && !power.CanSupply(26), "nested machine equipment retains its starting charge");
            Check(restored.Player.TryGet<OpeningAbility>(out _) && order.Count == 3 && restored.Player.Get<IPlayerWallet>().Balance == 400 &&
                restored.Shop.Counter.GetItem(0, 0).Definition.Id.Equals(bottle), "reassemble capabilities and restore fixtures without replay");
        }
    }

    private static void Check(bool value, string description)
    { if (!value) throw new InvalidOperationException(description); }

    private readonly struct Pulse { }

    private sealed class OpeningContent : ContentMod
    {
        internal int Pulses { get; private set; }
        internal int ScenarioStarts { get; private set; }
        internal OpeningContent() : base("ps") { }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            ShopOpenings.RegisterModes(plan);
            plan.OnRegister(BuiltInFlows.StartingScenarios, RegisterStartingScenarios);
            plan.OnPostRegister(BuiltInFlows.StartingScenarios, PostStartingScenarioRegister);
            plan.OnRegister(BuiltInFlows.Perks, RegisterPerks);
            plan.OnRegister(BuiltInFlows.Difficulties, RegisterDifficulties);
        }

        private void RegisterStartingScenarios(DefinitionWriter<StartingScenarioDefinition> context)
        {
            context.SetStartingPerkBudget(3);
            context.SetStartingPerkLimit(4);
            context.Register(new StartingScenarioDefinition(Apprentice));
        }
        private void PostStartingScenarioRegister(DefinitionWriter<StartingScenarioDefinition> context) =>
            context.Register(new StartingScenarioDefinition(Skip, title: null, description: null,
                isAvailable: true, forceSkipIntro: true, confirmOnFirstRun: true,
                initializeNew: _ => ScenarioStarts++));

        private void RegisterPerks(DefinitionWriter<PerkDefinition> context)
        {
            context.Register(new PerkDefinition(Buff,
                binding => binding.Own(binding.Player.Get<PlayerReputation>().ForFaction(Faction).AddGainMultiplier(1.25)),
                player => player.Get<PlayerReputation>().ForFaction(Faction).ChangeRaw(15), new StartingPerkOption(1)));
            context.Register(new PerkDefinition(Exclusive, null, null, new StartingPerkOption(1, incompatible: new[] { Buff })));
            context.Register(new PerkDefinition(Costly, null, null, new StartingPerkOption(3)));
        }

        private void RegisterDifficulties(DefinitionWriter<DifficultyDefinition> context) => context.Register(new DifficultyDefinition(Hard, binding => {
            binding.Own(binding.Run.Player.Get<PlayerReputation>().BindDifficultyMultipliers(0.75, 1.25));
            binding.Own(binding.Runtime.Events.Subscribe<Pulse>(_ => Pulses++));
        }));
    }
}
