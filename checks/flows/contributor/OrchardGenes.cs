using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace Orchard;

[ContentEntry(typeof(PlantGeneEntries), "vigor")]
public sealed class OrchardPlantGene : IPlantGene
{
    public ResourceId Id { get; }
    public int Complexity => 2;
    public int MaxRank { get; }
    public OrchardPlantGene(ResourceId id) : this(id, 3) { }
    public OrchardPlantGene(ResourceId id, int maxRank) { Id = id; MaxRank = maxRank; }
}

public sealed class OrchardAnimalGene : IAnimalGene
{
    public ResourceId Id { get; }
    private OrchardAnimalGene(ResourceId id) { Id = id; }

    [ContentEntry(typeof(AnimalGeneEntries), "vigor")]
    public static OrchardAnimalGene Create(ResourceId id) => new(id);
}
