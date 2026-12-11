using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;

namespace MachinesTradeGuide;

public static class EditAppraisalProfile
{
    public static void Register(RegistrationPlan plan)
    {
        var stampId = new ResourceId("ps", "item", "food_stamp");
        plan.OnPostRegister(BuiltInFlows.AppraisalProfiles, profiles =>
        {
            profiles.Edit(stampId, profile =>
            {
                profile.Add(ItemAppraisalOption.Issue("watermark", checkProblem: _ => false));
            });
        });
    }
}
