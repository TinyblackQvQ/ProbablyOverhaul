using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

/// <summary>Sections resolve against the installed layout so cage and tank upgrades expand an open window.</summary>
internal sealed class FarmPanel : IMachineInventoryPanel
{
    internal readonly struct Section
    {
        internal readonly Func<SlotGrid> Region;
        internal readonly string Title;
        internal readonly ShopSpriteReference Backdrop, Icon;
        internal Section(Func<SlotGrid> region, string title = null, ShopSpriteReference backdrop = null, ShopSpriteReference icon = null)
        { Region = region; Title = title; Backdrop = backdrop; Icon = icon; }
        internal Section(SlotGrid grid, string title = null, ShopSpriteReference backdrop = null, ShopSpriteReference icon = null)
            : this(() => grid, title, backdrop, icon) { }
    }

    internal static readonly ShopSpriteReference Battery = new("Items/items_tool", "battery100"), Power = new("Window/machinery", "icon_power"),
        Note = new("Items/items_tool", "postit"), NoteIcon = new("Window/machinery", "icon_note"),
        Tank = new("Items/items_aquaculture", "ras_tank"), Filter = new("Items/items_amenities", "water_filter"),
        Dispenser = new("Items/items_husbandry", "animal_feeder"), Butcher = new("Items/items_tool2", "gibber");
    internal static SlotGrid Socket(int index) => new(index, 1, 1);
    private readonly Func<SlotStorage> storage;
    private readonly Section[] sections;
    internal FarmPanel(SlotStorage storage, params Section[] sections) : this(() => storage, sections) { }
    internal FarmPanel(Func<SlotStorage> storage, params Section[] sections) { this.storage = storage; this.sections = sections; }
    public int SectionCount => sections.Length;
    public SlotGrid Region(int section) => sections[section].Region();
    public int VisibleWidth(int section) => Region(section).Width;
    public string SectionTitleKey(int section) => sections[section].Title;
    public ShopSpriteReference HeaderIcon(int section) => sections[section].Icon;
    public ShopSpriteReference SocketBackdrop(int section) => sections[section].Backdrop;
    public int Revision => storage().Version;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => storage().TryGetPlacement(item, out placement);
}
