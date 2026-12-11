using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Items;

public static class ItemContents
{
    /// <summary>Collect a physical item and its contents, including locked and unplaced items, once per instance.</summary>
    public static void CollectTree(IGameItem item, ISet<IGameItem> found)
    {
        if (found == null) throw new ArgumentNullException(nameof(found));
        if (item == null || !found.Add(item)) return;
        if (item.Components.Contents is { } contents)
            foreach (var child in contents.PhysicalChildren) CollectTree(child, found);
        if (item.TryGet<IUnplacedItemContents>(out var pending))
            foreach (var child in pending.UnplacedItems) CollectTree(child, found);
    }
}
