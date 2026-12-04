using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;

using var bus = new EventBus(error => throw error);
var content = new ContentRegistration(new ItemRegistry(), bus);
var provider = new Fixture();
content.Load(new[] { provider });
var setup = new NewGameSetup(content.NewGame, content.Perks, false);
setup.TrySelectScenario(Fixture.Scenario);
setup.SelectDifficulty(Fixture.Difficulty);
JObject data;
using (var run = GameRun.Create(setup.CreateRequest(), content))
{
    if (run.Calendar != null) throw new Exception("An external scenario did not register a world calendar.");
    var target = content.ItemFactory.Create(Fixture.Item);
    if (!run.Shop.Counter.Place(target, 0, 0)) throw new Exception("place");
    run.Get<RunLink>().Target = target;
    data = run.SaveData();
}
using (var run = GameRun.Restore(data, content))
{
    if (provider.Assemblies != 2 || provider.Removals != 1 ||
        !ReferenceEquals(run.Get<RunLink>().Link.Target, run.Shop.Counter.Placed.Single().Item))
        throw new Exception("Each run must assemble once and restore the reference into its own shop.");
}
if (provider.Removals != 2) throw new Exception("Run did not release its components");
Console.WriteLine("Run host PASS creation, restoration, component release and forward reference to shop inventory.");

sealed class RunLink : IHostStateComponent, IHostComponentLifetime
{
    internal ItemReference Link { get; set; }
    internal IGameItem Target { get; set; }
    private readonly Action removed;
    public RunLink(Action removed) => this.removed = removed;
    private static readonly ResourceId SnapshotId = new("fixture", "component", "run_link");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public JObject SaveState(IItemFactory snapshot) => new() { ["target"] = snapshot.WriteReference(Target ?? Link?.Target) };
    public void RestoreState(JObject data, IItemFactory snapshot) => Link = snapshot.ReadReference(data["target"]);
    public void OnRemoved() => removed();
}

sealed class Fixture : ContentMod
{
    internal static ResourceId Scenario { get; } = ResourceId.Parse("ps::scenario/test");
    internal static ResourceId Difficulty { get; } = ResourceId.Parse("ps::difficulty/test");
    internal static ResourceId Item { get; } = ResourceId.Parse("ps::item/test");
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
    }
}
