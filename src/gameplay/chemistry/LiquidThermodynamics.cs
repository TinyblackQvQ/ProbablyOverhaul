using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Chemistry;

public enum LiquidPhaseTransition { Boil, Freeze }

public readonly struct LiquidPhaseChangeEvent
{
    public LiquidPhaseTransition Transition { get; }
    public Chemical Chemical { get; }
    public int ConsumedMicrolitres { get; }
    public Chemical Product { get; }
    public int ProducedMicrolitres { get; }
    public double Temperature { get; }

    public LiquidPhaseChangeEvent(LiquidPhaseTransition transition, Chemical chemical, int consumedMicrolitres,
        Chemical product, int producedMicrolitres, double temperature)
    {
        Transition = transition;
        Chemical = chemical ?? throw new ArgumentNullException(nameof(chemical));
        ConsumedMicrolitres = consumedMicrolitres;
        Product = product;
        ProducedMicrolitres = producedMicrolitres;
        Temperature = temperature;
    }
}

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

    /// <summary>Transfer up to <paramref name="heatMillijoules"/> toward <paramref name="sourceTemperature"/> while resolving boiling and freezing phase transitions without crossing <paramref name="sourceTemperature"/>.</summary>
    public static bool ExchangeHeat(GameLiquid sample, double sourceTemperature, double heatMillijoules, long volumeLimit,
        ref double pendingPhaseHeat, List<LiquidPhaseChangeEvent> phaseChanges = null, bool explicitProductsOnly = false)
    {
        if (sample == null) throw new ArgumentNullException(nameof(sample));
        GameLiquid.ValidateTemperature(sourceTemperature);
        if (double.IsNaN(heatMillijoules) || double.IsInfinity(heatMillijoules) || heatMillijoules < 0)
            throw new ArgumentOutOfRangeException(nameof(heatMillijoules), "Heat budget must be non-negative and finite.");
        if (sample.Volume == 0) { pendingPhaseHeat = 0; return false; }
        double current = sample.Temperature;
        double delta = sourceTemperature - current;
        if (delta == 0 || heatMillijoules == 0) return false;
        if (delta > 0) return HeatWithPhaseChange(sample, current, sourceTemperature, heatMillijoules, volumeLimit, ref pendingPhaseHeat, phaseChanges, explicitProductsOnly);
        return CoolWithPhaseChange(sample, current, sourceTemperature, heatMillijoules, volumeLimit, ref pendingPhaseHeat, phaseChanges, explicitProductsOnly);
    }

    internal static bool TransferHeatWithPhaseChange(GameLiquid sample, double targetTemperature, long volumeLimit,
        ref double pendingPhaseHeat, List<LiquidPhaseChangeEvent> phaseChanges = null, bool explicitProductsOnly = false)
    {
        if (sample.Volume == 0) { pendingPhaseHeat = 0; return false; }
        double current = sample.Temperature;
        double delta = Math.Abs(targetTemperature - current);
        if (delta == 0) return false;
        double budget = delta * sample.HeatCapacityMillijoulesPerKelvin;
        if (double.IsInfinity(budget)) budget = double.MaxValue;
        return ExchangeHeat(sample, targetTemperature, budget, volumeLimit, ref pendingPhaseHeat, phaseChanges, explicitProductsOnly);
    }

    private static bool CanBoil(Chemical candidate, bool explicitProductsOnly) =>
        candidate.BoilingProduct != null || (!explicitProductsOnly && candidate.DisappearOnBoiling);

    private static bool CanFreeze(Chemical candidate, bool explicitProductsOnly) =>
        candidate.FreezingProduct != null || (!explicitProductsOnly && candidate.DisappearOnFreezing);

    private static bool IsValidLatent(double latentPerUl) =>
        latentPerUl >= 0 && !double.IsNaN(latentPerUl) && !double.IsInfinity(latentPerUl);

    private static bool HeatWithPhaseChange(GameLiquid sample, double current, double sourceTemperature, double heatRemaining,
        long volumeLimit, ref double pendingPhaseHeat, List<LiquidPhaseChangeEvent> phaseChanges, bool explicitProductsOnly)
    {
        if (double.IsNaN(pendingPhaseHeat) || double.IsInfinity(pendingPhaseHeat) || pendingPhaseHeat < 0) pendingPhaseHeat = 0;
        bool changed = false;
        var volatiles = sample.Catalog.VolatileChemicals;
        double skippedThrough = double.NegativeInfinity;
        int maxIterations = volatiles.Length * 2 + 16;
        while (sample.Volume > 0 && heatRemaining >= 0 && maxIterations-- > 0)
        {
            Chemical boiling = null;
            for (int i = 0; i < volatiles.Length; i++)
            {
                var candidate = volatiles[i];
                if (candidate.BoilingPoint.Value <= skippedThrough) continue;
                if (sample.GetAmount(candidate) > 0 && CanBoil(candidate, explicitProductsOnly) &&
                    IsValidLatent(candidate.EffectiveVolumetricVaporizationHeat))
                { boiling = candidate; break; }
            }
            if (boiling == null) break;
            double boilTemp = boiling.BoilingPoint.Value;
            if (boilTemp > Math.Max(current, sourceTemperature)) break;
            double curCap = sample.HeatCapacityMillijoulesPerKelvin;
            if (current < boilTemp)
            {
                double need = (boilTemp - current) * curCap;
                if (heatRemaining < need)
                {
                    if (heatRemaining > 0 && curCap > 0)
                        current = Math.Min(boilTemp, current + heatRemaining / curCap);
                    heatRemaining = 0;
                    pendingPhaseHeat = 0;
                    break;
                }
                heatRemaining -= need;
                current = boilTemp;
                pendingPhaseHeat = 0;
            }
            else if (current > boilTemp)
            {
                double release = (current - boilTemp) * curCap;
                heatRemaining = double.IsInfinity(heatRemaining + release) ? double.MaxValue : heatRemaining + release;
                current = boilTemp;
            }

            double availableLatent = double.IsInfinity(heatRemaining + pendingPhaseHeat) ? double.MaxValue : heatRemaining + pendingPhaseHeat;
            bool starved = false;
            bool blocked = false;
            bool progressed = false;
            for (int i = 0; i < volatiles.Length; i++)
            {
                var chem = volatiles[i];
                if (chem.BoilingPoint.Value != boilTemp) continue;
                int avail = sample.GetAmount(chem);
                if (avail <= 0 || !CanBoil(chem, explicitProductsOnly)) continue;
                double latentPerUl = chem.EffectiveVolumetricVaporizationHeat;
                if (!IsValidLatent(latentPerUl)) continue;
                int rawConsume = latentPerUl == 0 ? avail : (int)Math.Min(avail, Math.Floor(availableLatent / latentPerUl));
                int consume = rawConsume;
                int produced = 0;
                if (consume > 0 && chem.BoilingProduct is { } product)
                    ClampConversion(sample, chem, ref consume, product, out produced, volumeLimit);
                if (consume > 0)
                {
                    ApplyPhaseStep(sample, chem, consume, chem.BoilingProduct, produced, boilTemp);
                    phaseChanges?.Add(new LiquidPhaseChangeEvent(LiquidPhaseTransition.Boil, chem, consume, chem.BoilingProduct, produced, boilTemp));
                    if (latentPerUl > 0) availableLatent = Math.Max(0, availableLatent - consume * latentPerUl);
                    changed = true;
                    progressed = true;
                }
                if (sample.GetAmount(chem) > 0)
                {
                    if (consume < rawConsume) blocked = true;
                    else starved = true;
                }
            }
            if (sample.Volume == 0) { pendingPhaseHeat = 0; return true; }
            if (starved)
            {
                changed |= sample.SetTemperature(boilTemp);
                pendingPhaseHeat = Math.Max(0, availableLatent);
                return changed;
            }
            heatRemaining = availableLatent;
            pendingPhaseHeat = 0;
            if (blocked && !progressed) skippedThrough = boilTemp;
            else if (heatRemaining <= 0 && current <= boilTemp) break;
        }
        if (sample.Volume == 0) { pendingPhaseHeat = 0; return changed; }
        double cap = sample.HeatCapacityMillijoulesPerKelvin;
        double finalTemp = cap > 0 && heatRemaining > 0
            ? Math.Min(sourceTemperature, current + heatRemaining / cap)
            : Math.Min(sourceTemperature, current);
        pendingPhaseHeat = 0;
        changed |= sample.SetTemperature(finalTemp);
        return changed;
    }

    private static bool CoolWithPhaseChange(GameLiquid sample, double current, double sourceTemperature, double heatToRemove,
        long volumeLimit, ref double pendingPhaseHeat, List<LiquidPhaseChangeEvent> phaseChanges, bool explicitProductsOnly)
    {
        if (double.IsNaN(pendingPhaseHeat) || double.IsInfinity(pendingPhaseHeat) || pendingPhaseHeat > 0) pendingPhaseHeat = 0;
        bool changed = false;
        var freezers = sample.Catalog.FreezingChemicals;
        double skippedThrough = double.PositiveInfinity;
        int maxIterations = freezers.Length * 2 + 16;
        while (sample.Volume > 0 && heatToRemove >= 0 && maxIterations-- > 0)
        {
            Chemical freezing = null;
            for (int i = 0; i < freezers.Length; i++)
            {
                var candidate = freezers[i];
                if (candidate.FreezingPoint.Value >= skippedThrough) continue;
                if (sample.GetAmount(candidate) > 0 && CanFreeze(candidate, explicitProductsOnly) &&
                    IsValidLatent(candidate.EffectiveVolumetricFusionHeat))
                { freezing = candidate; break; }
            }
            if (freezing == null) break;
            double freezeTemp = freezing.FreezingPoint.Value;
            if (freezeTemp < Math.Min(current, sourceTemperature)) break;
            double curCap = sample.HeatCapacityMillijoulesPerKelvin;
            if (current > freezeTemp)
            {
                double need = (current - freezeTemp) * curCap;
                if (heatToRemove < need)
                {
                    if (heatToRemove > 0 && curCap > 0)
                        current = Math.Max(freezeTemp, current - heatToRemove / curCap);
                    heatToRemove = 0;
                    pendingPhaseHeat = 0;
                    break;
                }
                heatToRemove -= need;
                current = freezeTemp;
                pendingPhaseHeat = 0;
            }
            else if (current < freezeTemp)
            {
                double release = (freezeTemp - current) * curCap;
                heatToRemove = double.IsInfinity(heatToRemove + release) ? double.MaxValue : heatToRemove + release;
                current = freezeTemp;
            }

            double stored = -pendingPhaseHeat;
            double availableLatent = double.IsInfinity(heatToRemove + stored) ? double.MaxValue : heatToRemove + stored;
            bool starved = false;
            bool blocked = false;
            bool progressed = false;
            for (int i = 0; i < freezers.Length; i++)
            {
                var chem = freezers[i];
                if (chem.FreezingPoint.Value != freezeTemp) continue;
                int avail = sample.GetAmount(chem);
                if (avail <= 0 || !CanFreeze(chem, explicitProductsOnly)) continue;
                double latentPerUl = chem.EffectiveVolumetricFusionHeat;
                if (!IsValidLatent(latentPerUl)) continue;
                int rawConsume = latentPerUl == 0 ? avail : (int)Math.Min(avail, Math.Floor(availableLatent / latentPerUl));
                int consume = rawConsume;
                int produced = 0;
                if (consume > 0 && chem.FreezingProduct is { } product)
                    ClampConversion(sample, chem, ref consume, product, out produced, volumeLimit);
                if (consume > 0)
                {
                    ApplyPhaseStep(sample, chem, consume, chem.FreezingProduct, produced, freezeTemp);
                    phaseChanges?.Add(new LiquidPhaseChangeEvent(LiquidPhaseTransition.Freeze, chem, consume, chem.FreezingProduct, produced, freezeTemp));
                    if (latentPerUl > 0) availableLatent = Math.Max(0, availableLatent - consume * latentPerUl);
                    changed = true;
                    progressed = true;
                }
                if (sample.GetAmount(chem) > 0)
                {
                    if (consume < rawConsume) blocked = true;
                    else starved = true;
                }
            }
            if (sample.Volume == 0) { pendingPhaseHeat = 0; return true; }
            if (starved)
            {
                changed |= sample.SetTemperature(freezeTemp);
                pendingPhaseHeat = -Math.Max(0, availableLatent);
                return changed;
            }
            heatToRemove = availableLatent;
            pendingPhaseHeat = 0;
            if (blocked && !progressed) skippedThrough = freezeTemp;
            else if (heatToRemove <= 0 && current >= freezeTemp) break;
        }
        if (sample.Volume == 0) { pendingPhaseHeat = 0; return changed; }
        double cap = sample.HeatCapacityMillijoulesPerKelvin;
        double finalTemp = cap > 0 && heatToRemove > 0
            ? Math.Max(sourceTemperature, current - heatToRemove / cap)
            : Math.Max(sourceTemperature, current);
        pendingPhaseHeat = 0;
        changed |= sample.SetTemperature(finalTemp);
        return changed;
    }

    internal static void SettleSuperheatedBoiling(LiquidReaction sample, bool explicitProductsOnly = false)
    {
        var volatiles = sample.Contents.Catalog.VolatileChemicals;
        double skippedThrough = double.NegativeInfinity;
        int maxIterations = volatiles.Length * 2 + 16;
        while (sample.Volume > 0 && maxIterations-- > 0)
        {
            Chemical boiling = null;
            for (int i = 0; i < volatiles.Length; i++)
            {
                var candidate = volatiles[i];
                if (candidate.BoilingPoint.Value <= skippedThrough) continue;
                if (sample.GetAmount(candidate) > 0 && sample.Temperature > candidate.BoilingPoint.Value &&
                    CanBoil(candidate, explicitProductsOnly) &&
                    IsValidLatent(candidate.EffectiveVolumetricVaporizationHeat))
                { boiling = candidate; break; }
            }
            if (boiling == null) break;
            double boilTemp = boiling.BoilingPoint.Value;
            double excess = (sample.Temperature - boilTemp) * sample.Contents.HeatCapacityMillijoulesPerKelvin;
            if (sample.PendingPhaseHeat > 0) excess = double.IsInfinity(excess + sample.PendingPhaseHeat) ? double.MaxValue : excess + sample.PendingPhaseHeat;
            bool starved = false;
            bool blocked = false;
            bool progressed = false;
            for (int i = 0; i < volatiles.Length; i++)
            {
                var chem = volatiles[i];
                if (chem.BoilingPoint.Value != boilTemp) continue;
                int avail = sample.GetAmount(chem);
                if (avail <= 0 || !CanBoil(chem, explicitProductsOnly)) continue;
                double latentPerUl = chem.EffectiveVolumetricVaporizationHeat;
                if (!IsValidLatent(latentPerUl)) continue;
                int rawConsume = latentPerUl == 0 ? avail : (int)Math.Min(avail, Math.Floor(excess / latentPerUl));
                int consume = rawConsume;
                int produced = 0;
                if (consume > 0 && chem.BoilingProduct is { } product)
                    ClampConversion(sample.Contents, chem, ref consume, product, out produced, sample.VolumeLimit);
                if (consume > 0)
                {
                    bool applied = chem.BoilingProduct is { } dst
                        ? sample.TryConvert(chem, consume, dst, produced)
                        : sample.TryConsume(chem, consume);
                    if (applied)
                    {
                        sample.RecordPhaseChange(new LiquidPhaseChangeEvent(LiquidPhaseTransition.Boil, chem, consume, chem.BoilingProduct, produced, boilTemp));
                        if (latentPerUl > 0) excess = Math.Max(0, excess - consume * latentPerUl);
                        progressed = true;
                    }
                    else blocked = true;
                }
                if (sample.GetAmount(chem) > 0)
                {
                    if (consume < rawConsume) blocked = true;
                    else starved = true;
                }
            }
            if (sample.Volume == 0) { sample.PendingPhaseHeat = 0; return; }
            double cap = sample.Contents.HeatCapacityMillijoulesPerKelvin;
            if (starved)
            {
                sample.Temperature = boilTemp;
                sample.PendingPhaseHeat = Math.Max(0, excess);
                sample.RetainPendingPhaseHeat = true;
                return;
            }
            sample.PendingPhaseHeat = 0;
            if (blocked && !progressed)
            {
                skippedThrough = boilTemp;
                continue;
            }
            sample.Temperature = !(cap > 0) ? boilTemp : boilTemp + Math.Max(0, excess) / cap;
        }
    }

    private static bool ConversionFits(int candidate, double ratio, long maxAddByInt, long maxNetByVolume, out int produced)
    {
        if (candidate <= 0) { produced = 0; return true; }
        double raw = Math.Round(candidate * ratio);
        if (double.IsNaN(raw) || double.IsInfinity(raw)) { produced = 0; return false; }
        if (raw < 1.0) raw = 1.0;
        if (raw > maxAddByInt || raw > int.MaxValue) { produced = 0; return false; }
        long want = (long)raw;
        if (want - candidate > maxNetByVolume) { produced = 0; return false; }
        produced = (int)want;
        return true;
    }

    private static void ClampConversion(GameLiquid sample, Chemical source, ref int consume, Chemical target, out int produced, long volumeLimit)
    {
        if (consume <= 0) { consume = 0; produced = 0; return; }
        if (ReferenceEquals(source, target)) { produced = consume; return; }
        double ratio = source.Density / target.Density;
        if (double.IsNaN(ratio) || double.IsInfinity(ratio) || ratio <= 0)
        {
            consume = 0; produced = 0; return;
        }
        long maxAddByInt = (long)int.MaxValue - sample.GetAmount(target);
        long maxNetByVolume = volumeLimit == long.MaxValue ? long.MaxValue : volumeLimit - sample.Volume;
        if (maxAddByInt <= 0) { consume = 0; produced = 0; return; }
        if (ConversionFits(consume, ratio, maxAddByInt, maxNetByVolume, out produced)) return;
        if (maxNetByVolume < 0 && ratio >= 1.0) { consume = 0; produced = 0; return; }
        int lo = 0, hi = consume, best = 0, bestProduced = 0;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (ConversionFits(mid, ratio, maxAddByInt, maxNetByVolume, out int midProduced))
            {
                best = mid;
                bestProduced = midProduced;
                lo = mid + 1;
            }
            else hi = mid - 1;
        }
        consume = best;
        produced = bestProduced;
    }

    private static void ApplyPhaseStep(GameLiquid sample, Chemical source, int consume, Chemical target, int produced, double temperature)
    {
        int srcIdx = sample.Catalog.GetIndex(source);
        int prevSrc = sample.AmountAt(srcIdx);
        int nextSrc = prevSrc - consume;
        var capSum = sample.ThermalState.HeatCapacity.Add(-(long)consume * source.VolumetricHeatCapacity);
        long volume = sample.Volume - consume;
        if (target != null && produced > 0)
        {
            int dstIdx = sample.Catalog.GetIndex(target);
            int prevDst = ReferenceEquals(source, target) ? nextSrc : sample.AmountAt(dstIdx);
            int nextDst = GameLiquid.CheckedAmount((long)prevDst + produced);
            capSum = capSum.Add((long)produced * target.VolumetricHeatCapacity);
            volume += produced;
            if (dstIdx != srcIdx)
            {
                sample.WriteAmount(srcIdx, nextSrc);
                sample.WriteAmount(dstIdx, nextDst);
            }
            else sample.WriteAmount(srcIdx, nextDst);
        }
        else sample.WriteAmount(srcIdx, nextSrc);
        var cap = CapacityForVolume(capSum, volume);
        sample.WriteSummary(volume, volume == 0 ? default : AtTemperature(cap, temperature));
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
