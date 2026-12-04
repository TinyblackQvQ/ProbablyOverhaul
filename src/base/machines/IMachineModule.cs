using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

public readonly struct ModuleStats : IEquatable<ModuleStats>
{
    public int Performance { get; }
    public int Efficiency { get; }
    public int Quality { get; }
    public ModuleStats(int performance, int efficiency, int quality)
    { Performance = performance; Efficiency = efficiency; Quality = quality; }
    public bool Equals(ModuleStats other) => Performance == other.Performance && Efficiency == other.Efficiency && Quality == other.Quality;
    private static int Bounded(double value) => (int)Math.Clamp(value,int.MinValue,int.MaxValue);
    public ModuleStats Scale(float scale) => new(Bounded((double)Performance*scale),Bounded((double)Efficiency*scale),Bounded((double)Quality*scale));
    public static ModuleStats operator +(ModuleStats a, ModuleStats b) => new(Bounded((long)a.Performance+b.Performance),
        Bounded((long)a.Efficiency+b.Efficiency),Bounded((long)a.Quality+b.Quality));
    internal static ModuleStats FromBay(SlotStorage slots, SlotGrid bay)
    {
        ModuleStats stats = default;
        foreach (var placed in slots.Contents)
            if (bay.ContainsIndex(placed.OriginIndex) && placed.Item.TryGet<IMachineModule>(out var module)) stats += module.Contribution;
        return stats;
    }
    internal JArray Save() => new(Performance,Efficiency,Quality);
    internal static ModuleStats Read(JToken row) => new(row[0].Value<int>(),row[1].Value<int>(),row[2].Value<int>());
}

/// <summary>Common stats accepted by machines with a universal module bay.</summary>
public interface IMachineModule : IItemComponent
{
    ModuleStats BaseStats { get; }
    ModuleStats Contribution { get; }
}
