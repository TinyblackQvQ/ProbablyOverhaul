using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public readonly struct RasRemediationStepContext
{
    public RasRemediationRule Rule { get; }
    public GameLiquid Sample { get; }
    public Chemical Chemical { get; }
    public Chemical Replacement { get; }
    public int CleanWaterMicroliters { get; }
    public int AvailableMicroliters { get; }
    public int RemainingCapacityMicroliters { get; }

    public RasRemediationStepContext(RasRemediationRule rule, GameLiquid sample, Chemical chemical, Chemical replacement,
        int cleanWaterMicroliters, int availableMicroliters, int remainingCapacityMicroliters)
    {
        Rule = rule;
        Sample = sample;
        Chemical = chemical;
        Replacement = replacement;
        CleanWaterMicroliters = cleanWaterMicroliters;
        AvailableMicroliters = availableMicroliters;
        RemainingCapacityMicroliters = remainingCapacityMicroliters;
    }
}

/// <summary>Open rule declaring a contaminant removed by biological/RAS species remediation and its target floor.</summary>
public sealed class RasRemediationRule : FunctionDefinition
{
    private int floorBasisPoints;
    public ResourceId ChemicalId { get; }
    private ResourceId replacement = new(ResourceId.VanillaSource, "chemical", "water");
    public ResourceId ReplacementChemicalId { get => replacement; set { RequireEditable(); replacement = value; } }
    private int priority;
    public int Priority { get => priority; set { RequireEditable(); priority = value; } }

    public int FloorBasisPoints
    {
        get => floorBasisPoints;
        set
        {
            RequireEditable();
            if ((uint)value > 10000) throw new ArgumentOutOfRangeException(nameof(value));
            floorBasisPoints = value;
        }
    }

    public HandlerSlot<Func<RasRemediationStepContext, int>> RemediateHandler { get; }

    public RasRemediationRule(ResourceId id, ResourceId chemicalId, int floorBasisPoints, int priority = 0,
        ResourceId? replacementChemicalId = null, Func<RasRemediationStepContext, int> remediate = null)
        : base(id)
    {
        if (id.Kind != "ras_remediation")
            throw new ArgumentException("Expected ras_remediation resource ID.", nameof(id));
        if (chemicalId.Kind != "chemical")
            throw new ArgumentException("Expected chemical resource ID.", nameof(chemicalId));
        ChemicalId = chemicalId;
        if (replacementChemicalId.HasValue) ReplacementChemicalId = replacementChemicalId.Value;
        FloorBasisPoints = floorBasisPoints;
        Priority = priority;
        RemediateHandler = DefineFunction<Func<RasRemediationStepContext, int>>(
            remediate ?? DefaultRemediateAmount, nameof(RemediateHandler));
    }

    public static int DefaultRemediateAmount(RasRemediationStepContext context)
    {
        if (context.RemainingCapacityMicroliters <= 0 || context.CleanWaterMicroliters <= 0) return 0;
        int floor = (int)((long)context.CleanWaterMicroliters * context.Rule.FloorBasisPoints / 10000);
        return Math.Clamp(context.AvailableMicroliters - floor, 0, context.RemainingCapacityMicroliters);
    }
}

public sealed class RasProcessContext
{
    public IRasMachine Machine { get; }
    public ItemProcessTrigger Trigger { get; }
    public bool Execute { get; }

    public RasProcessContext(IRasMachine machine, ItemProcessTrigger trigger, bool execute)
    {
        Machine = machine;
        Trigger = trigger;
        Execute = execute;
    }
}

public sealed class RasTreatmentContext
{
    public IRasMachine Machine { get; }
    public ILiquidContainer Liquid { get; }
    public float WasteMl { get; }
    public float RemediationMl { get; }
    public bool Powered { get; }
    public int TankCapacityMicrolitres { get; }
    public IReadOnlyList<IGameItem> Residents { get; }

    public RasTreatmentContext(IRasMachine machine, ILiquidContainer liquid, float wasteMl, float remediationMl,
        bool powered, int tankCapacityMicrolitres, IReadOnlyList<IGameItem> residents)
    {
        Machine = machine;
        Liquid = liquid;
        WasteMl = wasteMl;
        RemediationMl = remediationMl;
        Powered = powered;
        TankCapacityMicrolitres = tankCapacityMicrolitres;
        Residents = residents;
    }
}
