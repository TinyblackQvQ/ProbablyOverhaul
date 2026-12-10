using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>Public contract for an overnight repackaging tool that reduces the heat of orthogonally adjacent stolen items.</summary>
public interface IRepackager : IItemComponent
{
    int HeatUpgrades { get; }
    int PowerUpgrades { get; }
    int MaxHeatUpgrades { get; }
    int MaxPowerUpgrades { get; }
    int MaxSidesCounted { get; }
    IModifiableProperty<int> HeatPerSide { get; }
    IModifiableProperty<int> PowerDrawProperty { get; }
    int AddedUnitValue { get; }
    int ComputeHeatReduction(IGameItem target, int touchingSides);
    event Action<IGameItem, int> HeatReduced;
}
