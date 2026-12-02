using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using SeedPacks;

namespace Orchard;

[ContentEntry(typeof(ItemEntries), "wrench")]
public sealed class OrchardWrench : ItemDefinition
{
    internal OrchardWrench(ResourceId id) : base(id, ShapeGrid.SingleCell) { }
}

internal static class OrchardGoods
{
    [ContentEntry(typeof(ItemEntries), "trays/large")]
    internal static ItemDefinition LargeTray(ResourceId id) => new(id,
        builder => builder.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(3, 1))));

    [ContentEntry(typeof(SeedPackEntries), "spring")]
    internal static int SpringSeeds() => 3;
}
