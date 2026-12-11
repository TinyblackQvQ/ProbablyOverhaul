using ProbablyOverhaul.Content;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace MachinesTradeGuide;

public static class RegisterModuleAffix
{
    public static void Register(RegistrationPlan plan)
    {
        var id = new ResourceId("mtguide", "module_affix", "steady");
        plan.OnRegister(ModuleAffixes.Definitions, affixes =>
        {
            var def = new ModuleAffixDefinition(id, ModuleAffixTarget.Module);
            affixes.ReplaceMain(def.Initialize, state =>
            {
                state.Stats = state.Stats + new ModuleStats(performance: 0, efficiency: 10, quality: 0);
                state.PriceAdjustment += 25 * state.Tier;
            });
            affixes.Register(def);
        });
    }
}
