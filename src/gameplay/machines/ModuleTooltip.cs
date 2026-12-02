using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

/// <summary>Shop readouts use the same stats as the machine consuming the module.</summary>
internal sealed class ModuleTooltip
{
    private readonly TextRef header, bullet, basis, stuck;
    private readonly TextRef[] names;
    private readonly ConditionalWeakTable<IGameItem, Snapshot> snapshots = new();
    private static readonly Regex Prefix = new(@"^\s*[-–—•](?!\d)\s*");

    private sealed class Snapshot
    {
        internal long Revision = -1;
        internal ModuleStats Base, Current;
        internal bool Stuck;
        internal IItemComponent Primary;
        internal IMachineModule Universal;
        internal int InformationVersion;
        internal ItemInfo Rows;
    }
    internal ModuleTooltip(ItemWriter writer)
    {
        var text = writer.Texts.ForSource(writer.Source);
        var id = new ResourceId(writer.Source, "tooltip", "module");
        TextRef Label(string field) => text.Bind(id, field);
        header = Label("header"); bullet = Label("bullet"); basis = Label("base"); stuck = Label("stuck");
        names = new[] { Label("performance"), Label("efficiency"), Label("quality") };
        writer.ReplaceInfoBuilder<IMachineModule>(Read);
        writer.ReplaceInfoBuilder<IPlantDnaModule>(Read);
        writer.ReplaceInfoBuilder<IHydroponicModule>(Read);
        writer.ReplaceInfoBuilder<IPrinterModule>(Read);
        writer.ReplaceInfoBuilder<IPurifierModule>(Read);
        writer.ReplaceInfoBuilder<IFurnaceModule>(Read);
        writer.ReplaceInfoBuilder<IChemistryModule>(Read);
        writer.ReplaceInfoBuilder<IAlarmTransmitter>(Read);
        writer.ReplaceInfoBuilder<ISolventRecovery>(Read);
    }

    private ItemInfo Read(IGameItem item, IItemComponent source)
    {
        var snapshot = snapshots.GetOrCreateValue(item);
        if (snapshot.Primary == null)
        {
            item.TryGet<IMachineModule>(out snapshot.Universal);
            snapshot.Primary = snapshot.Universal ?? source;
        }
        if (!ReferenceEquals(snapshot.Primary, source)) return default;
        if (snapshot.Universal is { } generic) return Build(item, snapshot, generic.BaseStats, generic.Contribution);
        ModuleStats stats = source switch
        {
            IPlantDnaModule dna => dna.Contribution,
            IHydroponicModule crop => new((crop as IHydroponicPerformanceModule)?.PerformancePercent ?? 0, crop.EfficiencyPercent, 0),
            IPrinterModule printer => new(printer.SpeedPercent, printer.EfficiencyPercent, printer.QualityPercent),
            IPurifierModule purifier => new(purifier.PerformanceBonus, 0, purifier.QualityBonus),
            IFurnaceModule furnace => new(0, furnace.EfficiencyPercent, 0),
            IAlarmTransmitter alarm => alarm.Contribution,
            ISolventRecovery solvent => solvent.Contribution,
            _ => default
        };
        return Build(item, snapshot, stats, stats);
    }

    private static bool Same(ModuleStats a, ModuleStats b) => a.Performance == b.Performance && a.Efficiency == b.Efficiency && a.Quality == b.Quality;
    private string Signed(int value) => value.ToString("+0;-0;0", header.Culture) + "%";

    private ItemInfo Build(IGameItem item, Snapshot cached, ModuleStats permanent, ModuleStats current)
    {
        int informationVersion = item.Components.InformationVersion;
        bool jammed = item.TryGet<IModuleFastening>(out var clip) && clip.Stuck;
        if (cached.InformationVersion == informationVersion && cached.Revision == header.Revision && cached.Stuck == jammed && Same(permanent, cached.Base) && Same(current, cached.Current))
            return cached.Rows;
        var rows = new List<ItemInfoEntry>(6) { new(header.Value, null, ModuleAffixText.Header) };
        Stat(0, permanent.Performance, current.Performance);
        Stat(1, permanent.Efficiency, current.Efficiency);
        Stat(2, permanent.Quality, current.Quality);
        if (item.TryGet<IModuleEffectDescription>(out var effect))
        {
            var value = effect.Description;
            foreach (string line in value.Replace("\r\n", "\n").Split('\n'))
            {
                var body = Prefix.Replace(line, "").TrimEnd();
                if (body.Length != 0) rows.Add(new(bullet.Format(body), null, ModuleAffixText.Bonus));
            }
        }
        if (jammed) rows.Add(new(stuck.Value, null, ModuleAffixText.Stuck));
        cached.Rows = new ItemInfo(rows.ToArray()); cached.Revision = header.Revision;
        cached.InformationVersion = informationVersion;
        cached.Base = permanent; cached.Current = current; cached.Stuck = jammed;
        return cached.Rows;

        void Stat(int index, int original, int effective)
        {
            if (original == 0 && effective == 0) return;
            string line = bullet.Format(names[index].Value + " " + Signed(effective));
            if (original != effective) line += " (" + basis.Value + ": " + Signed(original) + ")";
            rows.Add(new(line, null, effective >= 0 ? ModuleAffixText.Bonus : ModuleAffixText.Penalty));
        }
    }
}
