using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.Chemistry;

internal static class BaseGameLiquids
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Chemicals, Register);
        plan.OnRegister(BuiltInFlows.ChemicalRecipes, WaterReactions.Register);
        plan.OnRegister(BuiltInFlows.ChemicalRecipes, MixtureReactions.Register);
    }

    internal static void Register(ChemicalWriter writer)
    {
        // Catalog order also breaks equal fractional withdrawals in mixed samples.
        foreach (var id in new[]
        {
            "water", "heavy_metal", "organic_waste", "microplastic", "microbe", "chemical_contaminant",
            "physical_contaminant", "mineral", "dream_cap_mush", "dream_cap_extract", "plant_matter", "alcohol",
            "caffeine", "protein", "fat", "starch", "sugar", "coffee_mush",
            "contraceptive", "zyanide", "nightmare_extract", "nightmare_cap_mush", "chlorine", "synaprest",
            "fanta", "methylol", "reducing_agent", "acid", "base", "stabilizing_agent",
            "debris", "lipobond_agent", "livestock_steroid", "livestock_immunity", "wine_extract", "nomore",
            "char", "saltpeter", "catalytic_culture", "sulfur", "black_powder"
        })
        {
            double? boiling = id switch { "water" => 100, "alcohol" => 78.37, "lipobond_agent" => 55, _ => null };
            var chemical = writer.RegisterChemical(id, boilingPoint: boiling, freezingPoint: id == "water" ? 0 : null);
            var (euphoria,toxicity) = id switch
            {
                "dream_cap_mush" => (.04,0d), "dream_cap_extract" => (1d,0d), "zyanide" => (0d,1.66),
                "nightmare_extract" => (.25,4d), "nightmare_cap_mush" => (.1,.6),
                "fanta" => (10d,2d), "acid" or "base" => (0d,.1), _ => (0d,0d)
            };
            chemical.SetScannerEffects(euphoria,toxicity);
            var (rgb, weight) = id switch
            {
                "heavy_metal" => (0x44464c, 4),
                "organic_waste" => (0x955c4b, 7),
                "microplastic" => (0x44464c, 1),
                "microbe" => (0x3d823f, 4),
                "chemical_contaminant" => (0x7ab053, 6),
                "physical_contaminant" => (0x44464c, 1),
                "mineral" => (0x44464c, 1),
                "dream_cap_mush" => (0x955c4b, 1),
                "dream_cap_extract" => (0xbb8a65, 1),
                "plant_matter" => (0x4d5438, 1),
                "alcohol" => (0xffffff, 1),
                "caffeine" => (0x7d4f4a, 1),
                "coffee_mush" => (0x4a2f38, 1),
                "zyanide" => (0x275654, 1),
                "nightmare_extract" => (0x9c3738, 4),
                "nightmare_cap_mush" => (0x74313b, 4),
                "chlorine" => (0x84a251, 1),
                "synaprest" => (0x79746e, 1),
                "fanta" => (0xa272ac, 1),
                "methylol" => (0x355271, 1),
                "reducing_agent" => (0x67aaa5, 1),
                "acid" => (0x7ab053, 1),
                "base" => (0x67aaa5, 1),
                "stabilizing_agent" => (0x8abfbb, 1),
                "debris" => (0x44464c, 1),
                "lipobond_agent" => (0xcc7755, 1),
                "livestock_steroid" => (0xffcc00, 1),
                "livestock_immunity" => (0x00ccff, 1),
                "wine_extract" => (0x955699, 150),
                "nomore" => (0xd98cb3, 1),
                "char" => (0x2b2b2b, 4),
                "saltpeter" => (0xffffff, 1),
                "catalytic_culture" => (0xc4b46a, 2),
                "sulfur" => (0xe8d44d, 1),
                "black_powder" => (0x3a3a3a, 4),
                _ => (0x67aaa5, 1)
            };
            chemical.SetLiquidColor(rgb, weight);
        }
    }
}
