using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

/// <summary>Public contract for Module Programmer and Hypertech Module Programmer workstations.</summary>
public interface IModuleProgrammer : IItemComponent
{
    bool IsHypertech { get; }
    int Energy { get; }
    int MaxEnergy { get; }
    int RewriteCost { get; }
    int Charges { get; }
    int MaxCharges { get; }
    bool IsReady { get; }
    IModifiableProperty<int> NightlyRate { get; }
    int HypertechLevel { get; }
    IGameItem InstalledModule { get; }
    bool CanProgram(IGameItem module);
    bool CanRewrite(int slotIndex);
    IReadOnlyList<ResourceId> GetRewriteCandidates(int slotIndex);
    bool TryRewrite(int slotIndex, Random random = null);
    bool CanAbsorbStandard(IGameItem standardProgrammer);
    bool TryAbsorbStandard(IGameItem standardProgrammer);
    event Action<IGameItem, ResourceId?, ResourceId> TraitRewritten;
}
