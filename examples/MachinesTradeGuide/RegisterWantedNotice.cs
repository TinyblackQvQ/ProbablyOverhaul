using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace MachinesTradeGuide;

public static class RegisterWantedNotice
{
    public static void Register(RegistrationPlan plan)
    {
        var noticeId = new ResourceId("mtguide", "wanted_notice", "ghost_runner");
        plan.OnRegister(BuiltInFlows.WantedNotices, notices =>
        {
            notices.Register(new WantedNotice(noticeId, name: "Ghost Runner", printedReward: "500"));
        });
    }

    public static void MarkVisitWanted(ShopVisit visit, ResourceId noticeId, int bounty)
    {
        visit.Set<IWantedCustomer>(new WantedCustomer(visit, bounty));
        visit.Set(new WantedNoticeReference(noticeId));
    }
}
