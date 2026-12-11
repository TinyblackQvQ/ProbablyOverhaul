using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace LivestockGuide;

public static class WoolYieldGene
{
    [ContentEntry(typeof(AnimalGeneEntries), "wool_yield")]
    public static AnimalGene Create(ResourceId id) => new(id, baseValue: 1.0f);
}
