using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

/// <summary>How a dedicated module contract contributes permanent stats. Higher priority wins
/// when the same item explicitly binds several dedicated contracts. A universal binding takes precedence.
/// Mutable dedicated modules publish item information changes when their permanent stats change.</summary>
public abstract class ModuleStatReader : FunctionDefinition
{
    public static ContentFlow<DefinitionWriter<ModuleStatReader>, IReadOnlyList<ModuleStatReader>> Definitions { get; } =
        new(new ResourceId("ps", "flow", "module_stat_readers"));
    public int Priority { get; }
    private protected ModuleStatReader(ResourceId id, int priority) : base(id)
    {
        if (id.Kind != "module_stat_reader") throw new ArgumentException("Expected module_stat_reader.", nameof(id));
        Priority = priority;
    }

    public static void Register<T>(RegistrationPlan plan, ResourceId id, Func<T, ModuleStats> read, int priority = 0)
        where T : class, IItemComponent =>
        plan.OnRegister(Definitions, writer => writer.Register(new ModuleStatReader<T>(id, read, priority)));

    internal abstract IItemComponent Find(IGameItem item);
    internal abstract ModuleStats ReadBound(IItemComponent source);
    internal abstract void RegisterInfo(ItemWriter writer, ItemInfoBuilder<IItemComponent> build);

    internal static ModuleStatReader Resolve(IReadOnlyList<ModuleStatReader> readers, IGameItem item, out IItemComponent source)
    {
        for (int i = 0; i < readers.Count; i++)
        {
            var reader = readers[i];
            source = reader.Find(item);
            if (source != null) return reader;
        }
        source = null;
        return null;
    }

    /// <summary>Read base stats, effective contribution, and primary module component for universal or dedicated module contracts.</summary>
    public static bool TryReadStats(IReadOnlyList<ModuleStatReader> readers, IGameItem item,
        out ModuleStats permanent, out ModuleStats contribution, out IItemComponent primary)
    {
        if (item != null)
        {
            if (item.TryGet<IMachineModule>(out var generic))
            {
                permanent = generic.BaseStats;
                contribution = generic.Contribution;
                primary = generic;
                return true;
            }
            if (readers != null && Resolve(readers, item, out var source) is { } reader)
            {
                permanent = contribution = reader.ReadBound(source);
                primary = source;
                return true;
            }
        }
        permanent = contribution = default;
        primary = null;
        return false;
    }

    /// <summary>Read effective contribution stats for an installed module item using universal or dedicated module contracts.</summary>
    public static ModuleStats ReadContribution(IReadOnlyList<ModuleStatReader> readers, IGameItem item) =>
        TryReadStats(readers, item, out _, out var contribution, out _) ? contribution : default;

    internal static ModuleStats Permanent(IReadOnlyList<ModuleStatReader> readers, IGameItem item)
    {
        if (item.TryGet<IMachineModule>(out var generic)) return generic.BaseStats;
        var reader = Resolve(readers, item, out var source);
        return reader?.ReadBound(source) ?? default;
    }
}

public sealed class ModuleStatReader<T> : ModuleStatReader where T : class, IItemComponent
{
    public HandlerSlot<Func<T, ModuleStats>> Read { get; }
    public ModuleStatReader(ResourceId id, Func<T, ModuleStats> read, int priority = 0) : base(id, priority) =>
        Read = DefineFunction(read ?? throw new ArgumentNullException(nameof(read)), nameof(Read));
    internal override IItemComponent Find(IGameItem item) => item.TryGet<T>(out var source) ? source : null;
    internal override ModuleStats ReadBound(IItemComponent source) => Read.Value((T)source);
    internal override void RegisterInfo(ItemWriter writer, ItemInfoBuilder<IItemComponent> build) =>
        writer.ReplaceInfoBuilder<T>((context, component) => build(context, component));
}
