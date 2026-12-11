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

public class PartsOrganizer : MaterialCompactorTool
{
    public PartsOrganizer(WorkstationDefinition definition, IItemFactory factory,
        IReadOnlyList<MaterialCompactorKindDefinition> kinds, TextRef materialName)
        : base(definition, factory, kinds, materialName) { }

    protected override bool CanUseOnRuinedTarget(IGameItem target)
    {
        if (target.TryGet<RuinedAntiTamper>(out var tamper))
            return tamper.CanSalvage(SalvageContent.Screwdriver, Owner);
        if (target.TryGet<RuinedMachinePart>(out var part) && part.Kind == RuinedPartKind.Screw)
            return part.CanSalvage(SalvageContent.Screwdriver, Owner);
        if (SharesPlayerOwner(target) && target.TryGet<ISalvageTarget>(out var salvage))
            return salvage.CanSalvage(SalvageContent.Screwdriver, Owner);
        return false;
    }

    protected override bool TryUseOnRuinedTarget(IGameItem target)
    {
        if (target.TryGet<RuinedAntiTamper>(out var tamper))
        {
            if (!tamper.TryExtract(Owner)) return false;
            ItemSound.Play(Owner, GameAudio.Ratchet);
            return true;
        }
        if (target.TryGet<RuinedMachinePart>(out var part) && part.Kind == RuinedPartKind.Screw)
        {
            if (!part.TryUnscrew(Owner)) return false;
            ItemSound.Play(Owner, GameAudio.Ratchet);
            return true;
        }
        if (SharesPlayerOwner(target) && target.TryGet<ISalvageTarget>(out var salvage) && salvage.CanSalvage(SalvageContent.Screwdriver, Owner))
            return salvage.TrySalvage(SalvageContent.Screwdriver, Owner);
        return false;
    }

    protected override void WriteToolInfo(ShopSession shop, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_parts_organizer_screwdriver_tooltip", "Also works as a Screwdriver."),
            null, ItemHintStyle.Label));
    }
}
