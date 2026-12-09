using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

internal sealed class MouseTrap : Workstation, IItemProcessor, ISocketStorage
{
    private static readonly ResourceId Bait = StockItem.Item("processed_cheese"), RatId = StockItem.Item("rat");
    private readonly IItemFactory factory;
    private MouseTrap(MachineDefinition definition, IItemFactory factory) : base(definition, factory, 1,
        (item, slot) => item.Definition.Id.Equals(Bait) || item.TryGet<ILivestockAnimal>(out _)) { this.factory = factory; }
    public bool IsSocketSlot(int index) => index == 0;
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        RequireRuntimeMutation();
        if (trigger != ItemProcessTrigger.Overnight) return false;
        var bait = GetSlot(0).Item;
        if (bait != null && !bait.Definition.Id.Equals(Bait)) return false;
        if (!AnimalChance.Roll(bait == null ? 1 : 50))
        {
            if (bait == null || !AnimalChance.Roll(25)) return false;
            bait.Destroy();
            return true;
        }
        var rat = factory.Create(RatId);
        try
        {
            if (rat.TryGet<Rat>(out var animal)) animal.InitializeTrapped(AnimalChance.Random.Next(3, 8));
            if (bait != null && !TryExportItem(0, out _)) return false;
            if (!TryPutItem(rat, 0)) return false;
            bait?.Destroy();
            return true;
        }
        finally
        {
            if (GetSlot(0).Item != rat)
            {
                rat.Destroy();
                if (bait?.Lifecycle == ItemLifecycle.Alive && GetSlot(0).IsEmpty) TryPutItem(bait, 0);
            }
        }
    }
    internal static void Register(ItemWriter writer)
    {
        const string atlas = "Items/items_husbandry";
        var art = new[] { new ShopSpriteReference(atlas, "mouse_trap"), new(atlas, "mouse_trap_cheese"),
            new(atlas, "mouse_trap_m"), new(atlas, "mouse_trap_f") };
        var definition = new WorkstationDefinition(StockItem.Item("mouse_trap"), ShapeGrid.Rectangle(3, 1), (b, def) =>
        {
            var trap = new MouseTrap(def, b.Factory);
            b.Add<IItemMachine>(trap);
            b.Add<IWorkstationAccess>(trap);
            b.Add<IItemContents>(trap);
            b.Add<IItemProcessor>(trap);
            b.Add<IItemInventoryPanel>(new FarmPanel(trap.Slots, new FarmPanel.Section(FarmPanel.Socket(0),
                backdrop: new ShopSpriteReference("Items/items_food", "cheese"))));
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => {
                var child = trap.GetSlot(0).Item;
                if (child == null) return art[0];
                if (child.Definition.Id.Equals(Bait)) return art[1];
                return child.TryGet<IHarvestableStock>(out var stock) ? art[stock.Female ? 3 : 2] : art[0];
            }));
        }) { DefaultName = "Mouse Trap", DefaultUnitValue = 50 };
        art[0].Bind(definition);
        definition.AddCategory(writer.Categories.Get(StockItem.Category("container")));
        if (writer.Categories.TryGet(StockItem.Category("nestable_device"), out var nestable)) definition.AddCategory(nestable);
        writer.Register(definition);
        writer.SetWindowBuilder(definition.Id, ItemInventoryWindow.FromItem);
    }
}
