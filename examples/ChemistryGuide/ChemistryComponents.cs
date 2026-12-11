using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ChemistryGuide;

#region custom-dissolver
public sealed class SimpleDissolver : ItemComponent, IItemTargetTool
{
    public bool CanUseOn(IGameItem target)
    {
        if (Owner == null || target == null || ReferenceEquals(Owner, target)) return false;
        if (!Owner.TryGet<IBlendableIngredient>(out var ingredient)) return false;
        if (!target.TryGet<ILiquidContainer>(out var receiver)) return false;
        long limit = target.TryGet<ILiquidCapacity>(out var cap) ? cap.Microlitres : long.MaxValue;
        var sample = ingredient.Composition;
        return sample.Volume > 0
            && sample.Volume <= limit
            && ReferenceEquals(sample.Catalog, receiver.Contents.Catalog);
    }

    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        var sample = Owner.Get<IBlendableIngredient>().Composition;
        var receiver = target.Get<ILiquidContainer>();
        long limit = target.TryGet<ILiquidCapacity>(out var cap) ? cap.Microlitres : long.MaxValue;

        var working = new GameLiquid(receiver.Contents.Catalog, receiver.Contents.Temperature);
        long overflow = receiver.Contents.Volume + sample.Volume - limit;
        var kept = LiquidThermodynamics.Mix(working, receiver.Contents);
        if (overflow > 0)
            LiquidPortion.Withdraw(kept, checked((int)overflow));

        var addition = new List<ChemicalAmount>();
        for (int i = 0; i < sample.Catalog.Count; i++)
        {
            var chem = sample.Catalog.GetAt(i);
            int amount = sample.GetAmount(chem);
            if (amount > 0) addition.Add(new ChemicalAmount(chem, amount));
        }
        var sampleLiquid = new GameLiquid(sample.Catalog, sample.Temperature, addition);
        var mixed = LiquidThermodynamics.Mix(kept, sampleLiquid);
        return receiver.SetContents(mixed, () =>
        {
            Owner.Destroy();
            return true;
        });
    }
}
#endregion

#region solvent-recovery-module
public sealed class SapRecoveryModule : ISolventRecovery, ISharableComponent
{
    private readonly Chemical target;

    public SapRecoveryModule(Chemical target) => this.target = target;

    public ModuleStats Contribution => new(performance: 0, efficiency: -15, quality: 40);

    public bool Recovers(Chemical chemical) => ReferenceEquals(chemical, target);
}
#endregion

#region custom-purifier-module
public sealed class PrecisionMembraneModule : IPurifierModule, ISharableComponent
{
    public int PerformanceBonus => 20;
    public int QualityBonus => 50;
}
#endregion

public static class ChemistryUsageSnippets
{
    #region pour-liquid
    public static int PourUpTo100Ml(IGameItem source, IGameItem target)
    {
        int transferable = LiquidTransfer.TransferAmount(source, target, 100_000);
        if (transferable <= 0) return 0;
        return LiquidTransfer.Pour(source, target, transferable);
    }
    #endregion

    #region thermal-exchange
    public static List<LiquidPhaseChangeEvent> HeatSample(GameLiquid sample, double plateCelsius, double heatMillijoules)
    {
        var events = new List<LiquidPhaseChangeEvent>();
        double pendingPhaseHeat = 0;
        LiquidThermodynamics.ExchangeHeat(
            sample,
            sourceTemperature: plateCelsius,
            heatMillijoules: heatMillijoules,
            volumeLimit: 500_000,
            ref pendingPhaseHeat,
            phaseChanges: events);
        return events;
    }

    public static GameLiquid MixTwoSamples(IItemLiquid first, IItemLiquid second)
    {
        return LiquidThermodynamics.Mix(first, second);
    }
    #endregion

    #region blender-usage
    public static int RunBlender(IGameItem blenderItem)
    {
        return blenderItem.TryGet<IBlender>(out var blender) ? blender.Blend() : 0;
    }
    #endregion

    #region heating-plate-usage
    public static bool HeatTo85Celsius(IGameItem plateItem)
    {
        if (!plateItem.TryGet<IHeatingPlate>(out var plate)) return false;
        plate.SetMode(HeatingMode.High);
        return plate.CanAdjustTarget && plate.SetTarget(85);
    }
    #endregion

    #region finisher-usage
    public static bool RunFinisher(IGameItem finisherItem)
    {
        if (!finisherItem.TryGet<IChemicalFinisher>(out var finisher)) return false;
        if (!finisher.Select(ChemIds.HerbalCapsuleRecipe)) return false;
        if (finisher.Preview.Count <= 0) return false;
        return finisher.TryFinish();
    }
    #endregion
}
