using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

public readonly struct WaterCartridgeStepContext
{
    public WaterTreatmentRule Rule { get; }
    public IItemLiquid Sample { get; }
    public Chemical Chemical { get; }
    public int AvailableMicroliters { get; }
    public int RemainingDurability { get; }

    public WaterCartridgeStepContext(WaterTreatmentRule rule, IItemLiquid sample, Chemical chemical,
        int availableMicroliters, int remainingDurability)
    {
        Rule = rule;
        Sample = sample;
        Chemical = chemical;
        AvailableMicroliters = availableMicroliters;
        RemainingDurability = remainingDurability;
    }
}

public readonly struct WaterCartridgeStepResult
{
    public int RequestedMicroliters { get; }
    public int StepMicroliters { get; }
    public int CostPerStep { get; }

    public WaterCartridgeStepResult(int requestedMicroliters, int stepMicroliters, int costPerStep)
    {
        RequestedMicroliters = Math.Max(0, requestedMicroliters);
        StepMicroliters = Math.Max(1, stepMicroliters);
        CostPerStep = Math.Max(0, costPerStep);
    }
}

/// <summary>Open treatment and particle-size metadata for a chemical across purifiers, cartridges and analyzers.</summary>
public sealed class WaterTreatmentRule : FunctionDefinition
{
    private int particleSize, purifierFloorBasisPoints, cartridgeStep = 1000, cartridgeCost = 2;
    private double cartridgeFloor;

    public ResourceId ChemicalId { get; }

    public int ParticleSize
    {
        get => particleSize;
        set
        {
            RequireEditable();
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            particleSize = value;
        }
    }

    public int PurifierFloorBasisPoints
    {
        get => purifierFloorBasisPoints;
        set
        {
            RequireEditable();
            if ((uint)value > 10000) throw new ArgumentOutOfRangeException(nameof(value));
            purifierFloorBasisPoints = value;
        }
    }

    private bool removeLast;
    public bool RemoveLast { get => removeLast; set { RequireEditable(); removeLast = value; } }
    private bool includedInPurifier = true;
    public bool IncludedInPurifier { get => includedInPurifier; set { RequireEditable(); includedInPurifier = value; } }
    private bool includedInStandardCartridges = true;
    public bool IncludedInStandardCartridges { get => includedInStandardCartridges; set { RequireEditable(); includedInStandardCartridges = value; } }
    private bool purifierOnly;
    /// <summary>When true, <see cref="PurifierRemovalMode.OthersThenPurifierOnly"/> defers this contaminant until non-exclusive contaminants finish within the cycle budget.</summary>
    public bool PurifierOnly { get => purifierOnly; set { RequireEditable(); purifierOnly = value; } }

    public int CartridgeStep
    {
        get => cartridgeStep;
        set
        {
            RequireEditable();
            if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            cartridgeStep = value;
        }
    }

    public int CartridgeCost
    {
        get => cartridgeCost;
        set
        {
            RequireEditable();
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            cartridgeCost = value;
        }
    }

    public double CartridgeFloor
    {
        get => cartridgeFloor;
        set
        {
            RequireEditable();
            if (double.IsNaN(value) || value < 0 || value > 1) throw new ArgumentOutOfRangeException(nameof(value));
            cartridgeFloor = value;
        }
    }

    public HandlerSlot<Func<WaterCartridgeStepContext, WaterCartridgeStepResult>> CartridgeStepHandler { get; }

    public WaterTreatmentRule(ResourceId id, ResourceId chemicalId, int particleSize, int purifierFloorBasisPoints = 0,
        bool removeLast = false, int cartridgeStep = 1000, int cartridgeCost = 2, double cartridgeFloor = 0d,
        bool includedInPurifier = true, bool includedInStandardCartridges = true)
        : base(id)
    {
        if (id.Kind != "water_treatment") throw new ArgumentException("Expected water_treatment resource ID.", nameof(id));
        if (chemicalId.Kind != "chemical") throw new ArgumentException("Expected chemical resource ID.", nameof(chemicalId));
        ChemicalId = chemicalId;
        ParticleSize = particleSize;
        PurifierFloorBasisPoints = purifierFloorBasisPoints;
        RemoveLast = removeLast;
        CartridgeStep = cartridgeStep;
        CartridgeCost = cartridgeCost;
        CartridgeFloor = cartridgeFloor;
        IncludedInPurifier = includedInPurifier;
        IncludedInStandardCartridges = includedInStandardCartridges;
        CartridgeStepHandler = DefineFunction<Func<WaterCartridgeStepContext, WaterCartridgeStepResult>>(
            EvaluateDefaultCartridgeStep, nameof(CartridgeStepHandler));
    }

    public static WaterCartridgeStepResult EvaluateDefaultCartridgeStep(WaterCartridgeStepContext context)
    {
        var rule = context.Rule;
        if (context.AvailableMicroliters <= 0 || context.RemainingDurability <= 0)
            return new WaterCartridgeStepResult(0, rule.CartridgeStep, rule.CartridgeCost);
        int removable = context.AvailableMicroliters - (int)(context.AvailableMicroliters * rule.CartridgeFloor);
        if (removable <= 0)
            return new WaterCartridgeStepResult(0, rule.CartridgeStep, rule.CartridgeCost);
        if (rule.CartridgeCost == 0)
            return new WaterCartridgeStepResult(removable, rule.CartridgeStep, 0);
        int steps = (int)Math.Min(
            ((long)removable + rule.CartridgeStep - 1) / rule.CartridgeStep,
            ((long)context.RemainingDurability + rule.CartridgeCost - 1) / rule.CartridgeCost);
        int requested = Math.Min(removable, steps * rule.CartridgeStep);
        return new WaterCartridgeStepResult(requested, rule.CartridgeStep, rule.CartridgeCost);
    }
}

/// <summary>Published water treatment rules and chemical particle-size metadata for the active load.</summary>
public sealed class WaterTreatmentCatalog : ReadOnlyCollection<WaterTreatmentRule>
{
    private readonly Dictionary<ResourceId, WaterTreatmentRule> byId;
    private readonly Dictionary<ResourceId, WaterTreatmentRule> byChemical;

    internal WaterTreatmentCatalog(IReadOnlyDictionary<ResourceId, WaterTreatmentRule> definitions)
        : base(definitions.Values.ToArray())
    {
        byId = new Dictionary<ResourceId, WaterTreatmentRule>(definitions.Count);
        byChemical = new Dictionary<ResourceId, WaterTreatmentRule>(definitions.Count);
        foreach (var pair in definitions)
        {
            byId[pair.Key] = pair.Value;
            byChemical[pair.Value.ChemicalId] = pair.Value;
        }
    }

    public WaterTreatmentRule this[ResourceId id] => byId[id];
    public bool TryGet(ResourceId id, out WaterTreatmentRule rule) => byId.TryGetValue(id, out rule);
    public bool TryGetChemical(ResourceId chemicalId, out WaterTreatmentRule rule) => byChemical.TryGetValue(chemicalId, out rule);
    public bool TryGetChemical(Chemical chemical, out WaterTreatmentRule rule)
    {
        if (chemical != null) return byChemical.TryGetValue(chemical.Id, out rule);
        rule = null;
        return false;
    }

    public int? GetParticleSize(ResourceId chemicalId) =>
        TryGetChemical(chemicalId, out var rule) ? rule.ParticleSize : null;

    public int? GetParticleSize(Chemical chemical) =>
        TryGetChemical(chemical, out var rule) ? rule.ParticleSize : chemical?.ParticleSize;

    public IReadOnlyList<PurifierContaminant> CreatePurifierContaminants(ChemicalCatalog catalog,
        Predicate<WaterTreatmentRule> filter = null)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        var list = new List<PurifierContaminant>(Count);
        foreach (var rule in this)
        {
            if (!rule.IncludedInPurifier || (filter != null && !filter(rule))) continue;
            if (!catalog.TryGet(rule.ChemicalId, out var chemical)) continue;
            list.Add(new PurifierContaminant(chemical, rule.ParticleSize, rule.RemoveLast, rule.PurifierOnly));
        }
        return list;
    }

    public IReadOnlyList<Chemical> GetResistantChemicals(ChemicalCatalog catalog, Predicate<WaterTreatmentRule> filter = null)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        var list = new List<Chemical>();
        foreach (var rule in this)
        {
            if (!rule.RemoveLast || (filter != null && !filter(rule))) continue;
            if (catalog.TryGet(rule.ChemicalId, out var chemical)) list.Add(chemical);
        }
        return list;
    }

    public WaterFilterRule[] CreateCartridgeRules(ChemicalCatalog catalog, int minimumParticleSize = 0,
        Predicate<WaterTreatmentRule> filter = null)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        var rules = new List<WaterFilterRule>();
        foreach (var rule in this)
        {
            if (!rule.IncludedInStandardCartridges || rule.ParticleSize < minimumParticleSize || (filter != null && !filter(rule)))
                continue;
            if (!catalog.TryGet(rule.ChemicalId, out var chemical)) continue;
            rules.Add(new WaterFilterRule(chemical, rule));
        }
        return rules.ToArray();
    }
}

public readonly struct WaterFilterRule
{
    public Chemical Matter { get; }
    public int Step { get; }
    public int Cost { get; }
    public double Floor { get; }
    public WaterTreatmentRule Treatment { get; }

    public WaterFilterRule(Chemical matter, int step, int cost, double floor)
    {
        Matter = matter ?? throw new ArgumentNullException(nameof(matter));
        if (step <= 0) throw new ArgumentOutOfRangeException(nameof(step));
        if (cost < 0) throw new ArgumentOutOfRangeException(nameof(cost));
        if (double.IsNaN(floor) || floor < 0 || floor > 1) throw new ArgumentOutOfRangeException(nameof(floor));
        Step = step;
        Cost = cost;
        Floor = floor;
        Treatment = null;
    }

    public WaterFilterRule(Chemical matter, WaterTreatmentRule treatment)
    {
        Matter = matter ?? throw new ArgumentNullException(nameof(matter));
        Treatment = treatment ?? throw new ArgumentNullException(nameof(treatment));
        Step = treatment.CartridgeStep;
        Cost = treatment.CartridgeCost;
        Floor = treatment.CartridgeFloor;
    }

    internal WaterCartridgeStepResult Evaluate(IItemLiquid sample, int remainingDurability)
    {
        int available = sample.GetAmount(Matter);
        if (available <= 0 || remainingDurability <= 0)
            return new WaterCartridgeStepResult(0, Step, Cost);
        if (Treatment != null)
            return Treatment.CartridgeStepHandler.Value(new WaterCartridgeStepContext(Treatment, sample, Matter, available, remainingDurability));
        int removable = available - (int)(available * Floor);
        if (removable <= 0) return new WaterCartridgeStepResult(0, Step, Cost);
        if (Cost == 0) return new WaterCartridgeStepResult(removable, Step, 0);
        int steps = (int)Math.Min(((long)removable + Step - 1) / Step, ((long)remainingDurability + Cost - 1) / Cost);
        return new WaterCartridgeStepResult(Math.Min(removable, steps * Step), Step, Cost);
    }
}
