using System;
using System.Globalization;
using System.Text;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Unity;

internal sealed class PlantScanText
{
    // ConditionalWeakTable creates one reading per viewed seed; the reading itself retains no item.
    private ItemInfoEntry entry;
    private int revision, heat, itemVersion;
    private Func<string, string, string> translator;
    internal ItemInfoEntry Read(IPlantGeneHost genome, IGameItem item, Func<string, string, string> translate)
    {
        if (entry.Text == null || revision != genome.Revision || heat != genome.Heat ||
            itemVersion != item.Components.InformationVersion || !ReferenceEquals(translator, translate))
        {
            entry = Build(genome, item, translate);
            revision = genome.Revision; heat = genome.Heat;
            itemVersion = item.Components.InformationVersion; translator = translate;
        }
        return entry;
    }

    private static ItemInfoEntry Build(IPlantGeneHost genome, IGameItem item, Func<string, string, string> translate)
    {
        string Text(string key) => translate?.Invoke("Mechanic", key) ?? key;
        string Format(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, Text(key), args);
        string Name(IPlantGene gene) => gene is IPlantInfusionGene infusion
            ? Format("mech_dna_production_name", Text("liquid_" + infusion.Substance.Id))
            : Text("plant_trait_" + gene.Id.Id + "_name");
        var text = new StringBuilder(genome.Heat > 0
            ? Format("mech_dna_readout_header_heat", genome.Complexity, genome.Heat)
            : Format("mech_dna_readout_header", genome.Complexity));
        if (genome.Traits.Count == 0) text.AppendLine().Append(Text("mech_dna_readout_no_traits"));
        foreach (var (gene, rank) in genome.Traits)
        {
            string name = Name(gene);
            if (rank > 1) name += " ×" + rank;
            foreach (var initial in genome.InitialTraits)
                if (ReferenceEquals(initial.Gene, gene) && rank <= initial.Rank)
                { name = Format("mech_dna_origin_innate", name); break; }
            text.AppendLine().Append("• ").Append(name);
            if (gene is IPlantInfusionGene liquid)
                text.Append(" · ").Append(Format("mech_dna_effect_production",
                    (liquid.Microlitres * Math.Pow(rank, .75) / 1000.0).ToString("0.#"), Text("liquid_" + liquid.Substance.Id)));
            else text.Append(" · ").Append(Text("plant_trait_" + gene.Id.Id + "_desc"));
        }
        foreach (var (gene, initial) in genome.InitialTraits)
            if (genome.Rank(gene) < initial) text.AppendLine().Append(Format("mech_dna_readout_innate_removed", Name(gene)));
        if (item.TryGet<IItemHydroponicSeed>(out var seed))
        {
            var raw = seed.BaseCrop;
            var crop = seed.Crop;
            void Compare(string key, double from, double to, string unit = "")
            {
                if (from != to) text.AppendLine().Append(Text("plant_stat_" + key)).Append("  ")
                    .Append(from.ToString("0.##")).Append(unit).Append(" → ").Append(to.ToString("0.##")).Append(unit);
            }
            Compare("growth_speed", 100, 100 * CropTraits.Multiplier(genome, PlantAttribute.Growth), "%");
            Compare("harvest_quantity", raw.HarvestCount, crop.HarvestCount);
            Compare("water_use", raw.WaterPerNight / 1000.0, crop.WaterPerNight / 1000.0, " mL");
            Compare("contaminant_sensitivity", raw.ContaminantSensitivity, crop.ContaminantSensitivity);
        }
        return new ItemInfoEntry(text.ToString());
    }
}
