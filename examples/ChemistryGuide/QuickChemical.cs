using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ChemistryGuide;

public static class QuickChemical
{
    public static void Register(RegistrationPlan plan)
    {
        var sapId = new ResourceId("chemguide", "chemical", "herbal_sap");
        plan.OnRegister(BuiltInFlows.Chemicals, chemicals =>
        {
            var sap = chemicals.RegisterChemical(sapId, boilingPoint: 85, density: 0.92);
            sap.SetLiquidColor(0x3a9d68);
        });
    }
}
