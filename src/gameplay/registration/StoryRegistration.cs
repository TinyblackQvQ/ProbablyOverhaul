using ProbablyOverhaul.Content;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Story;

public static class StoryRegistration
{
    public static ContentFlow<DefinitionWriter<StoryEventDefinition>, StoryCatalog> Flow { get; } =
        new(ResourceId.Parse("ps::flow/story_events"));

    internal static FlowOrdering DefineFlow(this StoryCatalog catalog, RegistrationPlan plan)
    {
        plan.OnRegister(PlayerPropertyRegistration.Flow, w => w.OnPlayerCreated(player => player.Set(new StoryFlags())));
        plan.OnRegister(BuiltInFlows.StartingScenarios, w => w.OnRunCreated(run => run.Set(new StoryProgress(run))));
        return plan.Define(Flow, c => new DefinitionWriter<StoryEventDefinition>(c, catalog.Register, null), () => catalog, catalog.Publish);
    }
}
