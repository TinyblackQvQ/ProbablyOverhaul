using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace SupplyPackEntryStyle;

internal static class RawBeakerEntry
{
    [ContentEntry(typeof(ItemSetupEntries), "raw_beaker")]
    internal static Action<ItemWriter, ResourceId> Register() => (items, id) =>
    {
        var beaker = new ItemDefinition(id, ShapeGrid.Rectangle(2, 2), builder =>
        {
            new LiquidContainer(items.Chemistry, maximumVolume: 1_000_000).Register(builder);
            LiquidPourTarget.Register(builder);
        })
        {
            DefaultName = "Raw Beaker",
            DefaultUnitValue = 20
        };
        items.Register(beaker);
        items.SetSharedComponent<ILiquidCapacity>(id, new LiquidCapacity(1_000_000));
    };
}
