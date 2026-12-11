using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ManufacturingGuide;

public static class RegisterGunOrder
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.EquipmentOrders, orders =>
        {
            var id = new ResourceId("mfgguide", "equipment_order", "quiet_sidearm");
            var text = orders.Texts.ForSource("mfgguide").Bind(id, "request", "Need a suppressed 10mm sidearm.");
            orders.Register(new EquipmentOrderDefinition(
                id: id,
                customer: new ResourceId("ps", "customer", "merc_gun_buyer"),
                request: text,
                reward: 240,
                cartridge: new ResourceId("ps", "cartridge_family", "heavy_pistol"),
                new EquipmentOrderDefinition.Requirement(EquipmentOrderDefinition.Metric.Suppressed, threshold: 0),
                new EquipmentOrderDefinition.Requirement(EquipmentOrderDefinition.Metric.Accuracy, threshold: 50, bonus: 60)));
        });
    }
}
