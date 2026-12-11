using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace LivestockGuide;

[ContentEntry(typeof(AnimalGeneEntries), "coat_thickness")]
public sealed class CoatThicknessGene : IQuantitativeAnimalGene
{
    public CoatThicknessGene(ResourceId id) => Id = id;
    public ResourceId Id { get; }
    public float BaseValue => 1.0f;
}
