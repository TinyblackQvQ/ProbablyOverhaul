using System;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Chemistry;

internal static class WaterStock
{
    private static readonly Resources.ResourceId[] contaminants = Array.ConvertAll(
        new[] { "organic_waste", "microbe", "physical_contaminant", "chemical_contaminant", "mineral", "heavy_metal" },
        id => new Resources.ResourceId("ps", "chemical", id));
    private static readonly int[] Ghost = { 20, 15, 10, 30, 15, 10 }, Rust = { 22, 15, 10, 30, 15, 8 };
    private static readonly double[] Gutterflow = { 29.9, 15, 10, 30, 15, .1 };
    private static readonly int[] BaseWater = { 20,10,10,30,15,15 };
    internal static void Fill(IGameItem item, int grade, bool highGhost = false, int? claim = null, bool startingRust = false)
    {
        var container = item.Get<ILiquidContainer>();
        var mix = Sample(container.Contents.Catalog, item.Get<ILiquidCapacity>().Microlitres, grade, highGhost, startingRust);
        if (!container.SetContents(mix)) throw new InvalidOperationException("Bottle refused initial stock.");
        if (item.TryGet<IWaterQualityLabel>(out var label))
            label.SetLabel(claim ?? Purity(mix), false);
    }

    internal static readonly Resources.ResourceId Water = new("ps", "chemical", "water");
    internal static bool Supports(ChemicalCatalog catalog)
    {
        if (!catalog.TryGet(Water, out _)) return false;
        foreach (var id in contaminants)
            if (!catalog.TryGet(id, out _)) return false;
        return true;
    }
    internal static int Purity(IItemLiquid sample) => (int)(sample.GetAmount(sample.Catalog.Get(Water)) * 10000L / sample.Volume);

    internal static GameLiquid Sample(ChemicalCatalog catalog, int capacity, int grade, bool highGhost = false, bool startingRust = false)
    {
        int purity = grade switch {
            0 => GameplayRandom.Current.Next(9990, 10000), 1 => NearLowerEdge(9900,9989),
            5 => GameplayRandom.Current.Next(3500,9000), 2 => NearLowerEdge(9800,9899), 3 when highGhost => GameplayRandom.Current.Next(9700,9800),
            3 => NearLowerEdge(9600,9799), 4 => GameplayRandom.Current.Next(9000, startingRust ? 9201 : 9600),
            _ => throw new ArgumentOutOfRangeException(nameof(grade)) };
        return SampleAtPurity(catalog, capacity, grade, purity);
    }

    internal static GameLiquid SampleAtPurity(ChemicalCatalog catalog, int capacity, int grade, int purity)
    {
        int pure = (int)(((long)capacity * purity + 9999) / 10000);
        var mix = new GameLiquid(catalog);
        mix.SetAmount(catalog.Get(Water), pure);
        var ratios = grade == 4 ? Rust : grade == 2 ? BaseWater : Ghost;
        for (int i = 1; i < ratios.Length; i++)
            mix.SetAmount(catalog.Get(contaminants[i]), (int)((capacity - pure) * (grade == 5 ? Gutterflow[i] / 100 : ratios[i] / 100f)));
        mix.SetAmount(catalog.Get(contaminants[0]), checked(capacity - (int)mix.Volume));
        return mix;
    }

    private static int NearLowerEdge(int minimum,int maximum)
    {
        int span = maximum - minimum;
        for (int i = 0; i < 10; i++)
        {
            double a = Math.Max(1e-9, GameplayRandom.Current.NextDouble()), b = Math.Max(1e-9, GameplayRandom.Current.NextDouble());
            int offset = (int)(-span * .08 * (Math.Log(a) + Math.Log(b)));
            if (offset <= span) return minimum + offset;
        }
        return minimum;
    }
}

/// <summary>A sealed ration empties into a vessel in one pour.</summary>
internal sealed class WaterRation : ItemComponent, IItemTargetTool
{
    private readonly int volume;
    internal WaterRation(int volume) => this.volume = volume;

    public bool CanUseOn(IGameItem target) => target?.TryGet<ILiquidContainer>(out var container) == true &&
        LiquidTransfer.AcceptsPour(target) && WaterStock.Supports(container.Contents.Catalog) && (!target.TryGet<ILiquidCapacity>(out var capacity) || capacity.Microlitres - container.Contents.Volume >= volume);
    public bool TryUseOn(IGameItem target)
    {
        if (target?.Lifecycle != ItemLifecycle.Alive || !LiquidTransfer.AcceptsPour(target) || !target.TryGet<ILiquidContainer>(out var container)) return false;
        var current = container.Contents;
        if (!WaterStock.Supports(current.Catalog)) return false;
        if (target.TryGet<ILiquidCapacity>(out var capacity) && capacity.Microlitres - current.Volume < volume) return false;

        var portion = WaterStock.Sample(current.Catalog, volume, 2);
        int declared = WaterStock.Purity(portion);
        bool labeled = target.TryGet<IWaterQualityLabel>(out var label);
        if (labeled && current.Volume > 0)
            declared = (int)((current.Volume * label.DisplayPurity + (long)volume * declared) / (current.Volume + volume));
        var wear = LiquidTransfer.FilterIncoming(target, portion);
        var mixed = LiquidThermodynamics.Mix(current, portion);
        if (!container.SetContents(mixed, () => { wear?.Invoke(); Owner.Destroy(); return true; })) return false;
        if (labeled) label.SetLabel(declared, false);
        ItemSound.Play(target, PourSound.Pour);
        return true;
    }
}
