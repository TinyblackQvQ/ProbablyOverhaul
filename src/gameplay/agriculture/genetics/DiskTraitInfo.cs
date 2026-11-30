using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

internal sealed class DiskTraitInfo
{
    internal TextRef Name;
    private TextRef description, complexity, exclusion, requirement;
    private TextRef[] conflicts;
    private string cost;
    private Func<int,string> effect;
    private static readonly (int Value,string Digits)[] roman =
    {
        (1000,"M"), (900,"CM"), (500,"D"), (400,"CD"), (100,"C"), (90,"XC"), (50,"L"),
        (40,"XL"), (10,"X"), (9,"IX"), (5,"V"), (4,"IV"), (1,"I")
    };

    internal static string RankLabel(int rank)
    {
        if (rank <= 0 || rank >= 4000) return rank.ToString();
        var result = new StringBuilder();
        foreach (var (value,digits) in roman)
            while (rank >= value) { result.Append(digits); rank -= value; }
        return result.ToString();
    }

    internal void Write(IItemInfoWriter output, int rank)
    {
        if (description.Value.Length > 0) output.Add(new ItemInfoEntry(description.Value));
        if (effect != null) output.Add(new ItemInfoEntry(effect(rank)));
        output.Add(new ItemInfoEntry(complexity.Format(cost)));
        if (conflicts.Length > 0)
            output.Add(new ItemInfoEntry(exclusion.Format(string.Join(", ",conflicts.Select(t => t.Value)))));
        if (requirement != null) output.Add(new ItemInfoEntry(requirement.Value));
    }

    internal static IReadOnlyDictionary<ResourceId,DiskTraitInfo> Bind(ItemWriter writer,
        IReadOnlyDictionary<ResourceId,IPlantGene> genes, IReadOnlyDictionary<ResourceId,TextRef> names)
    {
        var table = new ResourceId("ps","localization","Mechanic");
        var texts = writer.Texts.ForSource("ps");
        TextRef Text(string key,string english) => texts.Bind(table,key,english);
        var complexity = Text("mech_dna_trait_complexity","Complexity {0}");
        var exclusion = Text("mech_dna_trait_exclusive_with","Conflicts with {0}");
        var ownSeed = Text("mech_dna_disk_requires_separate_produce","Has no effect on crops harvested as their own seed.");
        var seeds = Text("mech_dna_disk_requires_seed_yield","Requires a crop that returns seeds.");
        var durable = Text("mech_dna_disk_requires_durable","Requires a crop with a durable product.");
        var active = Text("mech_dna_disk_requires_infusion","Requires a seed with an active ingredient.");
        var sale = Text("mech_dna_effect_sell_price","Sale price {0}");
        var potency = Text("mech_dna_effect_active_ingredients","Active ingredients {0}");
        var infusion = Text("mech_dna_effect_production","Adds {0} mL of {1}.");
        var restricted = Text("mech_dna_effect_production_contraband","Adds {0} mL of {1}, making the product contraband.");
        var result = new Dictionary<ResourceId,DiskTraitInfo>();
        foreach (var gene in genes.Values)
        {
            var info = new DiskTraitInfo
            {
                Name = names[gene.Id],
                description = writer.Texts.ForSource(gene.Id.Source).Bind(gene.Id, "description",
                    gene.Id.Source == ResourceId.VanillaSource ? Description(gene.Id.Id) : ""),
                complexity = complexity, cost = gene.Complexity.ToString("+0;-0;+0"),
                exclusion = exclusion,
                conflicts = genes.Values.Where(other => PlantEditing.Conflicts(gene, other)).Select(g => names[g.Id]).ToArray(),
                requirement = gene is IPlantDurabilityGene ? durable : PlantEditing.RequiresSeedYield(gene) ? seeds :
                    gene is IPlantPotencyGene ? active : PlantEditing.RequiresSeparateProduce(gene) ? ownSeed : null
            };
            if (gene is IPlantInfusionGene liquid)
            {
                var name = writer.Texts.ForSource(liquid.Substance.Source).Bind(liquid.Substance,"name",liquid.Substance.Id.Replace('_',' '));
                var label = gene is IRestrictedPlantInfusion ? restricted : infusion;
                info.effect = rank => label.Format((liquid.Microlitres * Math.Pow(rank,.75) / 1000).ToString("0.#",label.Culture),name.Value);
            }
            else if (gene is IPlantAttributeGene stat)
            {
                foreach (PlantAttribute attr in Enum.GetValues(typeof(PlantAttribute)))
                {
                    if (stat.Percent(attr,1) == 0) continue;
                    var label = Text("plant_stat_" + StatId(attr), attr.ToString());
                    info.effect = rank => attr == PlantAttribute.Taste ? sale.Format(Signed(stat.Percent(attr,rank))) :
                        label.Value + " " + Signed(stat.Percent(attr,rank));
                    break;
                }
            }
            else if (gene is IPlantPotencyGene strength)
                info.effect = rank => potency.Format(Signed((strength.Multiplier-1)*100*Math.Pow(rank,.75)));
            result.Add(gene.Id,info);
        }
        return result;
    }

    private static string Signed(double value) => Math.Round(value).ToString("+0;-0;0") + "%";
    private static string StatId(PlantAttribute stat) => stat switch
    {
        PlantAttribute.Growth => "growth_speed", PlantAttribute.Yield => "harvest_quantity",
        PlantAttribute.Water => "water_use", PlantAttribute.Sensitivity => "contaminant_sensitivity",
        PlantAttribute.SeedCopies => "seed_yield", _ => stat.ToString().ToLowerInvariant()
    };

    private static string Description(string id) => id switch
    {
        "edible" => "Everything this plant produces can be eaten.",
        "nutritious" => "Produce carries more calories.",
        "nutrient_poor" => "Produce carries fewer calories.",
        "fast_grower" => "Grows faster.",
        "slow_grower" => "Grows slower.",
        "bountiful" => "Yields more produce.",
        "sparse" => "Yields less produce.",
        "delicious" => "Edible produce sells for more.",
        "unappetizing" => "Edible produce sells for less.",
        "drought_resistant" => "Drinks less water.",
        "thirsty" => "Drinks more water.",
        "hardy" => "Less sensitive to contaminants in the water.",
        "frail" => "More sensitive to contaminants in the water.",
        "fertile" => "Gives back more seeds when harvested.",
        "infertile" => "Gives back fewer seeds when harvested.",
        "simple_genome" => "An uncomplicated genome: edits are easier.",
        "complex_genome" => "A tangled genome: edits are harder.",
        "perennial" => "Survives its harvest and fruits again.",
        "purifying" => "Cleans the water it grows in.",
        "polluting" => "Fouls the water it grows in.",
        "dense" => "Harvested items last longer.",
        "potent" => "More of every active ingredient.",
        "weak" => "Less of every active ingredient.",
        _ => ""
    };
}
