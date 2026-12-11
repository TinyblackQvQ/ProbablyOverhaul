using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace SupplyPackEntryStyle;

public sealed class ItemSetupEntries : IContentEntryAdapter<Action<ItemWriter, ResourceId>>
{
    public void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<Action<ItemWriter, ResourceId>>> entries)
    {
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            foreach (var entry in entries)
            {
                var id = new ResourceId(items.Source, "item", entry.LocalId);
                entry.Create(id)(items, id);
            }
        });
    }
}
