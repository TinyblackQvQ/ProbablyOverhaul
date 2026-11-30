using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Chemistry;

public interface IComposableMatter
{
    ChemicalCatalog Catalog { get; }
    long Volume { get; }
    double Temperature { get; }
    long EnergyMillijoules { get; }
    double HeatCapacityMillijoulesPerKelvin { get; }
    int GetAmount(Chemical chemical);
}

/// <summary>A liquid sample as exposed by a container. Mutations go through its owner.</summary>
public interface IItemLiquid : IComposableMatter { }

public readonly struct ChemicalAmount
{
    public Chemical Chemical { get; }
    public int Amount { get; }
    public ChemicalAmount(Chemical chemical, int amount)
    {
        Chemical = chemical ?? throw new ArgumentNullException(nameof(chemical));
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        Amount = amount;
    }
}

/// <summary>Read-only public sample data, in integer µL and one whole-sample temperature. No reaction logic.</summary>
public sealed class GameLiquid : IItemLiquid
{
    private readonly int[] amounts;
    private LiquidThermalState thermal;
    public ChemicalCatalog Catalog { get; }
    public long Volume { get; private set; }
    /// <summary>Changes only when component amounts change. Thermal exchange preserves this revision.</summary>
    public int CompositionVersion { get; private set; }
    public double Temperature => thermal.Temperature;
    public long EnergyMillijoules => thermal.EnergyMillijoules;
    public double HeatCapacityMillijoulesPerKelvin => thermal.Capacity;
    internal LiquidThermalState ThermalState => thermal;

    public GameLiquid(ChemicalCatalog catalog, double temperature = 20,
        IEnumerable<ChemicalAmount> components = null)
    {
        Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        if (!catalog.IsReady) throw new InvalidOperationException("Complete chemical registration before creating samples.");
        ValidateTemperature(temperature);
        amounts = new int[catalog.Count];
        thermal = LiquidThermodynamics.AtTemperature(0, temperature);
        if (components != null)
            foreach (var component in components) SetAmount(component.Chemical, component.Amount);
    }
    public int GetAmount(Chemical chemical) => amounts[Catalog.GetIndex(chemical)];
    internal bool SetAmount(Chemical chemical, int amount) => LiquidThermodynamics.SetAmount(this, chemical, amount);
    internal bool SetTemperature(double temperature) => ApplyThermal(LiquidThermodynamics.AtTemperature(thermal.HeatCapacity, temperature));
    internal bool AddEnergyMillijoules(long amount) => LiquidThermodynamics.AddEnergy(this, amount);
    internal int AmountAt(int index) => amounts[index];
    internal void WriteAmount(int index, int amount)
    {
        if (amounts[index] == amount) return;
        amounts[index] = amount;
        CompositionVersion++;
    }
    internal void WriteSummary(long volume, LiquidThermalState state) { Volume = volume; thermal = state; }
    internal bool ApplyThermal(LiquidThermalState state)
    {
        if (thermal.SameAs(state)) return false;
        thermal = state;
        return true;
    }
    internal bool CopyFrom(GameLiquid source)
    {
        if (source == null || !ReferenceEquals(source.Catalog, Catalog))
            throw new ArgumentException("Samples must use the same catalog.", nameof(source));
        bool amountsChanged = false;
        for (int i = 0; i < amounts.Length; i++)
            if (amounts[i] != source.amounts[i]) { amounts[i] = source.amounts[i]; amountsChanged = true; }
        if (amountsChanged) CompositionVersion++;
        bool changed = amountsChanged || !thermal.SameAs(source.thermal);
        thermal = source.thermal;
        Volume = source.Volume;
        return changed;
    }
    internal bool DiffersFrom(GameLiquid other) => !thermal.SameAs(other.thermal) || !amounts.AsSpan().SequenceEqual(other.amounts);
    internal bool CopyFrom(IItemLiquid source) => CopyFrom(Materialize(source));

    internal static GameLiquid Materialize(IItemLiquid source)
    {
        if (source is GameLiquid sample) return sample;
        if (source == null) throw new ArgumentNullException(nameof(source));
        var copy = new GameLiquid(source.Catalog, source.Temperature);
        for (int i = 0; i < source.Catalog.Count; i++)
        {
            var chemical = source.Catalog.GetAt(i);
            copy.SetAmount(chemical, source.GetAmount(chemical));
        }
        if (copy.Volume != source.Volume) throw new ArgumentException("Liquid volume must equal its component amounts.", nameof(source));
        if (copy.EnergyMillijoules != source.EnergyMillijoules)
            copy.AddEnergyMillijoules(checked(source.EnergyMillijoules - copy.EnergyMillijoules));
        return copy;
    }
    internal static void ValidateTemperature(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
    }
    internal static int CheckedAmount(long value)
    {
        if (value < 0 || value > int.MaxValue) throw new OverflowException("Chemical amount exceeds the nonnegative Int32 range.");
        return (int)value;
    }
}
