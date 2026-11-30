using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

/// <summary>The living seed selected by this analyser, available to replacement window builders.</summary>
public interface IPlantAnalyser : IItemComponent { IGameItem Sample { get; } }

internal sealed class PlantAnalyser : IItemTargetTool, IItemInspectionTool, IPlantAnalyser
{
    private WeakReference<IGameItem> scanned;
    internal static void Register(ItemWriter writer)
    {
        var definition = StockItem.Define(writer, "plant_analyser", "Plant Analyser", 200, "Items/items_hydroponic_plant", "plant_analyser", 2, 3, b =>
        {
            var tool = new PlantAnalyser();
            b.Add<IItemTargetTool>(tool); b.Add<IItemInspectionTool>(tool); b.Add<IPlantAnalyser>(tool);
        }, "tool", "farming_supplies");
        writer.SetTargetWindowBuilder(definition.Id, item => item.Get<IPlantAnalyser>().Sample != null,
            item => new ItemHostedWindow(new Unity.PlantAnalyserWindow(item.Get<IPlantAnalyser>().Sample)));
    }
    public bool CanInspect(IGameItem seed) => seed?.Lifecycle == ItemLifecycle.Alive &&
        seed.TryGet<IItemHydroponicSeed>(out _) && seed.Components.Contents == null;
    public bool CanUseOn(IGameItem seed) => CanInspect(seed);
    public bool TryInspect(IGameItem seed)
    {
        if (!CanInspect(seed)) return false;
        if (scanned == null) scanned = new WeakReference<IGameItem>(seed);
        else scanned.SetTarget(seed);
        return true;
    }
    public bool TryUseOn(IGameItem seed) => TryInspect(seed);
    public IGameItem Sample => scanned != null && scanned.TryGetTarget(out var seed) && CanInspect(seed) ? seed : null;
}
