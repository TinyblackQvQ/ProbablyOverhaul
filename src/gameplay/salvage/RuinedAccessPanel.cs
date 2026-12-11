using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Salvage;

/// <summary>Removable hatch sealing either the Internal circuit compartment or the hidden Cache compartment.</summary>
public class RuinedAccessPanel : RuinedMachinePart, IPlayerItemUse, IPryableAccessPanel
{
    public RuinedAccessPanel(IItemFactory factory, string activeSpriteName, string removedSpriteName)
        : base(RuinedPartKind.AccessPanel, factory, activeSpriteName, removedSpriteName) { }

    public DialogueText ActionName => new("Mechanic", "mech_rm_panel_pry");

    public bool CanUse(Player player) =>
        player != null && Owner != null && player.HeldItems.Contains(Owner) && CanPry();

    public bool TryUse(Player player) => CanUse(player) && TryPry(null);

    public bool CanPry()
    {
        if (IsRemoved || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        if (!RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out _)) return false;
        return !RuinedMachineCircuit.IsFrozenInPlace(machine.Trays.Slots, grid, Owner);
    }

    public bool CanPryWith(IGameItem sourceTool) =>
        RuinedMachineCircuit.SharesOwnership(Owner, sourceTool) && CanPry();

    /// <summary>Pries the panel open when unpinned, leaves its frame behind, yields scrap metal, and reveals the sealed section.</summary>
    public bool TryPry(IGameItem sourceTool)
    {
        if (sourceTool != null && !RuinedMachineCircuit.SharesOwnership(Owner, sourceTool))
            return false;
        if (!CanPry() || !RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out var section))
            return false;
        var storage = machine.Trays.Slots;
        machine.MarkTampered();
        if (RuinedMachineCircuit.TryTamper(machine, storage, grid, Owner))
        {
            RuinedMachineCircuit.RefreshHazards(storage, grid);
            return true;
        }
        if (Owner.Lifecycle != ItemLifecycle.Alive) return true;
        MarkRemoved();
        RuinedMachineCircuit.RefreshHazards(storage, grid);
        DeliverYield(machine, sourceTool, Factory, StockItem.Item("scrap_metal"));
        if (section == RuinedMachineSection.External)
            machine.RevealInternal();
        else if (section == RuinedMachineSection.Internal)
            machine.RevealCache();
        return true;
    }

    public override void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (IsRemoved) return;
        var shop = context.Host as ShopSession;
        bool inInternal = RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out var section) &&
                          section == RuinedMachineSection.Internal;
        output.Add(new ItemInfoEntry(FormatMechanic(shop,
            inInternal ? "mech_rm_panel_cache" : "mech_rm_panel_internal",
            inInternal ? "Seals off a loot cache." : "Seals off the internal section.")));
        if (machine != null && RuinedMachineCircuit.IsFrozenInPlace(machine.Trays.Slots, grid, Owner, out bool byScrew, out bool bySwiper))
        {
            string blocker = byScrew && bySwiper
                ? FormatMechanic(shop, "mech_rm_freeze_both", "a screw and a locked card swiper")
                : byScrew
                    ? FormatMechanic(shop, "mech_rm_freeze_screw", "a screw")
                    : FormatMechanic(shop, "mech_rm_freeze_swiper", "a locked card swiper");
            output.Add(new ItemInfoEntry(FormatMechanic(shop, "mech_rm_panel_held", "Held shut by {0}. Clear that first.", blocker)));
        }
        else
        {
            output.Add(new ItemInfoEntry(FormatMechanic(shop, "mech_rm_panel_pry", "Double-click to pry it off. Its frame stays behind.")));
        }
    }
}
