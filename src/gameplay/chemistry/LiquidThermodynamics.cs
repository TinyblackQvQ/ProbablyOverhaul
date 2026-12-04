using System;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Neumaier compensation retains small heat capacities when large components are later removed.</summary>
internal readonly struct HeatCapacitySum
{
    internal double Sum { get; }
    internal double Compensation { get; }
    internal double Total => Sum + Compensation;
    internal HeatCapacitySum(double sum, double compensation = 0) { Sum = sum; Compensation = compensation; }
    internal HeatCapacitySum Add(double value)
    {
        double next = Sum + value;
        double error = Math.Abs(Sum) >= Math.Abs(value) ? (Sum - next) + value : (value - next) + Sum;
        return new HeatCapacitySum(next, Compensation + error);
    }
}

internal readonly struct LiquidThermalState
{
    internal double Temperature { get; }
    internal readonly HeatCapacitySum HeatCapacity;
    internal double Capacity => HeatCapacity.Total;
    internal long EnergyMillijoules { get; }
    internal LiquidThermalState(double temperature, HeatCapacitySum capacity, long energy)
    { Temperature = temperature; HeatCapacity = capacity; EnergyMillijoules = energy; }
    internal bool SameAs(LiquidThermalState other) => Temperature == other.Temperature &&
        HeatCapacity.Sum == other.HeatCapacity.Sum && HeatCapacity.Compensation == other.HeatCapacity.Compensation && EnergyMillijoules == other.EnergyMillijoules;
}

/// <summary>External calculations for 0°C-relative energy. Sample objects only hold the committed data.</summary>
public static class LiquidThermodynamics
{
    internal static LiquidThermalState AtTemperature(double capacity, double temperature) => AtTemperature(new HeatCapacitySum(capacity), temperature);
    internal static LiquidThermalState AtTemperature(HeatCapacitySum capacity, double temperature)
    {
        GameLiquid.ValidateTemperature(temperature); ValidateCapacity(capacity.Total);
        return new LiquidThermalState(temperature, capacity, QuantizeMillijoules(capacity.Total * temperature));
    }
    internal static LiquidThermalState AtEnergy(HeatCapacitySum capacity, long energy, double emptyTemperature)
    {
        ValidateCapacity(capacity.Total);
        if (capacity.Total == 0)
        {
            if (energy != 0) throw new InvalidOperationException("An empty sample cannot hold liquid thermal energy.");
            return AtTemperature(0, emptyTemperature);
        }
        double temperature = energy / capacity.Total; GameLiquid.ValidateTemperature(temperature);
        return new LiquidThermalState(temperature, capacity, energy);
    }
    public static long QuantizeMillijoules(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new OverflowException("Thermal energy must be finite.");
        return checked((long)Math.Round(value, MidpointRounding.ToEven));
    }
    internal static HeatCapacitySum ChangedCapacity(GameLiquid sample, long volume, double change) =>
        CapacityForVolume(sample.ThermalState.HeatCapacity.Add(change), volume);
    internal static HeatCapacitySum CapacityForVolume(HeatCapacitySum capacity, long volume)
    {
        if (volume == 0) return default;
        if (!(capacity.Total > 0) || double.IsInfinity(capacity.Total)) throw new ArithmeticException("Invalid sample heat capacity.");
        return capacity;
    }
    internal static bool SetAmount(GameLiquid sample, Chemical chemical, int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        int index = sample.Catalog.GetIndex(chemical), previous = sample.AmountAt(index);
        if (previous == amount) return false;
        long delta = (long)amount - previous, volume = sample.Volume + delta;
        var capacity = ChangedCapacity(sample, volume, delta * chemical.VolumetricHeatCapacity);
        var state = AtTemperature(capacity, sample.Temperature); // ordinary composition changes preserve gameplay temperature
        sample.WriteAmount(index, amount); sample.WriteSummary(volume, state); return true;
    }
    internal static bool AddEnergy(GameLiquid sample, long delta)
    {
        if (delta == 0) return false;
        long energy = checked(sample.EnergyMillijoules + delta);
        return sample.ApplyThermal(AtEnergy(sample.ThermalState.HeatCapacity, energy, sample.Temperature));
    }
    /// <summary>Return a new mixed sample; never modify either input or publish item events.</summary>
    public static GameLiquid Mix(IItemLiquid first, IItemLiquid second)
    {
        if (first == null || second == null || !ReferenceEquals(first.Catalog, second.Catalog))
            throw new ArgumentException("Mixing requires samples from the same catalog.");
        long energy = checked(first.EnergyMillijoules + second.EnergyMillijoules);
        var result = new GameLiquid(first.Catalog, first.Temperature);
        long volume = 0; HeatCapacitySum capacity = default;
        for (int i = 0; i < first.Catalog.Count; i++)
        {
            var chemical = first.Catalog.GetAt(i);
            int amount = GameLiquid.CheckedAmount((long)first.GetAmount(chemical) + second.GetAmount(chemical));
            result.WriteAmount(i, amount); volume += amount;
            capacity = capacity.Add(amount * chemical.VolumetricHeatCapacity);
        }
        result.WriteSummary(volume, AtEnergy(capacity, energy, first.Temperature));
        return result;
    }
    private static void ValidateCapacity(double capacity)
    {
        if (double.IsNaN(capacity) || double.IsInfinity(capacity) || capacity < 0) throw new ArithmeticException("Invalid sample heat capacity.");
    }
}
