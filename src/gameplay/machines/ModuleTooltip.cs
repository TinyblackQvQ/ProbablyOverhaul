using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

/// <summary>Shop readouts use the same stats as the machine consuming the module.</summary>
internal sealed class ModuleTooltip
{
    private readonly IReadOnlyList<ModuleStatReader> readers;
    private readonly TextRef header, bullet, basis, stuck;
    private readonly TextRef[] names;
    private readonly ConditionalWeakTable<IGameItem, Snapshot> snapshots = new();
    private static readonly Regex Prefix = new(@"^\s*[-–—•](?!\d)\s*");

    private sealed class Snapshot
    {
        internal long Revision { get; set; } = -1;
        internal ModuleStats Base, Current;
        internal bool Stuck { get; set; }
        internal bool Resolved { get; set; }
        internal IItemComponent Primary;
        internal IMachineModule Universal;
        internal ModuleStatReader Reader;
        internal int InformationVersion { get; set; }
        internal ItemInfo Rows;
    }
    internal ModuleTooltip(ItemWriter writer)
    {
        var text = writer.Texts.ForSource(writer.Source);
        var id = new ResourceId(writer.Source, "tooltip", "module");
        TextRef Label(string field) => text.Bind(id, field);
        header = Label("header"); bullet = Label("bullet"); basis = Label("base"); stuck = Label("stuck");
        names = new[] { Label("performance"), Label("efficiency"), Label("quality") };
        readers = writer.Results.Get(ModuleStatReader.Definitions);
        foreach (var reader in readers) reader.RegisterInfo(writer, Read);
        writer.ReplaceInfoBuilder<IMachineModule>(Read);
    }

    private ItemInfo Read(ItemInfoContext context, IItemComponent source)
    {
        var item = context.Item;
        var snapshot = snapshots.GetOrCreateValue(item);
        if (!snapshot.Resolved)
        {
            snapshot.Resolved = true;
            item.TryGet<IMachineModule>(out snapshot.Universal);
            if (snapshot.Universal != null) snapshot.Primary = snapshot.Universal;
            else snapshot.Reader = ModuleStatReader.Resolve(readers, item, out snapshot.Primary);
        }
        if (!ReferenceEquals(snapshot.Primary, source)) return default;
        if (snapshot.Universal is { } generic) return Build(item, snapshot, generic.BaseStats, generic.Contribution);
        var stats = snapshot.Reader.ReadBound(source);
        return Build(item, snapshot, stats, stats);
    }

    private string Signed(int value) => value.ToString("+0;-0;0", header.Culture) + "%";

    private ItemInfo Build(IGameItem item, Snapshot cached, ModuleStats permanent, ModuleStats current)
    {
        int informationVersion = item.Components.InformationVersion;
        bool jammed = item.TryGet<IModuleFastening>(out var clip) && clip.Stuck;
        if (cached.InformationVersion == informationVersion && cached.Revision == header.Revision && cached.Stuck == jammed && permanent.Equals(cached.Base) && current.Equals(cached.Current))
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
