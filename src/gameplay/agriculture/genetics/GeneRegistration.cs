using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

/// <summary>Identifies a shared gene definition. Its expression and an individual's state belong to the gameplay that uses it.</summary>
public interface ICreatureGene : IContentDefinition { }
public interface IPlantGene : ICreatureGene { int Complexity { get; } }
public interface IAnimalGene : ICreatureGene { }

public static class AgricultureFlows
{
    public static readonly ContentFlow<GeneWriter<IPlantGene>, IReadOnlyDictionary<ResourceId, IPlantGene>> PlantGenes =
        new(new ResourceId(ResourceId.VanillaSource, "flow", "plant_genes"));
    public static readonly ContentFlow<GeneWriter<IAnimalGene>, IReadOnlyDictionary<ResourceId, IAnimalGene>> AnimalGenes =
        new(new ResourceId(ResourceId.VanillaSource, "flow", "animal_genes"));

    public static readonly ContentFlow<DefinitionWriter<Machines.HydroponicCropDefinition>, PublishedDefinitions<Machines.HydroponicCropDefinition>> HydroponicCrops =
        new(new ResourceId(ResourceId.VanillaSource, "flow", "hydroponic_crops"));

    public static readonly ContentFlow<DefinitionWriter<FishSpeciesDefinition>, PublishedDefinitions<FishSpeciesDefinition>> FishSpecies =
        new(new ResourceId(ResourceId.VanillaSource, "flow", "fish_species"));
    public static readonly ContentFlow<DefinitionWriter<RasRemediationRule>, PublishedDefinitions<RasRemediationRule>> RasRemediations =
        new(new ResourceId(ResourceId.VanillaSource, "flow", "ras_remediations"));

    public static readonly ContentFlow<ContentContext, HandlerSlot<Action<AnimalEnclosureMoveContext>>> EnclosureMovement =
        new(new ResourceId(ResourceId.VanillaSource, "flow", "enclosure_movement"));

    private static readonly MovementHandle runtimeMovement = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FlowResults, HandlerSlot<Action<AnimalEnclosureMoveContext>>> declaringMovement = new();
    private static HandlerSlot<Action<AnimalEnclosureMoveContext>> MovementFor(FlowResults results)
    {
        if (results == null) return null;
        if (results.Contains(EnclosureMovement)) return results.Get(EnclosureMovement);
        return declaringMovement.TryGetValue(results, out var slot) ? slot : null;
    }
    /// <summary>During registration this is the batch's slot, including its current main delegate.
    /// Outside registration the handle dispatches against the moving item's registry.</summary>
    public static HandlerSlot<Action<AnimalEnclosureMoveContext>> EnclosureGrowOrMove =>
        MovementFor(ContentRegistration.Loading?.Results) ?? runtimeMovement;

    private sealed class MovementHandle : HandlerSlot<Action<AnimalEnclosureMoveContext>>
    {
        internal MovementHandle() : base(null, nameof(EnclosureGrowOrMove), static ctx =>
            ctx.Enclosure.GrowOrMove(ctx.Item, ctx.Stage, ctx.WanderChance)) { }
        internal override HandlerSlot<Action<AnimalEnclosureMoveContext>> ForWriter(FunctionWriter writer) =>
            MovementFor(((ContentContext)writer).Results) ?? throw new InvalidOperationException("Register the enclosure movement function before editing it.");
    }

    internal const string PlantKind = "plant_gene", AnimalKind = "animal_gene";

    internal static void Define(RegistrationPlan plan)
    {
        plan.DefineDefinitions(RasRemediations).After(BuiltInFlows.Chemicals).Before(BuiltInFlows.Items);
        plan.DefineDefinitions(HydroponicCrops).Before(BuiltInFlows.Items);
        plan.DefineDefinitions(FishSpecies).Before(BuiltInFlows.Items);
        plan.Define(PlantGenes, () => new Genes<IPlantGene>(PlantKind)).After(BuiltInFlows.Categories).Before(BuiltInFlows.Items);
        plan.Define(AnimalGenes, () => new Genes<IAnimalGene>(AnimalKind)).Before(BuiltInFlows.Items);
        HandlerSlot<Action<AnimalEnclosureMoveContext>> movement = null;
        FlowResults declaringBatch = null;
        plan.Define(EnclosureMovement, context => context, () =>
        {
            declaringMovement.Remove(declaringBatch);
            return movement;
        }).Before(BuiltInFlows.Items);
        plan.OnRegister(EnclosureMovement, writer =>
        {
            movement = writer.DeclareFunction<Action<AnimalEnclosureMoveContext>>(
                static ctx => ctx.Enclosure.GrowOrMoveCore(ctx.Item, ctx.Stage, ctx.WanderChance), nameof(EnclosureGrowOrMove));
            declaringBatch = writer.Results;
            declaringMovement.Add(declaringBatch, movement);
        });
    }

    private sealed class Genes<TGene> : IContentFlowHandler<GeneWriter<TGene>, IReadOnlyDictionary<ResourceId, TGene>>
        where TGene : class, ICreatureGene
    {
        private readonly string kind;
        private readonly Dictionary<ResourceId, TGene> genes = new();
        internal Genes(string kind) { this.kind = kind; }
        public GeneWriter<TGene> OpenWriter(ContentContext context) => new(context, genes, kind);
        public IReadOnlyDictionary<ResourceId, TGene> Complete() => new ReadOnlyDictionary<ResourceId, TGene>(genes);
    }
}

/// <summary>Edits this batch's gene declarations during the owning flow's Register and Post callbacks.</summary>
public sealed class GeneWriter<TGene> : ContentContext where TGene : class, ICreatureGene
{
    private readonly Dictionary<ResourceId, TGene> genes;
    private readonly string kind;
    internal GeneWriter(ContentContext context, Dictionary<ResourceId, TGene> genes, string kind) : base(context)
    { this.genes = genes; this.kind = kind; }

    public bool TryGet(ResourceId id, out TGene definition) => genes.TryGetValue(id, out definition);

    public void Register(TGene definition)
    {
        RequireActive();
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        var id = definition.Id;
        if (id.Kind != kind) throw new ArgumentException($"Expected a {kind} ID, got {id}.", nameof(definition));
        genes[id] = definition;
        Record(id, id, "Definition");
    }

    public bool Remove(ResourceId id)
    {
        RequireActive();
        if (!genes.Remove(id)) return false;
        Record(id, id, "Definition");
        return true;
    }
}
