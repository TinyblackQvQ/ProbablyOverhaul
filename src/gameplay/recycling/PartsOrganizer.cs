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

    private static bool IsScrewOrTamper(IGameItem target) =>
        target.TryGet<IPuzzleGridComponent>(out var part) && part.Kind is RuinedPartKind.Screw or RuinedPartKind.AntiTamper;

    protected override bool CanUseOnRuinedTarget(IGameItem target) =>
        (SharesPlayerOwner(target) || IsScrewOrTamper(target)) && target.TryGet<ISalvageTarget>(out var part) &&
        part.CanSalvage(SalvageContent.Screwdriver, Owner);

    protected override bool TryUseOnRuinedTarget(IGameItem target)
    {
        bool ratchet = IsScrewOrTamper(target);
        if ((!ratchet && !SharesPlayerOwner(target)) || !target.TryGet<ISalvageTarget>(out var part) ||
            !part.CanSalvage(SalvageContent.Screwdriver, Owner) || !part.TrySalvage(SalvageContent.Screwdriver, Owner)) return false;
        if (ratchet) ItemSound.Play(Owner, GameAudio.Ratchet);
        return true;
    }

    protected override void WriteToolInfo(ShopSession shop, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_parts_organizer_screwdriver_tooltip", "Also works as a Screwdriver."),
            null, ItemHintStyle.Label));
    }
}
