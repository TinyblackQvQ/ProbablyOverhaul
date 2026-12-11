using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;

namespace LivestockGuide;

public static class OverrideEnclosureMove
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnPostRegister(AgricultureFlows.EnclosureMovement, writer =>
        {
            var slot = AgricultureFlows.EnclosureGrowOrMove;
            var previous = slot.Value;
            writer.ReplaceMain(slot, ctx =>
            {
                int reducedChance = ctx.WanderChance / 2;
                previous(new AnimalEnclosureMoveContext(ctx.Enclosure, ctx.Item, ctx.Stage, reducedChance));
            });
        });
    }
}
