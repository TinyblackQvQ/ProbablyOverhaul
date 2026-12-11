namespace ProbablyOverhaul.Agriculture;

/// <summary>The active aquatic harvest reports whether pellet feed affects the grade of its cuts.</summary>
public interface IAquaticHarvestTraits : IHarvestableStock
{
    bool PelletProof { get; }
}
