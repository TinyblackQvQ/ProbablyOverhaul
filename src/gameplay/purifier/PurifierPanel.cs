using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Purifier;

/// <summary>Five-section purifier layout (Power, Modules, Container, Byproduct Output 6x4, Note) with Output positioned before Note matching upstream 101-rev2.</summary>
public class PurifierPanel : IMachineInventoryPanel, IMachineSectionLayout
{
    private static readonly ShopSpriteReference PowerIcon = new("Window/machinery", "icon_power");
    private static readonly ShopSpriteReference NoteIcon = new("Window/machinery", "icon_note");
    private static readonly ShopSpriteReference EmptyBattery = new("Items/items_tool", "battery100");
    private static readonly ShopSpriteReference EmptyNote = new("Items/items_tool", "postit");
    private readonly Func<SlotStorage> storage;
    private readonly Func<IItemSlotTransfer> transfer;
    private readonly ShopSpriteReference bottleBackdrop;
    private MachineSectionLayout sectionLayout;

    public PurifierPanel(Func<SlotStorage> storage, ShopSpriteReference bottleBackdrop, Func<IItemSlotTransfer> transfer = null)
    {
        this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        this.bottleBackdrop = bottleBackdrop;
        this.transfer = transfer;
    }

    public int SectionCount => 5;

    public SlotGrid Region(int section) => section switch
    {
        0 => new SlotGrid(PurifierDefinition.BatteryIndex, 1, 1),
        1 => PurifierDefinition.ModuleGrid,
        2 => new SlotGrid(PurifierDefinition.ContainerIndex, 1, 1),
        3 => PurifierDefinition.PelletGrid,
        4 => new SlotGrid(PurifierDefinition.NoteIndex, 1, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(section))
    };

    public int VisibleWidth(int section) => Region(section).Width;

    public string SectionTitleKey(int section) => section switch
    {
        1 => "mech_purifier_label_module",
        2 => "mech_purifier_label_container",
        3 => "mech_furnace_label_output",
        _ => null
    };

    public ShopSpriteReference HeaderIcon(int section) => section == 0 ? PowerIcon : section == 4 ? NoteIcon : null;
    public ShopSpriteReference SocketBackdrop(int section) => section == 0 ? EmptyBattery : section == 4 ? EmptyNote : section == 2 ? bottleBackdrop : null;
    public int Revision => storage().Version;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => storage().TryGetPlacement(item, out placement);

    private MachineSectionLayout EnsureLayout() => sectionLayout ??= new MachineSectionLayout(new SlotsHandler[]
    {
        new GridSlotsHandler(storage, Region(0), MachineSectionTypes.Power, null, transfer),
        new GridSlotsHandler(storage, Region(1), MachineSectionTypes.Modules, null, transfer),
        new GridSlotsHandler(storage, Region(2), MachineSectionTypes.Container, null, transfer),
        new GridSlotsHandler(storage, Region(3), MachineSectionTypes.Output, null, transfer),
        new GridSlotsHandler(storage, Region(4), MachineSectionTypes.Manual, null, transfer)
    });

    public IReadOnlyDictionary<MachineSectionType, SlotsHandler> Sections => EnsureLayout().Sections;
    public IReadOnlyList<SlotsHandler> Handlers => EnsureLayout().Handlers;
    public bool TryGetSection(MachineSectionType type, out SlotsHandler handler) => EnsureLayout().TryGetSection(type, out handler);
    public bool TryGetSection(ResourceId typeId, out SlotsHandler handler) => EnsureLayout().TryGetSection(typeId, out handler);
    public bool TryGetSectionForSlot(int rawSlotIndex, out MachineSectionType type, out SlotsHandler handler) =>
        EnsureLayout().TryGetSectionForSlot(rawSlotIndex, out type, out handler);
}
