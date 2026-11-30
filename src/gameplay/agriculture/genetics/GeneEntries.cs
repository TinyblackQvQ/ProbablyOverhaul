using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public sealed class PlantGeneEntries : IContentEntryAdapter<IPlantGene>
{
    public void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<IPlantGene>> entries) =>
        GeneEntries.Bind(plan, entries, AgricultureFlows.PlantGenes, AgricultureFlows.PlantKind);
}

public sealed class AnimalGeneEntries : IContentEntryAdapter<IAnimalGene>
{
    public void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<IAnimalGene>> entries) =>
        GeneEntries.Bind(plan, entries, AgricultureFlows.AnimalGenes, AgricultureFlows.AnimalKind);
}

internal static class GeneEntries
{
    internal static void Bind<TGene>(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<TGene>> entries,
        ContentFlow<GeneWriter<TGene>, IReadOnlyDictionary<ResourceId, TGene>> flow, string kind)
        where TGene : class, ICreatureGene
    {
        plan.OnRegister(flow, writer => {
            foreach (var entry in entries)
            {
                var id = new ResourceId(writer.Source, kind, entry.LocalId);
                var gene = entry.Create(id);
                if (gene == null || !id.Equals(gene.Id))
                    throw new InvalidOperationException("Expected the annotated gene factory to create " + id);
                writer.Register(gene);
            }
        });
    }
}
