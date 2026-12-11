using ProbablyOverhaul.Content;
using ProbablyOverhaul.Shop;

namespace MachinesTradeGuide;

public static class CustomizeSecurityPolicy
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.CounterSecurityPolicies, policies =>
        {
            var def = policies.Get(CounterSecurityPolicyDefinition.DefaultId);
            def.BaseReportReward = 75;
            def.StolenGoodsRewardRate = 0.06m;
        });
    }
}
