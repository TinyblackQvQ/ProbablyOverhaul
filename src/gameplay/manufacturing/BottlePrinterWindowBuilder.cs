using System;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

public sealed class BottlePrinterWindowBuilder : IItemWindow, ISharableComponent
{
    public MachineSectionBuilder OutputContent { get; }
    public BottlePrinterWindowBuilder() : this(controls => controls.Slots(1)) { }
    private BottlePrinterWindowBuilder(MachineSectionBuilder output) =>
        OutputContent = output ?? throw new ArgumentNullException(nameof(output));

    public BottlePrinterWindowBuilder WithOutputContent(MachineSectionBuilder output) => new(output);

    public ItemWindowContent Build(IGameItem item)
    {
        var layout = item.Get<IItemInventoryPanel>();
        var commands = item.Get<IItemCommands>();
        return new ItemInventoryWindow(layout, commands, localize: null, body: controls => controls.SectionRow(
            MachineSection.Inventory(layout, 0),
            MachineSection.Inventory(layout, 1, OutputContent),
            MachineSection.Actions(commands)), sectionFrames: true);
    }
}
