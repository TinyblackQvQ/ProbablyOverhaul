using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

internal static class StockWaterTreatment
{
    internal static void Configure(RegistrationPlan plan) =>
        plan.OnRegister(BuiltInFlows.WaterTreatments, Register);

    private static void Register(DefinitionWriter<WaterTreatmentRule> writer)
    {
        void Add(string id, int particleSize, int purifierFloorBps, bool last)
        {
            var (step, cost, floor) = id switch
            {
                "organic_waste" => (1000, 1, .0016),
                "microplastic" => (1500, 2, .002),
                "physical_contaminant" => (1500, 2, .0016),
                "mineral" => (2000, 1, .0016),
                _ => (1000, 2, 0d)
            };
            writer.Register(new WaterTreatmentRule(
                new ResourceId(ResourceId.VanillaSource, "water_treatment", id),
                new ResourceId(ResourceId.VanillaSource, "chemical", id),
                particleSize, purifierFloorBps, last, step, cost, floor,
                includedInPurifier: true,
                includedInStandardCartridges: id != "microbe")
            {
                PurifierOnly = id is "heavy_metal" or "chemical_contaminant"
            });
        }

        // Particle size determines machine order. Purifier floor is in basis points.
        Add("heavy_metal", 12, 25, true);
        Add("organic_waste", 40, 10, false);
        Add("microplastic", 25, 18, false);
        Add("microbe", 50, 9, false);
        Add("chemical_contaminant", 2, 16, true);
        Add("physical_contaminant", 100, 7, false);
        Add("mineral", 30, 7, true);
        Add("dream_cap_mush", 200, 12, false);
        Add("dream_cap_extract", 5, 12, false);
        Add("plant_matter", 200, 12, false);
        Add("alcohol", 10, 12, false);
        Add("caffeine", 5, 12, false);
        Add("protein", 5, 12, false);
        Add("fat", 5, 12, false);
        Add("starch", 5, 12, false);
        Add("sugar", 5, 12, false);
        Add("coffee_mush", 200, 12, false);
        Add("contraceptive", 5, 12, false);
        Add("zyanide", 5, 12, false);
        Add("nightmare_extract", 5, 12, false);
        Add("nightmare_cap_mush", 200, 12, false);
        Add("chlorine", 5, 12, false);
        Add("synaprest", 5, 12, false);
        Add("fanta", 5, 12, false);
        Add("methylol", 5, 12, false);
        Add("reducing_agent", 5, 12, false);
        Add("acid", 5, 12, false);
        Add("base", 5, 12, false);
        Add("stabilizing_agent", 5, 12, false);
        Add("debris", 200, 0, false);
        Add("lipobond_agent", 5, 12, false);
        Add("livestock_steroid", 5, 12, false);
        Add("livestock_immunity", 5, 12, false);
        Add("wine_extract", 5, 12, false);
        Add("char", 30, 12, false);
        Add("saltpeter", 5, 12, false);
        Add("catalytic_culture", 5, 12, false);
        Add("sulfur", 30, 12, false);
        Add("black_powder", 30, 12, false);
        Add("nomore", 5, 12, false);
    }
}
