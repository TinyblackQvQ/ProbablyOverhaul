using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Purifier;

/// <summary>The active purifier owns its attachments, the output tray and placement of produced items.</summary>
public interface IPurifierByproductHost : IPurifierMachine
{
    bool HasActiveByproductTray { get; }
    IEnumerable<IGameItem> ByproductItems { get; }
    void AttachByproduct(IPurifierByproductAttachment attachment);
    bool TryStoreByproduct(IGameItem item);
}
