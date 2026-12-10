using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Purifier;

/// <summary>Public contract for byproduct attachments installed onto a <see cref="PurifierMachine"/>.</summary>
public interface IPurifierByproductAttachment : IItemComponent
{
    bool IsInstalled { get; }
    bool UsesByproductTray { get; }
    int AddedUnitValue { get; }
    bool AcceptsOutputItem(IGameItem item);
    void OnBeginCycle(PurifierMachine purifier, ItemProcessTrigger trigger);
    void OnChemicalsRemoved(PurifierMachine purifier, IReadOnlyDictionary<ResourceId, int> removedByChemical, ItemProcessTrigger trigger);
}
