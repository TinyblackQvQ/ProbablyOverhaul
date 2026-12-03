namespace ProbablyOverhaul.Shop;

internal static class InventoryWindowRegistration
{
    internal static void Register(ProbablyOverhaul.Content.RegistrationPlan plan) =>
        plan.OnRegister(ProbablyOverhaul.Content.BuiltInFlows.Customers, writer =>
            writer.OnShopCreated(shop => shop.Set(new InventoryWindowPositions())));
}
