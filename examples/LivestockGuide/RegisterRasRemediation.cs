using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace LivestockGuide;

public static class RegisterRasRemediation
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(AgricultureFlows.RasRemediations, rules =>
        {
            rules.Register(new RasRemediationRule(
                id: new ResourceId("stockguide", "ras_remediation", "microplastic"),
                chemicalId: new ResourceId("ps", "chemical", "microplastic"),
                floorBasisPoints: 15,
                priority: 40));
        });
    }
}
