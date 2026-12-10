using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Registration-scoped policy governing which recipe chips a programmable printer chip may scan.</summary>
public class ProgrammableChipPolicyDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = new(ResourceId.VanillaSource, "programmable_chip_policy", "default");

    /// <summary>Evaluated during <see cref="IProgrammablePrintChip.CanScan"/> after basic ownership, scannable flag, and duplicate checks.</summary>
    public HandlerSlot<Func<IGameItem, IGameItem, bool>> CanScanTarget { get; }

    public ProgrammableChipPolicyDefinition(ResourceId id, Func<IGameItem, IGameItem, bool> canScanTarget = null)
        : base(id)
    {
        if (id.Kind != "programmable_chip_policy")
            throw new ArgumentException("Expected a programmable_chip_policy resource ID.", nameof(id));
        CanScanTarget = DefineFunction(canScanTarget ?? (static (_, _) => true), nameof(CanScanTarget));
    }
}
