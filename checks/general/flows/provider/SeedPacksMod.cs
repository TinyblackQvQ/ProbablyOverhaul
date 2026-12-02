using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace SeedPacks;

public sealed class SeedCount : IItemComponent
{
    public int Count { get; }
    public SeedCount(int count) { Count = count; }
}

public sealed class PackWriter
{
    private readonly ContentContext caller;
    private readonly Dictionary<ResourceId, int> packs;
    internal PackWriter(ContentContext caller, Dictionary<ResourceId, int> packs)
    { this.caller = caller; this.packs = packs; }
    public int Count => packs.Count;
    public void Add(string name, int seeds)
    {
        caller.RequireActive();
        if (seeds <= 0) throw new ArgumentOutOfRangeException(nameof(seeds));
        packs.Add(new ResourceId(caller.Source, "item", name), seeds);
    }
}

public sealed class SeedPackEntries : IContentEntryAdapter<int>
{
    public void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<int>> entries)
    {
        string source = plan.Source;
        plan.OnRegister(SeedPacksMod.Packs, packs => {
            foreach (var entry in entries)
                packs.Add(entry.LocalId, entry.Create(new ResourceId(source, "item", entry.LocalId)));
        });
    }
}

public sealed class SeedPacksMod : ContentMod
{
    public static readonly ContentFlow<PackWriter, IReadOnlyList<ItemDefinition>> Packs =
        new(ResourceId.Parse("packs::flow/seed_packs"));
    public SeedPacksMod() : base("packs") { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.Define(Packs, () => new Handler()).After(BuiltInFlows.Categories).Before(BuiltInFlows.Items);
        plan.OnRegister(BuiltInFlows.Items, (items, results) => {
            foreach (var pack in results.Get(Packs)) items.Register(pack);
        });
    }
    private sealed class Handler : IContentFlowHandler<PackWriter, IReadOnlyList<ItemDefinition>>
    {
        private readonly Dictionary<ResourceId, int> packs = new();
        PackWriter IContentFlowHandler<PackWriter, IReadOnlyList<ItemDefinition>>.OpenWriter(ContentContext caller) => new(caller, packs);
        public IReadOnlyList<ItemDefinition> Complete()
        {
            var definitions = new List<ItemDefinition>();
            foreach (var pack in packs)
                definitions.Add(new ItemDefinition(pack.Key, ShapeGrid.SingleCell, b => b.Add<SeedCount>(new SeedCount(pack.Value))));
            return definitions.AsReadOnly();
        }
    }
}
