using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

var id = ResourceId.Parse("warehouse::item/parcel");
var registry = new ItemRegistry();
registry.Register(new ItemDefinition(id, ShapeGrid.Rectangle(2, 1)));
var factory = new ItemFactory(registry);
using var item = factory.Create(id);

var grid = new SlotGrid(0, 2, 1);
var shelf = new SlotStorage(new[] { new BasicSlot(), new BasicSlot() });
if (!shelf.TryPutGrid(item, grid, 0, 0, 0) || shelf.GetSlot(1).IsEmpty)
    throw new Exception("Placing the parcel must occupy both cells.");
if (!shelf.TryExport(1, out var exported) || !ReferenceEquals(exported, item) || !shelf.GetSlot(0).IsEmpty)
    throw new Exception("Withdrawing through the second cell must return the parcel and free its footprint.");

using var restored = factory.Restore(factory.Save(exported));
if (ReferenceEquals(restored, item) || !ReferenceEquals(restored.Definition, registry.Get(id)) ||
    !shelf.TryPutGrid(restored, grid, 0, 0, 0))
    throw new Exception("The restored parcel must use the registered definition and fit back on the shelf.");
Console.WriteLine("Standalone Base item creation, storage, withdrawal and restore passed.");

InventoryTransferChecks.Run();
