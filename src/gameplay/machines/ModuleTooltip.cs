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
    private readonly Dictionary<ResourceId, (TextRef Text, object[] Args)> effects = new();
    private readonly ConditionalWeakTable<IGameItem, Snapshot> snapshots = new();
    private static readonly Regex Prefix = new(@"^\s*[-–—•](?!\d)\s*");

    private sealed class Snapshot
    {
        internal long Revision = -1;
        internal ModuleStats Base, Current;
        internal bool Stuck;
        internal ItemInfo Rows;
    }
    internal ModuleTooltip(ItemWriter writer)
    {
        var text = writer.Texts.ForSource(writer.Source);
        var id = new ResourceId(writer.Source, "tooltip", "module");
        TextRef Label(string field) => text.Bind(id, field);
        header = Label("header"); bullet = Label("bullet"); basis = Label("base"); stuck = Label("stuck");
        names = new[] { Label("performance"), Label("efficiency"), Label("quality") };
        void Effect(string itemId, params object[] args)
        {
            var item = StockItem.Item(itemId);
            effects.Add(item, (text.Bind(item, "module_effect"), args));
        }
        Effect("farm_module_smuggler");
        Effect("evaporator_module_solvent_recovery");
        Effect("dna_manipulator_module_stabilizer");
        Effect("dna_manipulator_module_positive_filter");
        Effect("dna_manipulator_module_negative_filter");
        Effect("dna_manipulator_module_precision");
        Effect("printer_module_melee_batch", 1);
        Effect("printer_module_cnc");
        Effect("printer_module_metal");
        Effect("alarm_module_transmitter", 1);
        Effect("furnace_module_blast");
        Effect("furnace_module_junk", 6, 4);
        Effect("farm_module_hydroreed_filter", 1);
        Effect("farm_module_fillerweed_production", 4);
        Effect("farm_module_nightmare_cap");
        Effect("farm_module_dream_cap", 2);
        Effect("farm_module_nutrifruit", 1);
        Effect("farm_module_kotton_loom");
        writer.ReplaceInfoBuilder<IMachineModule>((item, m) => Build(item, m.BaseStats, m.Contribution));
        writer.ReplaceInfoBuilder<IPlantDnaModule>((item, m) => Fixed(item, m.Contribution));
        writer.ReplaceInfoBuilder<IHydroponicModule>((item, m) =>
            item.TryGet<IHydroponicModule>(out var installed) && ReferenceEquals(m, installed) ? Fixed(item, ModuleStats.Permanent(item)) : default);
        writer.ReplaceInfoBuilder<IPrinterModule>((item, m) => Fixed(item, ModuleStats.Permanent(item)));
        writer.ReplaceInfoBuilder<IFurnaceModule>((item, m) => Fixed(item, ModuleStats.Permanent(item)));
        writer.ReplaceInfoBuilder<IChemistryModule>((item, _) => Fixed(item, default));
        writer.ReplaceInfoBuilder<IAlarmTransmitter>((item, m) => Fixed(item, m.Contribution));
        writer.ReplaceInfoBuilder<ISolventRecovery>((item, m) => Fixed(item, m.Contribution));
    }

    private ItemInfo Fixed(IGameItem item, ModuleStats stats) => Build(item, stats, stats);
    private static bool Same(ModuleStats a, ModuleStats b) => a.Performance == b.Performance && a.Efficiency == b.Efficiency && a.Quality == b.Quality;
    private string Signed(int value) => value.ToString("+0;-0;0", header.Culture) + "%";

    private ItemInfo Build(IGameItem item, ModuleStats permanent, ModuleStats current)
    {
        var cached = snapshots.GetOrCreateValue(item);
        bool jammed = item.TryGet<IModuleFastening>(out var clip) && clip.Stuck;
        if (cached.Revision == header.Revision && cached.Stuck == jammed && Same(permanent, cached.Base) && Same(current, cached.Current))
            return cached.Rows;
        var rows = new List<ItemInfoEntry>(6) { new(header.Value, null, ModuleAffixText.Header) };
        Stat(0, permanent.Performance, current.Performance);
        Stat(1, permanent.Efficiency, current.Efficiency);
        Stat(2, permanent.Quality, current.Quality);
        if (effects.TryGetValue(item.Definition.Id, out var effect))
        {
            var value = effect.Args.Length == 0 ? effect.Text.Value : effect.Text.Format(effect.Args);
            foreach (string line in value.Replace("\r\n", "\n").Split('\n'))
            {
                var body = Prefix.Replace(line, "").TrimEnd();
                if (body.Length != 0) rows.Add(new(bullet.Format(body), null, ModuleAffixText.Bonus));
            }
        }
        if (jammed) rows.Add(new(stuck.Value, null, ModuleAffixText.Stuck));
        cached.Rows = new ItemInfo(rows.ToArray()); cached.Revision = header.Revision;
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
