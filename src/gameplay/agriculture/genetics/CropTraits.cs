using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public enum PlantAttribute { Growth, Yield, Water, Sensitivity, Calories, SeedCopies, Taste }
public interface IPlantAttributeGene : IPlantGene { float Percent(PlantAttribute attribute, int rank); }
public interface IPlantGenomeComplexity : IPlantGene { int OffsetPerRank { get; } }

internal static class CropTraits
{
    private static ResourceId Id(string name) => new(ResourceId.VanillaSource, "plant_gene", name);
    private sealed class AttributeGene : IPlantAttributeGene, IGroupedPlantGene
    {
        public ResourceId Id { get; }
        public ResourceId? ConflictGroup { get; }
        private readonly PlantAttribute attribute;
        private readonly float percent;
        public int Complexity { get; }
        internal AttributeGene(string id, int complexity, PlantAttribute attribute, float percent)
        {
            Id = CropTraits.Id(id); Complexity = complexity; this.attribute = attribute; this.percent = percent;
            ConflictGroup = attribute switch
            {
                PlantAttribute.Growth => PlantGeneGroups.Growth, PlantAttribute.Yield => PlantGeneGroups.Yield,
                PlantAttribute.Water => PlantGeneGroups.WaterUse, PlantAttribute.Sensitivity => PlantGeneGroups.Resilience,
                PlantAttribute.Calories => PlantGeneGroups.Nutrition, PlantAttribute.SeedCopies => PlantGeneGroups.SeedYield,
                PlantAttribute.Taste => PlantGeneGroups.Taste, _ => throw new ArgumentOutOfRangeException(nameof(attribute))
            };
        }
        public float Percent(PlantAttribute stat, int rank) => attribute == stat ? Ranked(percent, rank) : 0;
    }
    private sealed class Genome : IPlantGenomeComplexity
    {
        public ResourceId Id { get; }
        public int Complexity => 0;
        public int OffsetPerRank { get; }
        internal Genome(string id, int offset) { Id = CropTraits.Id(id); OffsetPerRank = offset; }
    }
    private sealed class Weak : IPlantPotencyGene, IGroupedPlantGene
    {
        public ResourceId? ConflictGroup => PlantGeneGroups.Potency;
        public int Complexity => -2;
        public ResourceId Id => CropTraits.Id("weak");
        public double Multiplier => .75;
    }
    private sealed class DreamMush : IRestrictedPlantInfusion
    {
        public int ContrabandLevel => 2;
        public int Complexity => 4;
        public ResourceId Id => CropTraits.Id("production_dream_cap_mush");
        public ResourceId Substance => new(ResourceId.VanillaSource, "chemical", "dream_cap_mush");
        public int Microlitres => 2000;
    }
    internal static void Register(GeneWriter<IPlantGene> w)
    {
        w.Register(new Genome("complex_genome", 4)); w.Register(new Genome("simple_genome", -4));
        w.Register(new Weak()); w.Register(new DreamMush());
        w.Register(new AttributeGene("fast_grower", 4, PlantAttribute.Growth, 25));
        w.Register(new AttributeGene("slow_grower", -3, PlantAttribute.Growth, -25));
        w.Register(new AttributeGene("delicious", 3, PlantAttribute.Taste, 15));
        w.Register(new AttributeGene("sparse", -3, PlantAttribute.Yield, -20));
        w.Register(new AttributeGene("drought_resistant", 2, PlantAttribute.Water, -25));
        w.Register(new AttributeGene("bountiful", 4, PlantAttribute.Yield, 20));
        w.Register(new AttributeGene("nutritious", 3, PlantAttribute.Calories, 25));
        w.Register(new AttributeGene("nutrient_poor", -2, PlantAttribute.Calories, -25));
        w.Register(new AttributeGene("thirsty", -1, PlantAttribute.Water, 25));
        w.Register(new AttributeGene("frail", -2, PlantAttribute.Sensitivity, 30));
        w.Register(new AttributeGene("infertile", -1, PlantAttribute.SeedCopies, -25));
        w.Register(new AttributeGene("fertile", 2, PlantAttribute.SeedCopies, 25));
        w.Register(new AttributeGene("unappetizing", -2, PlantAttribute.Taste, -15));
    }
    private static float Ranked(float percent, int rank) => Math.Max(-99.99f, percent * MathF.Pow(rank, .75f));
    internal static float Multiplier(IPlantTraits host, PlantAttribute attribute, Action<IPlantGene,float> report = null)
    {
        float result = 1;
        foreach (var (gene, rank) in host.Traits)
        {
            float percent = gene switch
            {
                IPlantAttributeGene stat => stat.Percent(attribute, rank),
                IPlantGrowthGene g when attribute == PlantAttribute.Growth => Ranked((g.GrowthSpeedMultiplier - 1) * 100, rank),
                IPlantGrowthGene g when attribute == PlantAttribute.Yield => Ranked((g.HarvestQuantityMultiplier - 1) * 100, rank),
                IPlantResilienceGene g when attribute == PlantAttribute.Sensitivity => Ranked((float)(g.ContaminantSensitivity - 1) * 100, rank),
                _ => 0
            };
            if (percent != 0) report?.Invoke(gene, percent);
            result *= 1 + percent / 100;
        }
        return Math.Max(.000100016594f, result);
    }
    internal static PlantGeneDefinition Bind(IReadOnlyDictionary<ResourceId, IPlantGene> published, params (string Id, int Rank)[] traits) =>
        new(published, Array.ConvertAll(traits, t => (published[Id(t.Id)], t.Rank)));
}
