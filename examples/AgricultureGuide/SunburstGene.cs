using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace AgricultureGuide;

[ContentEntry(typeof(PlantGeneEntries), "sunburst")]
public sealed class SunburstGene : IPlantAttributeGene
{
    public SunburstGene(ResourceId id) => Id = id;
    public ResourceId Id { get; }
    public int Complexity => 3;

    public float Percent(PlantAttribute attribute, int rank) => attribute == PlantAttribute.Growth
        ? 20f * MathF.Pow(rank, 0.75f)
        : 0f;
}
