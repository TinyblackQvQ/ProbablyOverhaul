using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;

namespace ChemistryGuide;

public static class ThermalExchange
{
    public static List<LiquidPhaseChangeEvent> HeatSample(GameLiquid sample, double plateCelsius, double heatMillijoules)
    {
        var events = new List<LiquidPhaseChangeEvent>();
        double pendingPhaseHeat = 0;
        LiquidThermodynamics.ExchangeHeat(
            sample, plateCelsius, heatMillijoules, volumeLimit: 500_000, ref pendingPhaseHeat, phaseChanges: events);
        return events;
    }

    public static GameLiquid MixTwoSamples(IItemLiquid first, IItemLiquid second)
        => LiquidThermodynamics.Mix(first, second);
}
