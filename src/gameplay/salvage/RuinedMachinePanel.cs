using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Salvage;

/// <summary>Inventory panel descriptor supplying Ruined Machine floor, sealed-plating, and stamped component backdrop tiles.</summary>
public class RuinedMachinePanel : FarmPanel, IStyledInventoryPanel
{
    public static readonly ShopSpriteReference FloorSprite = new(RuinedMachineLocks.ComponentAtlas, "rm_component_background");
    public static readonly ShopSpriteReference SolidSprite = new(RuinedMachineLocks.ComponentAtlas, "rm_reinforced_panel");
    public static readonly ShopSpriteReference BackdropSprite = new(RuinedMachineLocks.ComponentAtlas, "rm_background");

    private readonly RuinedMachineTrays trays;
    private int stateVersion;

    public RuinedMachinePanel(RuinedMachineTrays trays, IRuinedMachine state)
        : base(() => trays.Slots,
            new Section(trays.External, "ui_rm_section_external"),
            new Section(trays.Internal, "ui_rm_section_internal"),
            new Section(trays.Cache, "ui_rm_section_cache"))
    {
        this.trays = trays ?? throw new ArgumentNullException(nameof(trays));
        if (state != null) state.Changed += () => stateVersion++;
    }

    public override int Revision => unchecked(base.Revision + trays.VisualVersion + stateVersion);

    public bool ShowUnavailableCell(int section, int slotIndex) => section == 0 || section == 1;

    public ShopSpriteReference CellBackdrop(int section, int slotIndex, bool available)
    {
        if (section == 2) return BackdropSprite;
        if (!available) return SolidSprite;
        return trays.HasBackdropCell(slotIndex) ? BackdropSprite : FloorSprite;
    }
}
