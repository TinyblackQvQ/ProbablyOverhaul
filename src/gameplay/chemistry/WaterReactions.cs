using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Chemistry;

internal static class WaterReactions
{
    internal static void Register(ChemicalRecipeWriter writer)
    {
        Chemical Get(string id) => writer.Chemicals.Get(new ResourceId(ResourceId.VanillaSource, "chemical", id));
        var microbe = Get("microbe");
        var waste = Get("organic_waste");
        var alcohol = Get("alcohol");
        var acid = Get("acid");
        var alkali = Get("base");
        var mineral = Get("mineral");
        LiquidHeatRecipes.Register(writer, microbe, waste, Get("physical_contaminant"));
        writer.RegisterChemicalRecipe("microbe_alcohol", 10, new[] { microbe, alcohol }, liquid =>
        {
            int amount = liquid.GetAmount(alcohol);
            if ((long)amount * 5 >= liquid.Volume * 2)
                liquid.TryConsume(microbe, Math.Min(liquid.GetAmount(microbe), amount));
        });

        var mush = Get("coffee_mush");
        var caffeine = Get("caffeine");
        var residue = Get("plant_matter");
        void Extract(string id, int order, Chemical solvent, double temperature, double fraction, double efficiencySlice, double yield)
        {
            writer.RegisterChemicalRecipe(id, order, new[] { mush, solvent }, liquid =>
            {
                int currentMush = liquid.GetAmount(mush);
                int processed = Math.Max(1, (int)Math.Round(currentMush * fraction));
                int slice = Math.Max(1, (int)Math.Round(currentMush * efficiencySlice));
                double available = Math.Min(1, liquid.GetAmount(solvent) / (5.0 * slice));
                int extracted = (int)Math.Round(processed * yield * available);
                liquid.TryConvert(mush, processed, caffeine, extracted);
                liquid.AddAmount(residue, processed - extracted);
            }, new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, temperature));
        }
        Extract("coffee_extraction_solvent", 50, alcohol, 50, .20, .15, .75);
        Extract("coffee_extraction_water", 60, Get("water"), 80, .20, .05, .125);

        writer.RegisterChemicalRecipe("organic_waste_mineralization", 120, new[] { waste }, liquid =>
        {
            int processed = ProcessWithReagents(liquid, waste, acid, alkali, 40, 40);
            liquid.AddAmount(mineral, processed / 10);
        });
        writer.RegisterChemicalRecipe("acid_base_microbe_kill", 130, new[] { microbe }, liquid =>
            ProcessWithReagents(liquid, microbe, acid, alkali, 20, 100));
        var protein = Get("protein");
        var debris = Get("debris");
        writer.RegisterChemicalRecipe("protein_precipitation", 150, new[] { protein }, liquid =>
        {
            int difference = liquid.GetAmount(acid) - liquid.GetAmount(alkali);
            int available = Math.Min(Math.Abs(difference), liquid.GetAmount(protein));
            if (available == 0) return;
            int amount = Math.Max(1, available / 5);
            liquid.TryConvert(protein, amount, debris, amount);
            liquid.TryConsume(difference > 0 ? acid : alkali, amount);
        });
        if (writer.Chemicals.TryGet(new ResourceId(ResourceId.VanillaSource, "chemical", "sugar"), out var sugar))
        {
            writer.RegisterChemicalRecipe("sugar_precipitation", 155, new[] { sugar }, liquid =>
            {
                int difference = liquid.GetAmount(acid) - liquid.GetAmount(alkali);
                int available = Math.Min(Math.Abs(difference), liquid.GetAmount(sugar));
                if (available == 0) return;
                int amount = Math.Min(available, Math.Max(1, (int)(available * 0.2)));
                liquid.TryConvert(sugar, amount, debris, amount);
                liquid.TryConsume(difference > 0 ? acid : alkali, amount);
            });
        }
        writer.RegisterChemicalRecipe("acid_base_neutralization", 170, new[] { acid, alkali }, liquid =>
        {
            int available = Math.Min(liquid.GetAmount(acid), liquid.GetAmount(alkali));
            int amount = Math.Min(available, Math.Max(1000, available / 10));
            liquid.TryConsume(acid, amount);
            liquid.TryConsume(alkali, amount);
        });
    }

    private static int ProcessWithReagents(LiquidReaction liquid, Chemical input, Chemical acid, Chemical alkali,
        int throughput, int unitsPerReagent)
    {
        int acidAvailable = liquid.GetAmount(acid);
        long reagents = (long)acidAvailable + liquid.GetAmount(alkali);
        int processed = (int)Math.Min(liquid.GetAmount(input), reagents * throughput);
        if (processed == 0) return 0;
        int cost = 1 + (processed - 1) / unitsPerReagent;
        int acidUsed = Math.Min(cost, acidAvailable);
        liquid.TryConsume(input, processed);
        liquid.TryConsume(acid, acidUsed);
        liquid.TryConsume(alkali, cost - acidUsed);
        return processed;
    }
}
