using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;

namespace SupplyPack;

public static class PatchVanillaItems
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.Items, items =>
        {
            if (!items.Items.TryGet(SupplyIds.VanillaRedBeer, out ItemDefinition beer))
                return;

            beer.AddCategory(items.Categories.Get(SupplyIds.SupplyCategory));
            beer.DefaultUnitValue += 5;
            beer.Extend(builder =>
            {
                if (builder.TryGet<IRationCharge>(out var charge))
                    charge.MaxCharges.SetModifier("supplypack:bonus", 1);
            });
        });
    }
}
