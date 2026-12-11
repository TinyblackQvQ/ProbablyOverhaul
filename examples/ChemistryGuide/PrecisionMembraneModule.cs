using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ChemistryGuide;

public sealed class PrecisionMembraneModule : IPurifierModule, ISharableComponent
{
    public int PerformanceBonus => 20;
    public int QualityBonus => 50;
}
