using System;
using ProbablyOverhaul.Chemistry;

namespace ProbablyOverhaul.Machines;

public sealed class HydroponicWaterCycleContext
{
    public HydroponicDefinition Machine { get; }
    public IItemHydroponicSeed Seed { get; }
    public GameLiquid Sample { get; }
    public int Steps { get; }

    public HydroponicWaterCycleContext(HydroponicDefinition machine, IItemHydroponicSeed seed, GameLiquid sample, int steps)
    {
        Machine = machine;
        Seed = seed;
        Sample = sample;
        Steps = steps;
    }
}

public static class HydroponicWater
{
    public static int PrepareCycle(HydroponicWaterCycleContext context) =>
        PrepareCycle(context.Machine, context.Seed, context.Sample, context.Steps);

    // Progress steps consume minerals. Only the whole night draws the proportional liquid amount.
    public static int PrepareCycle(HydroponicDefinition machine, IItemHydroponicSeed seed, GameLiquid sample, int steps)
    {
        var crop = seed.Crop;
        int pureWater = sample.GetAmount(machine.Water);
        int mineral = sample.GetAmount(machine.Mineral);
        long min = (long)crop.NutrientLevel - crop.NutrientRange;
        long max = (long)crop.NutrientLevel + crop.NutrientRange;
        // Concentration falls monotonically. Count the steps in each damage band, even for modded speeds.
        long nutrientHarm;
        if (pureWater == 0 || crop.MineralUsePerStep == 0)
        {
            int level = Concentration(pureWater, mineral);
            nutrientHarm = (long)steps * (level < min ? 100 : level > max ? 50 : 0);
        }
        else
        {
            int StepsAtOrAbove(long threshold)
            {
                if (threshold <= 0) return steps;
                if (threshold > 1_000_000) return 0;
                long required = ((long)pureWater * threshold + 9999) / 10000;
                if (mineral < required) return 0;
                return (int)Math.Min(steps, 1 + (mineral - required) / crop.MineralUsePerStep);
            }
            nutrientHarm = 50L * StepsAtOrAbove(max + 1) + 100L * (steps - StepsAtOrAbove(min));
            mineral = (int)Math.Max(0L, mineral - (long)steps * crop.MineralUsePerStep);
        }
        sample.SetAmount(machine.Mineral, mineral);

        long contaminantHarm = 0;
        foreach (var contaminant in machine.Contaminants)
        {
            int concentration = Concentration(pureWater, sample.GetAmount(contaminant));
            var effective = (int)Math.Min(1000000, Math.Round(concentration * crop.ContaminantSensitivity));
            contaminantHarm += (int)Math.Min(int.MaxValue, Damage(effective) * crop.ContaminantEffect);
        }
        int health = seed.IsGrowing ? seed.HealthPoints : crop.StartingHealth * 100;
        // At most this much damage is representable by the saved score. Clamp before multiplying.
        long representable = (long)health - int.MinValue;
        long cappedHarm = Math.Min(nutrientHarm, representable);
        cappedHarm += contaminantHarm > (representable - cappedHarm) / steps
            ? representable - cappedHarm : contaminantHarm * steps;

        LiquidPortion.Withdraw(sample, (int)Math.Min(int.MaxValue, crop.WaterPerNight));
        return (int)(health - cappedHarm);
    }

    private static int Concentration(int pureWater, int part) =>
        part <= 0 ? 0 : pureWater == 0 ? 1000000 : (int)Math.Min(1000000, part * 10000L / pureWater);

    public static int Damage(int value)
    {
        if (value <= 10) return 0;
        if (value <= 15) return 15;
        if (value <= 20) return 20;
        if (value <= 25) return 30;
        if (value <= 30) return 40;
        if (value <= 40) return 60;
        if (value <= 60) return 80;
        if (value <= 100) return 160;
        return value <= 200 ? 320 : 640;
    }
}
