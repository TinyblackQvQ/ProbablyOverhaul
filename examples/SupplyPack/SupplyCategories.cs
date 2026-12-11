using ProbablyOverhaul.Content;

namespace SupplyPack;

public static class SupplyCategories
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, categories =>
        {
            categories.RegisterCategory(SupplyIds.SupplyCategory);
        });
    }
}
