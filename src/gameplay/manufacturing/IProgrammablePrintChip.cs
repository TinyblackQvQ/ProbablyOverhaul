using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Public contract for a programmable 3D printer chip that non-destructively scans, stores, activates, and deletes print recipes.</summary>
public interface IProgrammablePrintChip : IPrintProgram
{
    IReadOnlyList<ResourceId> Memory { get; }
    ResourceId? ActiveChipId { get; }
    bool HasActiveProgram { get; }
    bool IsBusy { get; }
    bool CanScan(IGameItem target);
    bool TryScan(IGameItem target);
    int ScanAllOwned(Player player);
    bool CanActivate(ResourceId chipId);
    bool TryActivate(ResourceId chipId);
    bool CanDelete(ResourceId chipId);
    bool TryDelete(ResourceId chipId);
    string ResolveRecipeDisplayName(ResourceId chipId);
    bool IsRecipeKnown(ResourceId chipId);
    event Action Changed;
}
