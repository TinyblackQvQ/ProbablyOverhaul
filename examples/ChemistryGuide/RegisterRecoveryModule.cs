using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public static class RegisterRecoveryModule
{
    public static void Register(ItemWriter items)
    {
        var sap = items.Chemicals.Get(ChemIds.HerbalSap);
        items.Register(new ItemDefinition(ChemIds.SapRecoveryModule, ShapeGrid.Rectangle(1, 4))
        {
            DefaultName = "Sap Recovery Module",
            DefaultUnitValue = 220
        });
        items.SetSharedComponent<ISolventRecovery>(ChemIds.SapRecoveryModule, new SapRecoveryModule(sap));
    }
}
