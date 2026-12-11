using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;

namespace ChemistryGuide;

public static class ExtendPurifier
{
    public static void Attach(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.Items, items =>
        {
            if (!items.Items.TryGet(PurifierRules.PurifierId, out var def) || def is not PurifierDefinition purifier)
                return;

            var sap = items.Chemicals.Get(ChemIds.HerbalSap);
            purifier.AddContaminant(new PurifierContaminant(sap, particleSize: 18, removeLast: false));
        });
    }
}
