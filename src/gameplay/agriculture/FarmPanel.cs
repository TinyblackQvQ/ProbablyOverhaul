using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

/// <summary>Sections resolve against the installed layout so cage and tank upgrades expand an open window.</summary>
public class FarmPanel : IMachineInventoryPanel, IMachineSectionLayout, IItemContentBinding
{
    public readonly struct Section
    {
        public readonly Func<SlotGrid> Region;
        public string Title { get; }
        public readonly ShopSpriteReference Backdrop, Icon;
        public readonly MachineSectionType SectionType;
        public readonly Func<IGameItem, int, bool> Filter;
        public Section(Func<SlotGrid> region, string title = null, ShopSpriteReference backdrop = null, ShopSpriteReference icon = null,
            MachineSectionType sectionType = null, Func<IGameItem, int, bool> filter = null)
        { Region = region; Title = title; Backdrop = backdrop; Icon = icon; SectionType = sectionType; Filter = filter; }
        public Section(SlotGrid grid, string title = null, ShopSpriteReference backdrop = null, ShopSpriteReference icon = null,
            MachineSectionType sectionType = null, Func<IGameItem, int, bool> filter = null)
            : this(() => grid, title, backdrop, icon, sectionType, filter) { }
    }

    public static readonly ShopSpriteReference Battery = new("Items/items_tool", "battery100"), Power = new("Window/machinery", "icon_power"),
        Note = new("Items/items_tool", "postit"), NoteIcon = new("Window/machinery", "icon_note"),
        Tank = new("Items/items_aquaculture", "ras_tank"), Filter = new("Items/items_amenities", "water_filter"),
        Dispenser = new("Items/items_husbandry", "animal_feeder"), Butcher = new("Items/items_tool2", "gibber");
    public static SlotGrid Socket(int index) => new(index, 1, 1);
    private readonly Func<SlotStorage> storage;
    private readonly Func<IItemSlotTransfer> transfer;
    private readonly Section[] sections;
    private MachineSectionLayout sectionLayout;
    private Content.PublishedDefinitions<MachineSectionType> sectionTypes;
    void IItemContentBinding.BindContent(Content.FlowResults content)
    {
        sectionTypes = content.Get(Content.BuiltInFlows.MachineSectionTypes);
        sectionLayout = null;
    }
    private MachineSectionType Resolve(MachineSectionType type) =>
        sectionTypes != null && sectionTypes.TryGet(type.Id, out var registered) ? registered : type;
    public FarmPanel(SlotStorage storage, params Section[] sections) : this(storage, null, sections) { }
    public FarmPanel(Func<SlotStorage> storage, params Section[] sections) : this(storage, null, sections) { }
    private FarmPanel(Func<SlotStorage> storage, Func<IItemSlotTransfer> transfer, Section[] sections)
    {
        this.storage = storage;
        this.transfer = transfer;
        this.sections = sections;
    }
    private FarmPanel(SlotStorage storage, Func<IItemSlotTransfer> transfer, Section[] sections)
        : this(() => storage, transfer, sections) { }
    public static FarmPanel Create(Func<SlotStorage> storage, Func<IItemSlotTransfer> transfer, params Section[] sections) =>
        new(storage, transfer, sections);
    public int SectionCount => sections.Length;
    public SlotGrid Region(int section) => sections[section].Region();
    public int VisibleWidth(int section) => Region(section).Width;
    public string SectionTitleKey(int section) => sections[section].Title;
    public ShopSpriteReference HeaderIcon(int section) => sections[section].Icon;
    public ShopSpriteReference SocketBackdrop(int section) => sections[section].Backdrop;
    public virtual int Revision => storage().Version;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => storage().TryGetPlacement(item, out placement);

    private MachineSectionLayout EnsureLayout()
    {
        if (sectionLayout != null) return sectionLayout;
        var list = new SlotsHandler[sections.Length];
        for (int i = 0; i < sections.Length; i++)
        {
            var s = sections[i];
            var type = s.SectionType ?? MachineSectionTypes.Infer(s.Title, s.Region(), s.Backdrop?.Id.Id, s.Icon?.Id.Id);
            list[i] = new GridSlotsHandler(storage, s.Region, Resolve(type), s.Filter, transfer);
        }
        return sectionLayout = new MachineSectionLayout(list);
    }

    public IReadOnlyDictionary<MachineSectionType, SlotsHandler> Sections => EnsureLayout().Sections;
    public IReadOnlyList<SlotsHandler> Handlers => EnsureLayout().Handlers;
    public bool TryGetSection(MachineSectionType type, out SlotsHandler handler) => EnsureLayout().TryGetSection(type, out handler);
    public bool TryGetSection(Resources.ResourceId typeId, out SlotsHandler handler) => EnsureLayout().TryGetSection(typeId, out handler);
    public bool TryGetSectionForSlot(int rawSlotIndex, out MachineSectionType type, out SlotsHandler handler) =>
        EnsureLayout().TryGetSectionForSlot(rawSlotIndex, out type, out handler);
}
