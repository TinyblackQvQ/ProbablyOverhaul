using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace AgricultureGuide;

public sealed class MintYieldModule : ICropHarvestModule, IHydroponicPerformanceModule, ISharableComponent
{
    public ResourceId Crop { get; } = new("agriguide", "item", "mint_seed");
    public int PerformancePercent => 10;
    public int EfficiencyPercent => -15;

    public void ModifyHarvest(CropHarvest harvest) => harvest.Count += 2;
}
