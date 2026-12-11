using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;

namespace ChemistryGuide;

public static class QuickWaterTreatment
{
    public static WaterTreatmentRule Register(DefinitionWriter<WaterTreatmentRule> rules)
    {
        var rule = new WaterTreatmentRule(
            id: ChemIds.HerbalSapTreatment,
            chemicalId: ChemIds.HerbalSap,
            particleSize: 18,
            purifierFloorBasisPoints: 10,
            cartridgeStep: 1000,
            cartridgeCost: 2,
            cartridgeFloor: 0.002);

        rules.Register(rule);
        return rule;
    }
}
