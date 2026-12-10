using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>A window onto the item's own slots. Row stride can exceed the currently unlocked width.</summary>
public interface IItemInventoryPanel : IItemComponent
{
    int SectionCount { get; }
    SlotGrid Region(int section);
    int VisibleWidth(int section);
    string SectionTitleKey(int section);
    bool TryGetPlacement(IGameItem item, out SlotPlacement placement);
    int Revision { get; }
}

/// <summary>A standard single-grid view over the container's current placements.</summary>
public class GridInventoryPanel : IItemInventoryPanel
{
    private readonly IItemGridStorage container;
    public GridInventoryPanel(IItemGridStorage container) =>
        this.container = container ?? throw new System.ArgumentNullException(nameof(container));

    public int SectionCount => 1;
    public string SectionTitleKey(int section) => null;
    public SlotGrid Region(int section) => container.Grid;
    public int VisibleWidth(int section) => container.Grid.Width;
    public int Revision => container.Revision;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => container.TryGetPlacement(item, out placement);
}

/// <summary>The installed item's silhouette sets the size of an empty single-item socket.</summary>
public interface ISocketInventoryPanel : IItemInventoryPanel
{
    ShopSpriteReference SocketBackdrop(int section);
}

/// <summary>A row of labelled machine sections. A single equipment socket can supply an icon and an empty-slot silhouette.</summary>
public interface IMachineInventoryPanel : ISocketInventoryPanel
{
    ShopSpriteReference HeaderIcon(int section);
}

/// <summary>Optional per-cell tile art and sealed/unrevealed tile display rules for an inventory panel.</summary>
public interface IStyledInventoryPanel : IItemInventoryPanel
{
    ShopSpriteReference CellBackdrop(int section, int slotIndex, bool available);
    bool ShowUnavailableCell(int section, int slotIndex);
}

/// <summary>Optional write-side revision for panels whose command availability can change.</summary>
public interface IItemPanelCommandRevision
{
    int CommandRevision { get; }
}

public interface IItemPanelCommands : Gameplay.IItemCommands
{
    string TitleKey { get; }
}
