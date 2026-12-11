using System;
using System.Reflection;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

var id = ResourceId.Parse("warehouse::item/parcel");
var registry = new ItemRegistry();
registry.Register(new ItemDefinition(id, ShapeGrid.Rectangle(2, 1)));
var factory = new ItemFactory(registry);
using var item = factory.Create(id);
var owner = ResourceId.Parse("warehouse::owner/customer");
if (item.OwnerId != null || factory.Save(item).ContainsKey("ownerId")) throw new Exception("New parcels must be unowned.");
int changes = 0;
item.Components.InformationChanged += () => changes++;
using (ItemPossession.BeginTransfer())
{
    item.TransferOwnership(owner);
    item.TransferOwnership(owner);
    if (changes != 0 || !owner.Equals(item.OwnerId)) throw new Exception("Publish ownership after the handoff.");
}
if (changes != 1) throw new Exception("A repeated transfer to the same owner must be silent.");
try { item.TransferOwnership(id); throw new Exception("An item ID was accepted as an owner."); }
catch (ArgumentException) { }

var grid = new SlotGrid(0, 2, 1);
var shelf = new SlotStorage(new[] { new BasicSlot(), new BasicSlot() });
if (!shelf.TryPutGrid(item, grid, 0, 0, 0) || shelf.GetSlot(1).IsEmpty)
    throw new Exception("Placing the parcel must occupy both cells.");
if (!shelf.TryExport(1, out var exported) || !ReferenceEquals(exported, item) || !shelf.GetSlot(0).IsEmpty)
    throw new Exception("Withdrawing through the second cell must return the parcel and free its footprint.");

using var restored = factory.Restore(factory.Save(exported));
if (ReferenceEquals(restored, item) || !owner.Equals(restored.OwnerId) || !ReferenceEquals(restored.Definition, registry.Get(id)) ||
    !shelf.TryPutGrid(restored, grid, 0, 0, 0))
    throw new Exception("The restored parcel must use the registered definition and fit back on the shelf.");
Console.WriteLine("Standalone Base item creation, storage, withdrawal and restore passed.");


// Forward the public IGameItem contract through a separate implementation with its own price field.
var external = DispatchProxy.Create<IExternalPriceItem, ForwardItem>();
((ForwardItem)(object)external).Item = item;
external.CustomUnitValue = 23;
var snapshot = factory.Save(external);
external.CustomUnitValue = 99;
factory.ApplyData(external, snapshot);
if (external.CustomUnitValue != 23) throw new Exception("Restoring must use the external item's price setter.");
var inheritedPrice = factory.Save(item);
inheritedPrice.Remove("ownerId");
factory.ApplyData(external, inheritedPrice);
if (external.OwnerId != null || restored.OwnerId == null) throw new Exception("A snapshot without title must clear only its target's title.");
inheritedPrice["ownerId"] = id.FullId;
try { factory.Restore(inheritedPrice); throw new Exception("A snapshot with an invalid owner was accepted."); }
catch (ArgumentException) { }
if (external.CustomUnitValue != null) throw new Exception("An absent override must restore inherited pricing.");

public interface IExternalPriceItem : IGameItem, IItemValueOverride { }

public class ForwardItem : DispatchProxy
{
    public IGameItem Item { get; set; }
    private long? price;
    protected override object Invoke(MethodInfo method, object[] args)
    {
        if (method.Name == "get_CustomUnitValue") return price;
        if (method.Name == "set_CustomUnitValue") { price = (long?)args[0]; return null; }
        return method.Invoke(Item, args);
    }
}
