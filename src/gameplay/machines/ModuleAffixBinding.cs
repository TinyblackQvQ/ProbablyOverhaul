using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>The contribution of one source, evaluated against the permanent stats of this module.</summary>
public readonly struct ModuleStatModifier
{
    private readonly Func<ModuleStats, ModuleStats> compute;
    private readonly ModuleStats flat;
    private readonly float fraction;

    public ModuleStatModifier(ModuleStats flat = default, float fraction = 0)
    { this.flat = flat; this.fraction = fraction; compute = null; }
    public ModuleStatModifier(Func<ModuleStats, ModuleStats> compute)
    { this.compute = compute ?? throw new ArgumentNullException(nameof(compute)); flat = default; fraction = 0; }
    internal ModuleStats Evaluate(ModuleStats basis) => compute != null ? compute(basis) : flat + basis.Scale(fraction);
}

public enum ModuleLayoutInput { Edges, Neighbours, NeighbourStats }

/// <summary>One attachment of a registered effect. Subscriptions and the modifier source belong to this instance.</summary>
public sealed class ModuleAffixBinding
{
    private readonly IModifiableProperty<ModuleStats, ModuleStatModifier> bonuses;
    private List<Action> cleanup;
    private bool released;
    public IGameItem Module { get; }
    public JObject Data { get; }

    internal ModuleAffixBinding(IGameItem module, JObject data, IModifiableProperty<ModuleStats, ModuleStatModifier> bonuses)
    { Module = module; Data = data; this.bonuses = bonuses; }

    public void SetModifier(ModuleStatModifier modifier)
    {
        if (released) throw new ObjectDisposedException(nameof(ModuleAffixBinding));
        bonuses.SetModifier(this, modifier);
    }
    public void ClearModifier() => bonuses.RemoveModifier(this);

    public void OnRelease(Action action)
    {
        if (released) throw new ObjectDisposedException(nameof(ModuleAffixBinding));
        (cleanup ??= new()).Add(action ?? throw new ArgumentNullException(nameof(action)));
    }

    /// <summary>Bind the current placement immediately or after the outer transfer. A detached module receives an empty layout.</summary>
    public void WatchLayout(ModuleLayoutInput input, Action<ModuleLayout> changed)
    {
        if (released) throw new ObjectDisposedException(nameof(ModuleAffixBinding));
        var watch = new LayoutWatch(Module, input, changed);
        OnRelease(watch.Dispose);
        watch.Start();
    }

    internal void Release()
    {
        if (released) return;
        released = true;
        List<Exception> failures = null;
        if (cleanup != null)
            for (int i = cleanup.Count - 1; i >= 0; i--)
                try { cleanup[i](); } catch (Exception e) { (failures ??= new()).Add(e); }
        cleanup = null;
        ClearModifier();
        if (failures != null) throw new AggregateException(failures);
    }

    private sealed class LayoutWatch : IDisposable
    {
        private readonly IGameItem item;
        private readonly ModuleLayoutInput input;
        private readonly Action<ModuleLayout> changed;
        private readonly DynamicEffect update;
        private readonly Action invalidate;
        private SlotStorage storage;
        private int version;
        private bool first = true;
        private ModuleLayout layout;

        internal LayoutWatch(IGameItem item, ModuleLayoutInput input, Action<ModuleLayout> changed)
        {
            this.item = item;
            this.input = input;
            this.changed = changed ?? throw new ArgumentNullException(nameof(changed));
            update = new DynamicEffect(Refresh, ItemPossession.AfterTransfer);
            invalidate = update.Invalidate;
        }
        internal void Start()
        {
            item.Components.HolderChanged += invalidate;
            invalidate();
        }
        private void Refresh()
        {
            var next = item.Slots();
            if (next?.Holder is not IModuleLayoutHost) next = null;
            bool moved = !ReferenceEquals(next, storage);
            if (moved)
            {
                if (storage != null) storage.LayoutChanged -= invalidate;
                storage = next;
                if (next != null) next.LayoutChanged += invalidate;
            }
            bool installed = next?.Holder is IModuleLayoutHost machine && next.TryGetPlacement(item, out var p) && machine.AcceptsLayoutEffect(p.OriginIndex);
            if (first || moved || version != (next?.Version ?? 0) || installed != layout.Installed)
            {
                var previous = layout;
                ObserveNeighbours(false);
                layout = installed ? new ModuleLayout(item, input != ModuleLayoutInput.Edges) : default;
                version = next?.Version ?? 0;
                ObserveNeighbours(true);
                if (!first && input == ModuleLayoutInput.Edges && previous.Installed == layout.Installed &&
                    previous.Top == layout.Top && previous.Left == layout.Left) return;
            }
            first = false;
            changed(layout);
        }
        private void ObserveNeighbours(bool attach)
        {
            if (input != ModuleLayoutInput.NeighbourStats) return;
            foreach (var neighbour in layout.Neighbours)
            {
                if (neighbour.TryGet<IConfigurableModuleStats>(out var stats))
                {
                    if (attach) stats.BaseStatsChanged += invalidate;
                    else stats.BaseStatsChanged -= invalidate;
                }
                else if (attach) neighbour.Components.InformationChanged += invalidate;
                else neighbour.Components.InformationChanged -= invalidate;
            }
        }
        public void Dispose()
        {
            update.Dispose();
            item.Components.HolderChanged -= invalidate;
            if (storage != null) storage.LayoutChanged -= invalidate;
            ObserveNeighbours(false);
            layout = default;
            storage = null;
        }
    }
}
