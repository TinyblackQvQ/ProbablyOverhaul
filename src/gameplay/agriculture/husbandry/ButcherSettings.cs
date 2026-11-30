using System;

namespace ProbablyOverhaul.Agriculture;

public enum HarvestMode { Off, Carcasses, Weight, Age }

public sealed class HarvestRange
{
    public HarvestMode Mode { get; set; }
    public int MinWeight { get; set; }
    public int MaxWeight { get; set; }
    public int MinAge { get; set; }
    public int MaxAge { get; set; }
    public int KeepFemales { get; set; } = 2;
    public int KeepMales { get; set; } = 1;
    public bool CountProtected { get; set; } = true;

    internal static HarvestRange Defaults(bool water) => new HarvestRange
    {
        MinWeight = water ? 600 : 400,
        MaxWeight = water ? 5000 : 1000,
        MinAge = water ? 20 : 10,
        MaxAge = water ? 100 : 30
    };
    internal HarvestRange Copy(bool water)
    {
        var copy = (HarvestRange)MemberwiseClone();
        if (!Enum.IsDefined(typeof(HarvestMode), Mode)) throw new ArgumentException("Invalid harvest mode.");
        copy.MinWeight = Math.Clamp(MinWeight, 100, water ? 5000 : 1000);
        copy.MaxWeight = Math.Clamp(MaxWeight, copy.MinWeight, water ? 5000 : 1000);
        copy.MinAge = Math.Clamp(MinAge, 1, water ? 100 : 30);
        copy.MaxAge = Math.Clamp(MaxAge, copy.MinAge, water ? 100 : 30);
        copy.KeepFemales = Math.Clamp(KeepFemales, 0, 10);
        copy.KeepMales = Math.Clamp(KeepMales, 0, 10);
        return copy;
    }
    internal bool Includes(IHarvestableStock stock, bool water)
    {
        if (Mode == HarvestMode.Weight)
        {
            float weight = stock.Weight;
            return weight >= MinWeight && (MaxWeight == (water ? 5000 : 1000) || weight <= MaxWeight);
        }
        return Mode == HarvestMode.Age && stock.Age >= MinAge && (MaxAge == (water ? 100 : 30) || stock.Age <= MaxAge);
    }
}

public sealed class ButcherSettings
{
    public HarvestRange Land { get; set; } = HarvestRange.Defaults(false);
    public HarvestRange Water { get; set; } = HarvestRange.Defaults(true);
    public bool SparePregnant { get; set; } = true;
    public bool CullSick { get; set; } = true;
    public bool CullPrions { get; set; } = true;
    public bool SpareEggLayers { get; set; } = true;
    public bool FilletCarcasses { get; set; } = true;
    public bool CutsToDispenser { get; set; }
    public bool CollectRoe { get; set; }
    public bool DropOn { get; set; } = true;
    public bool StoreCarcasses { get; set; }

    internal ButcherSettings Copy()
    {
        if (Land == null || Water == null) throw new ArgumentException("Both harvest settings are required.");
        var result = (ButcherSettings)MemberwiseClone();
        result.Land = Land.Copy(false); result.Water = Water.Copy(true);
        return result;
    }
}
