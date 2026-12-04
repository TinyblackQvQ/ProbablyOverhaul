using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>The interior of a container is independent of its inventory footprint.</summary>
public sealed class GridContainerDefinition : ItemDefinition
{
    public SlotGrid Interior { get; private set; }
    public HandlerSlot<Func<IGameItem, bool>> AcceptsItem { get; }

    public GridContainerDefinition(ResourceId id, ShapeGrid footprint, int columns, int rows,
        Func<IGameItem, bool> accepts, Action<GridContainerDefinition, ItemBuilder> assemble)
        : base(id, footprint)
    {
        if (assemble == null) throw new ArgumentNullException(nameof(assemble));
        SetInterior(columns, rows);
        AcceptsItem = CreateHandler(nameof(AcceptsItem), accepts ?? (static _ => true));
        Extend(builder => assemble(this, builder));
    }

    public void SetInterior(int columns, int rows)
    {
        RequireEditable();
        Interior = new SlotGrid(0, columns, rows);
    }
}
