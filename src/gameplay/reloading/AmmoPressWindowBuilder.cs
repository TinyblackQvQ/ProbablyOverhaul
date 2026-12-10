using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Presentation.WindowUI;

namespace ProbablyOverhaul.Reloading;

/// <summary>Builds the 3-column Ammo Reloading Press window with pressing/cleaning progress bars and live status text matching upstream MachineAmmoPress.</summary>
public class AmmoPressWindowBuilder : IItemWindow, ISharableComponent
{
    public const int GridColumns = 3;
    public const int ProgressBarWidth = 70;
    public const string WorkingStatusKey = "mech_status_working";
    public const string ReadyStatusKey = "mech_desequencer_status_ready";

    public static readonly AmmoPressWindowBuilder Instance = new();

    public ItemWindowContent Build(IGameItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (!item.TryGet<IItemInventoryPanel>(out var layout) || !item.TryGet<IAmmoPress>(out var press))
            return ItemInventoryWindow.FromItem(item);

        WindowChanges changed = (mount, refresh) =>
        {
            item.Components.InformationChanged += refresh;
            mount.OnClose(() => item.Components.InformationChanged -= refresh);
        };
        var progress = new WindowValue<float>(() => press.ProgressRatio, changed);
        var cleaning = new WindowValue<float>(() => press.CleaningRatio, changed);
        var active = new WindowValue<bool>(() => press.IsWorking || press.IsCleaning, changed);

        return new ItemInventoryWindow(layout, commands: null, localize: null, body: controls => controls.SectionGrid(
            GridColumns,
            new MachineSection(
                c => Column(4,
                    c.Slots(0),
                    ProgressBar(progress, ProgressBarWidth),
                    ReactiveText(active, FormatStatus, size: 6)),
                icon: (layout as IMachineInventoryPanel)?.HeaderIcon(0) ?? FarmPanel.Power,
                inset: false),
            MachineSection.Inventory(layout, 1),
            MachineSection.Inventory(layout, 2),
            MachineSection.Inventory(layout, 3),
            MachineSection.Inventory(layout, 4),
            MachineSection.Inventory(layout, 5),
            new MachineSection(
                c => Column(4,
                    c.Slots(6),
                    ProgressBar(cleaning, ProgressBarWidth)),
                titleKey: layout.SectionTitleKey(6),
                inset: false),
            MachineSection.Inventory(layout, 7)),
            sectionFrames: true);
    }

    private static string FormatStatus(WindowMount mount, bool working)
    {
        string key = working ? WorkingStatusKey : ReadyStatusKey;
        string fallback = working ? "Status: Working" : "Status: Ready";
        string text = mount.Translate("Mechanic", key);
        return string.IsNullOrEmpty(text) || string.Equals(text, key, StringComparison.Ordinal) ? fallback : text;
    }
}
