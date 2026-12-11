using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

/// <summary>REV13 power, module, process and manual sections, backed by the current machine inventory.</summary>
public class MachineServicePanel : IMachineInventoryPanel, IMachineSectionLayout, IItemContentBinding
{
    private static readonly ShopSpriteReference PowerIcon = new("Window/machinery", "icon_power"), NoteIcon = new("Window/machinery", "icon_note");
    private static readonly ShopSpriteReference EmptyBattery = new("Items/items_tool", "battery100"), EmptyNote = new("Items/items_tool", "postit");
    private readonly Func<SlotStorage> storage;
    private readonly Func<IItemSlotTransfer> transfer;
    private readonly SlotGrid modules, process, note;
    private readonly string processLabel;
    private readonly ShopSpriteReference processBackdrop;
    private readonly MachineSectionType processType;
    private MachineSectionLayout sectionLayout;
    private Content.PublishedDefinitions<MachineSectionType> sectionTypes;
    void IItemContentBinding.BindContent(Content.FlowResults content)
    {
        sectionTypes = content.Get(Content.BuiltInFlows.MachineSectionTypes);
        sectionLayout = null;
    }
    private MachineSectionType Resolve(MachineSectionType type) =>
        sectionTypes != null && sectionTypes.TryGet(type.Id, out var registered) ? registered : type;
    public MachineServicePanel(Func<SlotStorage> storage, SlotGrid modules, SlotGrid process, int manual, string processLabel,
        ShopSpriteReference processBackdrop = null, MachineSectionType processType = null, Func<IItemSlotTransfer> transfer = null)
    {
        this.storage = storage; this.transfer = transfer; this.modules = modules; this.process = process; note = new(manual, 1, 1);
        this.processLabel = processLabel; this.processBackdrop = processBackdrop; this.processType = processType;
    }
    public int SectionCount => 4;
    public SlotGrid Region(int section) => section switch { 0 => new(0,1,1), 1 => modules, 2 => process, 3 => note, _ => throw new ArgumentOutOfRangeException(nameof(section)) };
    public int VisibleWidth(int section) => Region(section).Width;
    public string SectionTitleKey(int section) => section == 1 ? "mech_purifier_label_module" : section == 2 ? processLabel : null;
    public ShopSpriteReference HeaderIcon(int section) => section == 0 ? PowerIcon : section == 3 ? NoteIcon : null;
    public ShopSpriteReference SocketBackdrop(int section) => section == 0 ? EmptyBattery : section == 3 ? EmptyNote : section == 2 ? processBackdrop : null;
    public int Revision => storage().Version;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => storage().TryGetPlacement(item, out placement);

    private MachineSectionLayout EnsureLayout() => sectionLayout ??= new MachineSectionLayout(new SlotsHandler[]
    {
        new GridSlotsHandler(storage, new SlotGrid(0, 1, 1), Resolve(MachineSectionTypes.Power), null, transfer),
        new GridSlotsHandler(storage, modules, Resolve(MachineSectionTypes.Modules), null, transfer),
        new GridSlotsHandler(storage, process, Resolve(processType ?? MachineSectionTypes.Infer(processLabel, process)), null, transfer),
        new GridSlotsHandler(storage, note, Resolve(MachineSectionTypes.Manual), null, transfer)
    });

    public IReadOnlyDictionary<MachineSectionType, SlotsHandler> Sections => EnsureLayout().Sections;
    public IReadOnlyList<SlotsHandler> Handlers => EnsureLayout().Handlers;
    public bool TryGetSection(MachineSectionType type, out SlotsHandler handler) => EnsureLayout().TryGetSection(type, out handler);
    public bool TryGetSection(Resources.ResourceId typeId, out SlotsHandler handler) => EnsureLayout().TryGetSection(typeId, out handler);
    public bool TryGetSectionForSlot(int rawSlotIndex, out MachineSectionType type, out SlotsHandler handler) =>
        EnsureLayout().TryGetSectionForSlot(rawSlotIndex, out type, out handler);
}
