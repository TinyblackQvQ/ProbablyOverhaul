using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

using var bus = new EventBus(error => throw error);
var content = new ContentRegistration(new ItemRegistry(), bus);
var provider = new Fixture();
var extension = new OpeningExtension();
content.Load(new ContentMod[] { provider, extension });
var setup = new NewGameSetup(content.NewGame, content.Perks, false);
setup.TrySelectScenario(Fixture.Scenario);
setup.SelectDifficulty(Fixture.Difficulty);
JObject data;
using (var run = GameRun.Create(setup.CreateRequest(), content))
{
    if (!run.Player.OwnerId.Equals(ResourceId.Parse("ps::owner/player"))) throw new Exception("Wrong single-player identity.");
    if (run.Calendar != null) throw new Exception("An external scenario did not register a world calendar.");
    var target = content.ItemFactory.Create(Fixture.Item);
    if (!run.Shop.Counter.Place(target, 0, 0)) throw new Exception("place");
    run.Get<RunLink>().Target = target;
    data = run.SaveData();
}
((JObject)data["player"]).Remove("ownerId"); // Earlier player snapshots omit this field.
using (var run = GameRun.Restore(data, content))
{
    if (!run.Player.OwnerId.Equals(Player.DefaultOwnerId) || provider.Assemblies != 2 || provider.Removals != 1 ||
        !ReferenceEquals(run.Get<RunLink>().Link.Target, run.Shop.Counter.Placed.Single().Item))
        throw new Exception("Each run must assemble once and restore the reference into its own shop.");
}
if (provider.Removals != 2) throw new Exception("Run did not release its components");

using (var run = GameRun.Create(setup.CreateRequest(), content))
{
    var shop = run.Shop;
    var night = new AlternateNight();
    using var replacement = shop.Override<IShopNightCycle>(night);
    shop.Mount(new ItemRuntimeContext(bus));
    shop.Get<ShopStorefront>().SetShutterOpen(true);
    shop.Get<ShopStorefront>().SetShutterOpen(false);
    shop.EndDay();
    if (night.Nights != 1 || run.Day != 2)
        throw new Exception("Closing the day must use the night cycle mounted on this shop.");
}

var alice = ResourceId.Parse("fixture::owner/alice");
var bob = ResourceId.Parse("fixture::owner/bob");
if (!setup.IsEnabled(OpeningExtension.Mode) || !setup.TrySetMode(OpeningExtension.Mode, false))
    throw new Exception("The draft did not expose the registered mode.");
var request = setup.CreateRequest();
setup.TrySetMode(OpeningExtension.Mode, true);
using (var game = GameRun.Create(request, content))
{
    if (game.Get<RunOpening>().IsEnabled(OpeningExtension.Mode)) throw new Exception("Draft changes leaked into the request.");
    var result = game.Get<RunOutcome>();
    result.FinishRun(OpeningExtension.Ending);
    result.FinishRun(OpeningExtension.Ending);
    using var loaded = GameRun.Restore(game.SaveData(), content);
    var restoredResult = loaded.Get<RunOutcome>();
    if (extension.EndingsReached != 1 || restoredResult.Definition?.Reason.Value != "Fixture ending" ||
        restoredResult.TryResume("different") || !restoredResult.TryResume(OpeningExtension.Ending.FullId))
        throw new Exception("A custom ending must resolve on restore, run once and resume by identity.");
}
using (var game = GameRun.Create(setup.CreateRequest(), content))
{
    var saved = game.SaveData();
    using var loaded = GameRun.Restore(saved, content);
    if (!loaded.Shop.Get<RunOpening>().IsEnabled(OpeningExtension.Mode)) throw new Exception("Custom mode lost on restore.");
    saved.Remove("runModes");
    saved["endless"] = true;
    using var legacy = GameRun.Restore(saved, content);
    if (!legacy.Get<RunOpening>().Endless || legacy.Get<RunOpening>().IsEnabled(OpeningExtension.Mode))
        throw new Exception("An old save must preserve its selected modes.");
}
using (var visit = new ShopVisit(Fixture.Merchant))
using (var next = new ShopVisit(Fixture.Merchant))
{
    var terms = visit.Get<VisitTrading>();
    terms.InitializeBudget(57, true);
    terms.RefusesContraband = true;
    using var game = GameRun.Create(request, content);
    using var loaded = ShopVisit.Read(visit.Save(content.ItemFactory), content.ItemFactory, game.Shop);
    var savedTerms = loaded.Get<VisitTrading>();
    if (next.Get<VisitTrading>().Budget.HasValue || !savedTerms.RequireVariety || !savedTerms.RefusesContraband || savedTerms.Budget != 57)
        throw new Exception("Two visits from the same customer must have independent, restorable terms.");
}
using (var first = GameRun.Create(request, content, alice))
using (var second = GameRun.Create(request, content, bob))
{
    var firstSave = BuyAndSave(first, alice);
    var secondSave = BuyAndSave(second, bob);
    using var restoredSecond = GameRun.Restore(secondSave, content);
    using var restoredFirst = GameRun.Restore(firstSave, content);
    foreach (var (run, owner) in new[] { (restoredSecond, bob), (restoredFirst, alice) })
        if (!run.Player.OwnerId.Equals(owner) || !owner.Equals(run.Get<RunLink>().Link.Target.OwnerId))
            throw new Exception("Reversing load order changed who owns the purchased item.");
}

using (var standalone = Player.CreateNew(content, alice))
using (var restored = Player.Restore(content, standalone.SaveData()))
    if (!restored.OwnerId.Equals(alice)) throw new Exception("Standalone player lost its identity.");
try { using var invalid = Player.CreateNew(content, Fixture.Item); throw new Exception("Accepted an item ID for a player."); }
catch (ArgumentException) { }
data["player"]["ownerId"] = Fixture.Item.FullId;
try { using var invalid = GameRun.Restore(data, content); throw new Exception("Restored a malformed player identity."); }
catch (ArgumentException) { }
Console.WriteLine("Run host PASS creation, restoration, component release, forward references and independent buyer identities.");

JObject BuyAndSave(GameRun run, ResourceId buyer)
{
    var shop = run.Shop;
    shop.Mount(new ItemRuntimeContext(bus));
    shop.Get<ShopStorefront>().SetShutterOpen(true);
    if (!shop.TryWelcomeCustomer(Fixture.Merchant) || !shop.CurrentVisit.Get<ICustomerStock>().TryOffer(Fixture.Item, 1))
        throw new Exception("Could not offer the item.");
    var item = VisitTradeStock.Items(shop.CurrentVisit).Single();
    int cell = shop.FrontCounter.Position(item).MainIndex;
    if (!shop.TryStow(ShopArea.FrontCounter, cell % shop.FrontCounter.Width, cell / shop.FrontCounter.Width, ShopArea.Counter) ||
        !shop.Get<ShopCounterTrade>().TryTrade(item) || !buyer.Equals(item.OwnerId))
        throw new Exception("The trade did not transfer the item to this buyer.");
    run.Get<RunLink>().Target = item;
    return run.SaveData();
}

sealed class RunLink : IHostStateComponent, IHostComponentLifetime
{
    internal ItemReference Link { get; set; }
    internal IGameItem Target { get; set; }
    private readonly Action removed;
    public RunLink(Action removed) => this.removed = removed;
    private static readonly ResourceId SnapshotId = new("fixture", "component", "run_link");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public JObject SaveState(IItemFactory snapshot) => (Target ?? Link?.Target) is { } target ?
        new JObject { ["target"] = snapshot.WriteReference(target) } : null;
    public void RestoreState(JObject data, IItemFactory snapshot) => Link = snapshot.ReadReference(data["target"]);
    public void OnRemoved() => removed();
}

sealed class AlternateNight : IShopNightCycle
{
    public int Nights { get; private set; }
    public void ProcessNight() => Nights++;
}

sealed class Fixture : ContentMod
{
    internal static ResourceId Scenario { get; } = ResourceId.Parse("ps::scenario/test");
    internal static ResourceId Difficulty { get; } = ResourceId.Parse("ps::difficulty/test");
    internal static ResourceId Item { get; } = ResourceId.Parse("ps::item/test");
    internal static ResourceId Merchant { get; } = ResourceId.Parse("ps::customer/test");
    internal int Assemblies { get; private set; }
    internal int Removals { get; private set; }
    public Fixture() : base("ps") { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.StartingScenarios, writer =>
        {
            writer.Register(new StartingScenarioDefinition(Scenario));
            writer.OnRunCreated(run =>
            {
                if (run.Player == null || run.Shop != null) throw new Exception("Wrong assembly phase.");
                Assemblies++;
                run.Set(new RunLink(() => Removals++));
            });
        });
        plan.OnRegister(BuiltInFlows.Difficulties, w => w.Register(new DifficultyDefinition(Difficulty)));
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Item, ShapeGrid.SingleCell)));
        plan.OnRegister(BuiltInFlows.Customers, w => w.Register(new CustomerDefinition(Merchant, "Merchant", _ => { }) { Trade = new CustomerTrade() }));
    }
}

sealed class OpeningExtension : ContentMod
{
    internal static ResourceId Mode { get; } = ResourceId.Parse("fixture::run_mode/fixture");
    internal static ResourceId Ending { get; } = ResourceId.Parse("fixture::ending/fixture");
    internal int EndingsReached { get; private set; }
    public OpeningExtension() : base("fixture") { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.RunModes, w => w.Register(new RunModeDefinition(Mode,
            w.Texts.ForSource(Mode.Source).Bind(Mode, "title", "Fixture mode"), defaultValue: true)));
        plan.OnRegister(BuiltInFlows.RunEndings, w => w.Register(new RunEndingDefinition(Ending,
            w.Texts.ForSource(Ending.Source).Bind(Ending, "reason", "Fixture ending"), reached: _ => EndingsReached++)));
    }
}
