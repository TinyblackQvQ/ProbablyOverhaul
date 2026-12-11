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

public class ScrapCompactor : MaterialCompactorTool
{
    public ScrapCompactor(WorkstationDefinition definition, IItemFactory factory,
        IReadOnlyList<MaterialCompactorKindDefinition> kinds, TextRef materialName)
        : base(definition, factory, kinds, materialName) { }

    protected override bool CanUseOnRuinedTarget(IGameItem target)
    {
        if (target.TryGet<IRuinedMachine>(out var machine))
            return machine.CanDismantleWith(SalvageContent.Welder) && RuinedMachineCircuit.SharesOwnership(target, Owner) && !RuinedMachineCircuit.IsInside(Owner, target);
        if (target.TryGet<IPryableAccessPanel>(out var panel))
            return panel.CanPryWith(Owner);
        if (target.TryGet<IPuzzleGridComponent>(out var gridPart) && gridPart.Kind == RuinedPartKind.StructuralPanel &&
            target.TryGet<ISalvageTarget>(out var part))
            return part.CanSalvage(SalvageContent.Welder, Owner);
        return false;
    }

    protected override bool TryUseOnRuinedTarget(IGameItem target)
    {
        if (target.TryGet<IRuinedMachine>(out var machine))
        {
            if (!machine.TryDismantle(Owner, out var unplaced)) return false;
            for (int i = 0; i < unplaced.Count; i++)
                if (unplaced[i].Lifecycle == ItemLifecycle.Alive && !unplaced[i].IsHeld())
                    unplaced[i].Destroy();
            ItemSound.Play(Owner, WelderSound);
            return true;
        }
        if (target.TryGet<IPryableAccessPanel>(out var panel))
        {
            if (!panel.TryPry(Owner)) return false;
            ItemSound.Play(Owner, GameAudio.Ratchet);
            return true;
        }
        if (target.TryGet<IPuzzleGridComponent>(out var gridPart) && gridPart.Kind == RuinedPartKind.StructuralPanel &&
            target.TryGet<ISalvageTarget>(out var part))
        {
            if (!part.TrySalvage(SalvageContent.Welder, Owner)) return false;
            ItemSound.Play(Owner, WelderSound);
            return true;
        }
        return false;
    }

    protected override void WriteToolInfo(ShopSession shop, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_rm_scrap_compactor_tooltip", "Also cuts the structural panels of a Ruined Machine, like a Plasma Cutter, and pries its access panels open."),
            null, ItemHintStyle.Label));
    }
}
