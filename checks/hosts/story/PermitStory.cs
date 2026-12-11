using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Integration;

/// <summary>The completion contract other content can subscribe to without referencing the event implementation.</summary>
public interface IPermitAcquisition : IStoryEvent
{
    bool Bought { get; }
}

/// <summary>Independent content for the scene prototype. The shop supplies only purchase, day and arrival signals.</summary>
internal static class PermitStory
{
    internal static readonly ResourceId Purchase = ResourceId.Parse("po_shop_fixture::story/acquire_permit");
    internal static readonly ResourceId Schedule = ResourceId.Parse("po_shop_fixture::story/schedule_inspection");
    internal static readonly ResourceId Visit = ResourceId.Parse("po_shop_fixture::story/inspection");
    internal static readonly ResourceId Inspector = ResourceId.Parse("po_shop_fixture::customer/inspector");

    internal static void Register(RegistrationPlan plan, ResourceId scene, ResourceId permit)
    {
        plan.OnRegister(BuiltInFlows.Customers, writer =>
        {
            var inspector = CustomerDefinition.Invited(Inspector, "Fixture permit inspector", _ => { });
            inspector.Extend(visit => visit.Set<IConversation>(new Conversation("inspect", key =>
                new DialogueLine("Inspector", key, key == "inspect" ? "acknowledge" : null)
                {
                    Enter = () => visit.Data["entries"] = ((int?)visit.Data["entries"] ?? 0) + 1
                })));
            writer.Register(inspector);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, writer =>
        {
            writer.Register(StoryEventDefinition.Create(Purchase, scene, () => new AcquirePermit(permit), initiallyActive: true));
            writer.Register(StoryEventDefinition.After<IPermitAcquisition>(Schedule, scene, Purchase, Visit, e => e.Bought));
            writer.Register(StoryEventDefinition.Listen(Visit, scene, WaitForInspector));
        });
    }

    private sealed class AcquirePermit : IPermitAcquisition
    {
        private readonly ResourceId permit;
        public bool Bought { get; private set; }
        internal AcquirePermit(ResourceId permit) => this.permit = permit;

        public void Mount(StoryEventScope scope)
        {
            var shop = scope.Scene<ShopSession>();
            void Purchased()
            {
                Bought = true;
                scope.Finish();
            }

            if (shop.Get<ShopPhoneServices>().HasPhoneUpgrade(permit)) Purchased();
            else scope.On(shop.ServicePurchased, purchase => { if (purchase.Service.Equals(permit)) Purchased(); });
        }
    }

    private static void WaitForInspector(StoryEventScope scope)
    {
        var shop = scope.Scene<ShopSession>();
        var state = scope.State;
        if (state["scheduledOn"] == null) state["scheduledOn"] = shop.Day;
        int scheduledOn = (int)state["scheduledOn"];
        scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), candidates =>
        {
            if (candidates.Day > scheduledOn) candidates.Offer(Inspector);
        });
        scope.On(shop.CustomerArrived, arrival =>
        {
            if (arrival.Customer.Equals(Inspector)) scope.Finish();
        });
    }
}
