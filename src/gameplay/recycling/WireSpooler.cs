using System.Collections.Generic;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Recycling;

public class WireSpooler : MaterialCompactorTool
{
    public WireSpooler(WorkstationDefinition definition, IItemFactory factory,
        IReadOnlyList<MaterialCompactorKindDefinition> kinds, TextRef materialName)
        : base(definition, factory, kinds, materialName) { }

    protected override bool CanUseOnRuinedTarget(IGameItem target)
    {
        if (target.TryGet<IPuzzleGridComponent>(out var gridPart) && gridPart.Kind == RuinedPartKind.Wire &&
            target.TryGet<ISalvageTarget>(out var part))
            return part.CanSalvage(SalvageContent.Cutter, Owner);
        return false;
    }

    protected override bool TryUseOnRuinedTarget(IGameItem target)
    {
        if (target.TryGet<IPuzzleGridComponent>(out var gridPart) && gridPart.Kind == RuinedPartKind.Wire &&
            target.TryGet<ISalvageTarget>(out var part))
        {
            if (!part.CanSalvage(SalvageContent.Cutter, Owner)) return false;
            bool cut = SingleWireMode
                ? part.TrySalvage(SalvageContent.Cutter, Owner)
                : RuinedMachineCircuit.TryFindHost(target, out var host, out _, out _) && host.OnWireSpoolerUsed(target, Owner);
            if (cut) ItemSound.Play(Owner, GameAudio.Ratchet);
            return cut;
        }
        return false;
    }

    protected override void WriteToolInfo(ShopSession shop, IItemInfoWriter output)
    {
        if (!SingleWireMode)
        {
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_rm_wire_spooler_tooltip_all", "Also cuts the wires of a Ruined Machine: the wire it is used on and every wire connected to it, in one cut."),
                null, ItemHintStyle.Label));
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_rm_wire_spooler_tooltip_all_hint", "Toggle to cut one wire at a time."),
                null, ItemHintStyle.Muted));
        }
        else
        {
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_rm_wire_spooler_tooltip_single", "Also cuts the wires of a Ruined Machine, one wire at a time, like a Wire Cutter."),
                null, ItemHintStyle.Label));
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_rm_wire_spooler_tooltip_single_hint", "Toggle to cut every connected wire in one cut."),
                null, ItemHintStyle.Muted));
        }
    }
}
