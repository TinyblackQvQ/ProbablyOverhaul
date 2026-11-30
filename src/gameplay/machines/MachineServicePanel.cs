using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

/// <summary>REV13 power, module, process and manual sections, backed by the current machine inventory.</summary>
internal sealed class MachineServicePanel : IMachineInventoryPanel
{
    private static readonly ShopSpriteReference PowerIcon = new("Window/machinery", "icon_power"), NoteIcon = new("Window/machinery", "icon_note");
    private static readonly ShopSpriteReference EmptyBattery = new("Items/items_tool", "battery100"), EmptyNote = new("Items/items_tool", "postit");
    private readonly Func<SlotStorage> storage;
    private readonly SlotGrid modules, process, note;
    private readonly string processLabel;
    private readonly ShopSpriteReference processBackdrop;
    internal MachineServicePanel(Func<SlotStorage> storage, SlotGrid modules, SlotGrid process, int manual, string processLabel, ShopSpriteReference processBackdrop = null)
    {
        this.storage = storage; this.modules = modules; this.process = process; note = new(manual, 1, 1);
        this.processLabel = processLabel; this.processBackdrop = processBackdrop;
    }
    public int SectionCount => 4;
    public SlotGrid Region(int section) => section switch { 0 => new(0,1,1), 1 => modules, 2 => process, 3 => note, _ => throw new ArgumentOutOfRangeException(nameof(section)) };
    public int VisibleWidth(int section) => Region(section).Width;
    public string SectionTitleKey(int section) => section == 1 ? "mech_purifier_label_module" : section == 2 ? processLabel : null;
    public ShopSpriteReference HeaderIcon(int section) => section == 0 ? PowerIcon : section == 3 ? NoteIcon : null;
    public ShopSpriteReference SocketBackdrop(int section) => section == 0 ? EmptyBattery : section == 3 ? EmptyNote : section == 2 ? processBackdrop : null;
    public int Revision => storage().Version;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => storage().TryGetPlacement(item, out placement);
}
