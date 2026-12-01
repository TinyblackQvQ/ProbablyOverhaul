using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed class VanillaItemBehaviorImport
{
    private readonly VanillaItemTargets targets;
    private readonly ChemicalScheduler scheduler;
    internal VanillaItemBehaviorImport(VanillaItemTargets targets, ChemicalScheduler scheduler)
    { this.targets = targets; this.scheduler = scheduler; }

    internal void Bind(ItemDefinition definition, NativeItem sample, Func<NativeItem> factory)
    {
        bool liquid = sample.IsTag("LIQUID_CONTAINER_TAG");
        if (liquid && !BindLiquid(definition, sample)) return;
        bool source = sample.onThisTargetItemFunc != null || sample.onItemTargetItemFunc != null;
        bool receiver = sample.onItemTargetThisFunc != null || sample.onItemTargetItemFunc != null;
        if (!source && !receiver) return;
        if (liquid) targets.Install();
        definition.Extend(builder =>
        {
            var tool = new VanillaTargetTool(targets, factory);
            if (source) builder.Add<IItemTargetTool>(tool);
            if (receiver) builder.Add<IItemDropTarget>(tool);
        });
    }

    private bool BindLiquid(ItemDefinition definition, NativeItem sample)
    {
        int volume = sample.GetTagReadonly("LIQUID_CONTAINER_CAPACITY").GetInt();
        if (volume <= 0) return false;
        var capacity = new LiquidCapacity(volume);
        var starting = new List<ChemicalAmount>();
        var catalog = scheduler.Catalog;
        for (int i = 0; i < catalog.Count; i++)
        {
            var chemical = catalog.GetAt(i);
            if (chemical.Id.Source != ResourceId.VanillaSource) continue;
            var key = "CURRENT_PART_" + chemical.Id.Id.ToUpperInvariant();
            if (sample.modifiedState.dict.TryGetValue(key, out var amount) && amount.valueInt > 0)
                starting.Add(new ChemicalAmount(chemical, amount.valueInt));
        }
        double temperature = sample.IsTag("CONTAINER_TEMP_TAG") ? sample.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble() : 20;
        var initial = new GameLiquid(catalog, temperature, starting);
        var dropper = sample.IsTag("LIQUID_CONTAINER_DROPPER_TAG") ? new LiquidDropper() : null;
        definition.Extend(builder =>
        {
            builder.Add<ILiquidCapacity>(capacity);
            if (dropper != null) builder.Add<LiquidDropper>(dropper);
            new LiquidContainer(scheduler, initial, volume).Register(builder);
        });
        return true;
    }
}

internal sealed partial class VanillaTargetTool : ItemComponent, IItemTargetTool, IItemDropTarget, IOptionalItemStateComponent
{
    private readonly VanillaItemTargets targets;
    internal readonly Func<NativeItem> Factory;
    public ItemDropHandlers OnDropItem { get; }
    internal VanillaTargetTool(VanillaItemTargets targets, Func<NativeItem> factory)
    {
        this.targets = targets;
        Factory = factory;
        OnDropItem = new ItemDropHandlers(this,
            incoming => !HasSourceTool(incoming) && Use(incoming, Owner),
            incoming => !HasSourceTool(incoming) && CanUse(incoming, Owner));
    }

    private static bool HasSourceTool(IGameItem item) =>
        item.TryGet<IItemTargetTool>(out var source) && source is VanillaTargetTool;

    public bool CanUseOn(IGameItem target) => CanUse(Owner, target);
    public bool TryUseOn(IGameItem target) => Use(Owner, target);

    private bool CanUse(IGameItem source, IGameItem target) =>
        !ReferenceEquals(source, target) && targets.TryGet(source, out var a) && targets.TryGet(target, out var b) &&
        (a.onItemTargetItemFunc != null || b.onItemTargetItemFunc != null || a.onThisTargetItemFunc != null || b.onItemTargetThisFunc != null) &&
        a.MayTarget(b) && a.CanTarget(b);

    private bool Use(IGameItem source, IGameItem target) =>
        CanUse(source, target) && targets.TryEdit(source, target, Invoke);

    private static void Invoke(NativeItem a, NativeItem b)
    {
        // REV13 item delegates in GameItem.Target order. PO owns the surrounding inventory and UI dispatch.
        a.onItemTargetItemFunc?.Invoke(a, b);
        b.onItemTargetItemFunc?.Invoke(a, b);
        a.onThisTargetItemFunc?.Invoke(a, b);
        b.onItemTargetThisFunc?.Invoke(a, b);
    }
}
