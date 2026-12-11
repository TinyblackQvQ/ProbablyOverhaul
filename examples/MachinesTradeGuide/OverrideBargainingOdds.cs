using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Trading;

namespace MachinesTradeGuide;

public static class OverrideBargainingOdds
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.BargainingRules, rules =>
        {
            var def = rules.Get(BargainingRulesDefinition.DefaultId);
            rules.ReplaceMain(def.OddsHandler, ctx =>
            {
                var (accept, leave) = ctx.Bargaining.ComputeDefaultOdds(ctx.Offer, ctx.Percent);
                return (Math.Min(100, accept + 5), leave);
            });
        });
    }
}
