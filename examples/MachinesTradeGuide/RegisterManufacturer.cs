using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace MachinesTradeGuide;

public static class RegisterManufacturer
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Manufacturers, makers =>
        {
            makers.Register(new ManufacturerDefinition(
                id: new ResourceId("mtguide", "manufacturer", "northstar"),
                displayColor: "#4ea8de",
                new ResourceId("mtguide", "item", "field_compass")));
        });
    }
}
