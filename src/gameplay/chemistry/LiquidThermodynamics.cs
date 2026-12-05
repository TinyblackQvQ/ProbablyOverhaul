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

    internal static bool TransferHeatWithPhaseChange(GameLiquid sample, double targetTemperature, long volumeLimit, ref double pendingPhaseHeat)
    {
        if (sample.Volume == 0) { pendingPhaseHeat = 0; return false; }
        double current = sample.Temperature;
        double delta = targetTemperature - current;
        if (delta == 0) return false;
        if (delta > 0) return HeatWithPhaseChange(sample, current, targetTemperature, volumeLimit, ref pendingPhaseHeat);
        return CoolWithPhaseChange(sample, current, targetTemperature, volumeLimit, ref pendingPhaseHeat);
    }

    private static bool HeatWithPhaseChange(GameLiquid sample, double current, double targetTemperature, long volumeLimit, ref double pendingPhaseHeat)
    {
        if (pendingPhaseHeat < 0) pendingPhaseHeat = 0;
        double heatRemaining = (targetTemperature - current) * sample.HeatCapacityMillijoulesPerKelvin;
        bool changed = false;
        var volatiles = sample.Catalog.VolatileChemicals;
        while (sample.Volume > 0 && heatRemaining > 0)
        {
            Chemical boiling = null;
            for (int i = 0; i < volatiles.Length; i++)
            {
                var candidate = volatiles[i];
                if (sample.GetAmount(candidate) > 0 &&
                    (candidate.BoilingProduct != null || candidate.DisappearOnBoiling) &&
                    candidate.EffectiveVolumetricVaporizationHeat > 0)
                { boiling = candidate; break; }
            }
            if (boiling == null || boiling.BoilingPoint.Value > Math.Max(current, targetTemperature)) break;
            double boilTemp = boiling.BoilingPoint.Value;
            if (current < boilTemp)
            {
                heatRemaining -= (boilTemp - current) * sample.HeatCapacityMillijoulesPerKelvin;
                current = boilTemp;
                pendingPhaseHeat = 0;
            }
            else if (current > boilTemp)
            {
                heatRemaining += (current - boilTemp) * sample.HeatCapacityMillijoulesPerKelvin;
                current = boilTemp;
            }
            double availableLatent = heatRemaining + pendingPhaseHeat;
            for (int i = 0; i < volatiles.Length; i++)
            {
                var chem = volatiles[i];
                if (chem.BoilingPoint.Value != boilTemp) continue;
                int avail = sample.GetAmount(chem);
                if (avail <= 0 || chem.BoilingProduct == null && !chem.DisappearOnBoiling) continue;
                double latentPerUl = chem.EffectiveVolumetricVaporizationHeat;
                if (!(latentPerUl > 0)) continue;
                int consume = (int)Math.Min(avail, Math.Floor(availableLatent / latentPerUl));
                int produced = 0;
                if (consume > 0 && chem.BoilingProduct is { } product)
                    ClampConversion(sample, chem, ref consume, product, out produced, volumeLimit);
                if (consume > 0)
                {
                    ApplyPhaseStep(sample, chem, consume, chem.BoilingProduct, produced, boilTemp);
                    availableLatent -= consume * latentPerUl;
                    changed = true;
                }
                if (sample.GetAmount(chem) > 0)
                {
                    changed |= sample.SetTemperature(boilTemp);
                    pendingPhaseHeat = availableLatent;
                    return changed;
                }
            }
            heatRemaining = availableLatent;
            pendingPhaseHeat = 0;
            if (sample.Volume == 0) return true;
        }
        if (sample.Volume == 0) { pendingPhaseHeat = 0; return changed; }
        double cap = sample.HeatCapacityMillijoulesPerKelvin;
        double finalTemp = cap > 0 ? Math.Min(targetTemperature, current + heatRemaining / cap) : targetTemperature;
        pendingPhaseHeat = 0;
        changed |= sample.SetTemperature(finalTemp);
        return changed;
    }

    private static bool CoolWithPhaseChange(GameLiquid sample, double current, double targetTemperature, long volumeLimit, ref double pendingPhaseHeat)
    {
        if (pendingPhaseHeat > 0) pendingPhaseHeat = 0;
        double heatToRemove = (current - targetTemperature) * sample.HeatCapacityMillijoulesPerKelvin;
        bool changed = false;
        var freezers = sample.Catalog.FreezingChemicals;
        while (sample.Volume > 0 && heatToRemove > 0)
        {
            Chemical freezing = null;
            for (int i = 0; i < freezers.Length; i++)
            {
                var candidate = freezers[i];
                if (sample.GetAmount(candidate) > 0 &&
                    (candidate.FreezingProduct != null || candidate.DisappearOnFreezing) &&
                    candidate.EffectiveVolumetricFusionHeat > 0)
                { freezing = candidate; break; }
            }
            if (freezing == null || freezing.FreezingPoint.Value < Math.Min(current, targetTemperature)) break;
            double freezeTemp = freezing.FreezingPoint.Value;
            if (current > freezeTemp)
            {
                heatToRemove -= (current - freezeTemp) * sample.HeatCapacityMillijoulesPerKelvin;
                current = freezeTemp;
                pendingPhaseHeat = 0;
            }
            else if (current < freezeTemp)
            {
                heatToRemove += (freezeTemp - current) * sample.HeatCapacityMillijoulesPerKelvin;
                current = freezeTemp;
            }
            double availableLatent = heatToRemove + (-pendingPhaseHeat);
            for (int i = 0; i < freezers.Length; i++)
            {
                var chem = freezers[i];
                if (chem.FreezingPoint.Value != freezeTemp) continue;
                int avail = sample.GetAmount(chem);
                if (avail <= 0 || chem.FreezingProduct == null && !chem.DisappearOnFreezing) continue;
                double latentPerUl = chem.EffectiveVolumetricFusionHeat;
                if (!(latentPerUl > 0)) continue;
                int consume = (int)Math.Min(avail, Math.Floor(availableLatent / latentPerUl));
                int produced = 0;
                if (consume > 0 && chem.FreezingProduct is { } product)
                    ClampConversion(sample, chem, ref consume, product, out produced, volumeLimit);
                if (consume > 0)
                {
                    ApplyPhaseStep(sample, chem, consume, chem.FreezingProduct, produced, freezeTemp);
                    availableLatent -= consume * latentPerUl;
                    changed = true;
                }
                if (sample.GetAmount(chem) > 0)
                {
                    changed |= sample.SetTemperature(freezeTemp);
                    pendingPhaseHeat = -availableLatent;
                    return changed;
                }
            }
            heatToRemove = availableLatent;
            pendingPhaseHeat = 0;
            if (sample.Volume == 0) return true;
        }
        if (sample.Volume == 0) { pendingPhaseHeat = 0; return changed; }
        double cap = sample.HeatCapacityMillijoulesPerKelvin;
        double finalTemp = cap > 0 ? Math.Max(targetTemperature, current - heatToRemove / cap) : targetTemperature;
        pendingPhaseHeat = 0;
        changed |= sample.SetTemperature(finalTemp);
        return changed;
    }

    internal static void SettleSuperheatedBoiling(LiquidReaction sample)
    {
        var volatiles = sample.Contents.Catalog.VolatileChemicals;
        while (sample.Volume > 0)
        {
            Chemical boiling = null;
            for (int i = 0; i < volatiles.Length; i++)
            {
                var candidate = volatiles[i];
                if (sample.GetAmount(candidate) > 0 && sample.Temperature > candidate.BoilingPoint.Value &&
                    (candidate.BoilingProduct != null || candidate.DisappearOnBoiling) &&
                    candidate.EffectiveVolumetricVaporizationHeat > 0)
                { boiling = candidate; break; }
            }
            if (boiling == null) break;
            double boilTemp = boiling.BoilingPoint.Value;
            double excess = (sample.Temperature - boilTemp) * sample.Contents.HeatCapacityMillijoulesPerKelvin;
            bool clamped = false;
            for (int i = 0; i < volatiles.Length; i++)
            {
                var chem = volatiles[i];
                if (chem.BoilingPoint.Value != boilTemp) continue;
                int avail = sample.GetAmount(chem);
                if (avail <= 0 || chem.BoilingProduct == null && !chem.DisappearOnBoiling) continue;
                double latentPerUl = chem.EffectiveVolumetricVaporizationHeat;
                if (!(latentPerUl > 0)) continue;
                int consume = (int)Math.Min(avail, Math.Floor(excess / latentPerUl));
                if (consume > 0)
                {
                    if (chem.BoilingProduct is { } product)
                    {
                        int produced = Math.Max(1, (int)Math.Min(int.MaxValue - sample.GetAmount(product), Math.Round(consume * chem.Density / product.Density)));
                        sample.TryConvert(chem, consume, product, produced);
                    }
                    else sample.TryConsume(chem, consume);
                    excess -= consume * latentPerUl;
                }
                if (sample.GetAmount(chem) > 0) { clamped = true; break; }
            }
            if (sample.Volume == 0) return;
            double cap = sample.Contents.HeatCapacityMillijoulesPerKelvin;
            sample.Temperature = clamped || !(cap > 0) ? boilTemp : boilTemp + Math.Max(0, excess) / cap;
            if (clamped) return;
        }
    }

    private static void ClampConversion(GameLiquid sample, Chemical source, ref int consume, Chemical target, out int produced, long volumeLimit)
    {
        if (ReferenceEquals(source, target)) { produced = consume; return; }
        double ratio = source.Density / target.Density;
        long want = Math.Max(1L, (long)Math.Round(consume * ratio));
        int currentTarget = sample.GetAmount(target);
        long maxAddByInt = (long)int.MaxValue - currentTarget;
        long maxNetByVolume = volumeLimit == long.MaxValue ? long.MaxValue : volumeLimit - sample.Volume;
        while (consume > 0 && (want > maxAddByInt || want - consume > maxNetByVolume))
        {
            consume--;
            want = consume == 0 ? 0 : Math.Max(1L, (long)Math.Round(consume * ratio));
        }
        produced = (int)want;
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
