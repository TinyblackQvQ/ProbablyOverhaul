using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Purifier;

/// <summary>Inventory window builder for Water Purifier showing the 6x4 byproduct Output section only when an attachment (such as Gutterflow Press) activates it.</summary>
public class PurifierWindowBuilder : IItemWindow, ISharableComponent
{
    public const int OutputSectionIndex = 3;
    public static readonly PurifierWindowBuilder Instance = new();

    public ItemWindowContent Build(IGameItem item)
    {
        var panel = item.Get<IItemInventoryPanel>();
        item.TryGet<IPurifierMachine>(out var purifier);
        var machine = purifier as PurifierMachine;
        if (machine == null)
            return ItemInventoryWindow.FromItem(item);
        WindowChanges changed = (mount, refresh) =>
        {
            item.Components.InformationChanged += refresh;
            mount.OnClose(() => item.Components.InformationChanged -= refresh);
        };
        var hasTray = new WindowValue<bool>(() => machine.HasActiveByproductTray, changed);

        return new ItemInventoryWindow(panel, null, null, controls =>
        {
            var sections = new MachineSection[panel.SectionCount];
            for (int i = 0; i < sections.Length; i++)
            {
                var section = MachineSection.Inventory(panel, i);
                if (i == OutputSectionIndex && sections.Length >= 5)
                    section = section.WithVisible(hasTray);
                sections[i] = section;
            }
            return controls.SectionRow(sections);
        }, sectionFrames: true);
    }
}
