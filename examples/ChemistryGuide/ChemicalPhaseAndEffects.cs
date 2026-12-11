using ProbablyOverhaul.Content;

namespace ChemistryGuide;

public static class ChemicalPhaseAndEffects
{
    public static void Register(ChemicalWriter chemicals)
    {
        var vapor = chemicals.RegisterChemical(ChemIds.HerbalVapor, boilingPoint: null, density: 0.5, specificHeatCapacity: 1.8);
        vapor.DisappearOnBoiling = false;
        vapor.SetLiquidColor(0xbce8cf, weight: 1);

        var sap = chemicals.RegisterChemical(
            ChemIds.HerbalSap, boilingPoint: 85, freezingPoint: -5, decompositionTemperature: 140,
            density: 0.92, specificHeatCapacity: 2.4);
        sap.LatentHeatOfVaporization = 420;
        sap.LatentHeatOfFusion = 110;
        sap.BoilingProduct = vapor;
        sap.ParticleSize = 18;
        sap.SetScannerEffects(euphoria: 0.4, toxicity: 0.1);
        sap.SetLiquidColor(0x3a9d68, weight: 2);

        var resin = chemicals.RegisterChemical(ChemIds.HerbalResin, density: 1.15, specificHeatCapacity: 1.6);
        resin.ParticleSize = 35;
        resin.SetLiquidColor(0x8a5a2b, weight: 3);
    }
}
