using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>Quick transfer for a workstation in a shop grid. Direct slot access remains available via IItemMachine.</summary>
public interface IWorkstationAccess : IItemMachine, IItemStorageAccess
{
    new int FindInput(IGameItem item);
    new int NextExport();
}

public interface IManualMachineAction : IItemComponent { bool Activate(); }
