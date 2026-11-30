namespace ProbablyOverhaul.Gameplay;

internal static class StockWaterTreatment
{
    // Particle size determines machine order. The floor is the plant rule's minimum concentration in basis points.
    internal static readonly (string Id, int ParticleSize, int Floor, bool Last)[] Rules =
    {
        ("heavy_metal", 12, 25, true), ("organic_waste", 40, 10, false), ("microplastic", 25, 18, false),
        ("microbe", 50, 9, false), ("chemical_contaminant", 2, 16, true), ("physical_contaminant", 100, 7, false),
        ("mineral", 30, 7, true), ("dream_cap_mush", 200, 12, false), ("dream_cap_extract", 5, 12, false),
        ("plant_matter", 200, 12, false), ("alcohol", 10, 12, false), ("caffeine", 5, 12, false),
        ("protein", 5, 12, false), ("fat", 5, 12, false), ("starch", 5, 12, false),
        ("sugar", 5, 12, false), ("coffee_mush", 200, 12, false), ("contraceptive", 5, 12, false),
        ("zyanide", 5, 12, false), ("nightmare_extract", 5, 12, false), ("nightmare_cap_mush", 200, 12, false),
        ("chlorine", 5, 12, false), ("synaprest", 5, 12, false), ("fanta", 5, 12, false),
        ("methylol", 5, 12, false), ("reducing_agent", 5, 12, false), ("acid", 5, 12, false),
        ("base", 5, 12, false), ("stabilizing_agent", 5, 12, false), ("debris", 200, 0, false),
        ("lipobond_agent", 5, 12, false), ("livestock_steroid", 5, 12, false), ("livestock_immunity", 5, 12, false),
        ("wine_extract", 5, 12, false), ("nomore", 5, 12, false)
    };
}
