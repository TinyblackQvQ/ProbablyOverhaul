using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace SupplyPackEntryStyle;

public sealed class ChemicalEntries : IContentEntryAdapter<Action<ChemicalWriter, ResourceId>>
{
    public void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<Action<ChemicalWriter, ResourceId>>> entries)
    {
        plan.OnRegister(BuiltInFlows.Chemicals, chemicals =>
        {
            foreach (var entry in entries)
            {
                var id = new ResourceId(chemicals.Source, "chemical", entry.LocalId);
                entry.Create(id)(chemicals, id);
            }
        });
    }
}
