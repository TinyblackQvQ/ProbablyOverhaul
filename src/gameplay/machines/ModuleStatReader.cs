using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

internal static class ModuleStatReader
{
    internal static ModuleStats Permanent(IGameItem item)
    {
        if (item.TryGet<IMachineModule>(out var generic)) return generic.BaseStats;
        if (item.TryGet<IHydroponicModule>(out var crop))
            return new((crop as IHydroponicPerformanceModule)?.PerformancePercent ?? 0, crop.EfficiencyPercent, 0);
        if (item.TryGet<Manufacturing.IPrinterModule>(out var printer)) return new(printer.SpeedPercent, printer.EfficiencyPercent, printer.QualityPercent);
        if (item.TryGet<Manufacturing.IFurnaceModule>(out var furnace)) return new(0, furnace.EfficiencyPercent, 0);
        if (item.TryGet<Agriculture.IPlantDnaModule>(out var dna)) return dna.Contribution;
        if (item.TryGet<Chemistry.ISolventRecovery>(out var solvent)) return solvent.Contribution;
        return item.TryGet<Shop.IAlarmTransmitter>(out var alarm) ? alarm.Contribution : default;
    }
}
