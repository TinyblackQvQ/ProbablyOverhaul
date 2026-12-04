using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public interface ICreatureGeneHost : IItemComponent { }
public interface IAnimalGeneHost : ICreatureGeneHost
{
    bool TryGetTrait(ResourceId id, out AnimalTrait trait);
}
public interface IQuantitativeAnimalGene : IAnimalGene
{
    float BaseValue { get; }
}
public sealed class AnimalGene : IQuantitativeAnimalGene
{
    public ResourceId Id { get; }
    public float BaseValue { get; }
    public AnimalGene(ResourceId id, float baseValue)
    {
        if (!(baseValue > 0) || float.IsInfinity(baseValue)) throw new ArgumentOutOfRangeException(nameof(baseValue));
        Id = id; BaseValue = baseValue;
    }
}
public class AnimalAlleles
{
    public float A { get; set; }
    public float B { get; set; }
}

public sealed class AnimalTrait : AnimalAlleles
{
    public float BaseValue { get; internal set; }
    public float Bonus { get; set; }
    public float BonusPercent { get; set; }
    public float Expressed => (A + B) / 2;
    private ModifiableProperty<float> temporaryPercent;
    private readonly Action<float, float> notify;
    public AnimalTrait() { }
    internal AnimalTrait(Action<float, float> notify) => this.notify = notify;

    /// <summary>Per-animal contributions while a source is active, separate from inherited and permanent changes.</summary>
    public IModifiableProperty<float> TemporaryPercent
    {
        get
        {
            if (temporaryPercent == null)
            {
                temporaryPercent = new(0, static (current, delta) => current + delta);
                temporaryPercent.Changed += notify;
            }
            return temporaryPercent;
        }
    }
    public float Value => (Expressed + Bonus) * (1 + BonusPercent + (temporaryPercent?.Value ?? 0));
}
public sealed class AnimalGenome : ItemComponent, IAnimalGeneHost, IItemStateComponent
{
    private readonly Dictionary<ResourceId, AnimalTrait> traits = new();
    private readonly IReadOnlyList<IQuantitativeAnimalGene> genes;
    public AnimalGenome(IReadOnlyList<IQuantitativeAnimalGene> genes)
    {
        this.genes = genes;
        Action<float, float> notify = (_, _) => MarkDataChanged();
        foreach (var gene in genes) traits.Add(gene.Id, new AnimalTrait(notify) { A = gene.BaseValue, B = gene.BaseValue, BaseValue = gene.BaseValue });
    }
    public bool TryGetTrait(ResourceId id, out AnimalTrait trait) => traits.TryGetValue(id, out trait);
    internal AnimalTrait this[ResourceId id] => traits[id];
    internal void ResetToSpecies()
    {
        foreach (var gene in genes) traits[gene.Id].A = traits[gene.Id].B = gene.BaseValue;
    }
    internal void Initialize()
    {
        foreach (var gene in genes)
        {
            var t = traits[gene.Id];
            float Allele() => gene.BaseValue * (float)(.5 + (AnimalChance.Random.NextDouble() + AnimalChance.Random.NextDouble()) * .5);
            t.A = Allele(); t.B = Allele();
        }
    }
    internal Dictionary<string, AnimalAlleles> CopyPartnerAlleles(IAnimalGeneHost donor)
    {
        var result = new Dictionary<string, AnimalAlleles>();
        if (donor != null)
            foreach (var gene in genes)
                if (donor.TryGetTrait(gene.Id, out var trait)) result[gene.Id.FullId] = new AnimalAlleles { A = trait.A, B = trait.B };
        return result;
    }
    internal void Inherit(IAnimalGeneHost mother, IReadOnlyDictionary<string, AnimalAlleles> father)
    {
        foreach (var gene in genes)
        {
            if (!mother.TryGetTrait(gene.Id, out var m) || !father.TryGetValue(gene.Id.FullId, out var p)) continue;
            var t = traits[gene.Id];
            t.A = Mutate(AnimalChance.Roll(50) ? m.A : m.B, gene.BaseValue);
            t.B = Mutate(AnimalChance.Roll(50) ? p.A : p.B, gene.BaseValue);
        }
    }
    private static float Mutate(float value, float baseline)
    {
        if (!AnimalChance.Roll(15)) return value;
        float resistance = 1 - 1 / (1 + 2 * Math.Abs(value - baseline) / baseline);
        float range = .08f * (1 - resistance) * (AnimalChance.Roll(5) ? 3 : 1);
        float delta = (float)(AnimalChance.Random.NextDouble() * 2 - 1) * range;
        delta -= Math.Sign(value - baseline) * range * .25f * resistance;
        return Math.Max(.01f, value * (1 + delta));
    }
    public string StateKey => "probablystolen::component/animal_genome";
    public int SchemaVersion => 1;
    public JObject SaveData()
    {
        var data = new JObject();
        foreach (var p in traits) data[p.Key.FullId] = new JArray(p.Value.A, p.Value.B, p.Value.Bonus, p.Value.BonusPercent);
        return data;
    }
    public void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion != 1) throw new ArgumentException("Unknown animal genome.");
        foreach (var p in traits)
            if (data[p.Key.FullId] is JArray a)
            {
                if (a.Count != 4) throw new ArgumentException("Invalid saved animal trait.");
                var t = p.Value; t.A = a[0].Value<float>(); t.B = a[1].Value<float>();
                t.Bonus = a[2].Value<float>(); t.BonusPercent = a[3].Value<float>();
            }
    }
}
