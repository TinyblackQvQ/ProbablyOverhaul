using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace SupplyPackEntryStyle;

internal static class HerbalSapEntry
{
    [ContentEntry(typeof(ChemicalEntries), "herbal_sap")]
    internal static Action<ChemicalWriter, ResourceId> Register() => (chemicals, id) =>
    {
        var sap = chemicals.RegisterChemical(id, boilingPoint: 85, density: 0.92);
        sap.SetLiquidColor(0x3a9d68);
    };
}
