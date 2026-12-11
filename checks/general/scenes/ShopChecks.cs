using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

static class ShopChecks
{
    private static readonly ResourceId Item = ResourceId.Parse("ps::item/shop_check");
    private static readonly ResourceId Document = ResourceId.Parse("ps::item/shop_document");
    private static readonly ResourceId TwoTrays = ResourceId.Parse("ps::item/check_two_trays");
    private static readonly ResourceId Tall = ResourceId.Parse("ps::item/check_tall");

    internal static void Run()
    {
        using var bus = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new[] { new StockContent() });
        var runtime = new ItemRuntimeContext(bus);
        JObject snapshot;

        using (var player = Player.CreateNew(content.Perks))
        using (var shop = new ShopSession(player, content.ItemFactory))
        {
            shop.AddStartingItem(Item);
            shop.Mount(runtime);
            var item = shop.Storage.GetItem(0, 0);
            Check(ReferenceEquals(player.Inventory, shop.Storage) && item?.IsMounted == true, "place the start item in mounted player storage");
            Check(!shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.Counter, 17, 3) &&
                ReferenceEquals(shop.Storage.GetItem(0, 0), item), "reject a partial fit without changing ownership");
            Func<ShopPlacementRequest, bool> refuseCounter = request =>
                request.Destination != ShopArea.Counter || !ReferenceEquals(request.Item, item.Definition);
            shop.AddPlacementRule(refuseCounter);
            Check(!shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.Counter, 2, 1) &&
                ReferenceEquals(shop.Storage.GetItem(0, 0), item) && shop.Counter.GetItem(2, 1) == null,
                "a placement rule vetoes a geometrically valid move without changing ownership");
            Check(shop.RemovePlacementRule(refuseCounter), "remove the scene extension's placement rule");
            Check(shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.Counter, 2, 1) &&
                shop.Storage.GetItem(0, 0) == null && ReferenceEquals(shop.Counter.GetItem(3, 1), item), "move the full footprint to the counter");
            snapshot = JObject.Parse(shop.SaveData().ToString());
        }
        snapshot.Remove("frontCounter");
        snapshot.Remove("shutterOpen");

        using (var player = Player.CreateNew(content.Perks))
        using (var shop = new ShopSession(player, content.ItemFactory))
        {
            shop.ReadData(snapshot);
            shop.Mount(runtime);
            var item = shop.Counter.GetItem(2, 1);
            Check(item?.IsMounted == true && item.Definition.Id.Equals(Item) &&
                ReferenceEquals(item, shop.Counter.GetItem(3, 1)) && shop.Storage.GetItem(0, 0) == null, "restore one item and its footprint");
            Check(!shop.Get<ShopStorefront>().IsShutterOpen && shop.FrontCounter.IsEmpty, "restore the previous Run Check format with a closed empty front counter");
        }

        var counter = (JObject)snapshot["counter"];
        var placements = (JArray)counter["positions"];
        var items = (JArray)counter["items"]["items"];
        placements.Add(placements[0].DeepClone());
        items.Add(items[0].DeepClone());
        using (var player = Player.CreateNew(content.Perks))
        using (var shop = new ShopSession(player, content.ItemFactory))
        {
            shop.ReadData(snapshot);
            shop.Mount(runtime);
            Check(shop.Counter.PendingCount == 1 && ((JArray)shop.SaveData()["counter"]["items"]["items"]).Count == 2,
                "retain and resave an item blocked by an edited placement");
            var item = shop.Counter.GetItem(2, 1);
            Check(shop.TryMove(ShopArea.Counter, 2, 1, ShopArea.Storage, 0, 0) &&
                ShopGridContainsRecoveredItem(shop, item), "recover the other item when the original cell becomes free");
        }
        CheckGroupAndShutter(content, runtime);
        CheckTrayBoundaries(content);
        CheckFixtures(content, runtime);
        ShopServiceChecks.Run();
        Console.WriteLine("SHOP PASS stock, placement recovery, group move, front counter, and fixed-grid permissions and persistence.");
    }

    private static void CheckFixtures(ContentRegistration content, ItemRuntimeContext runtime)
    {
        var category = content.Categories.Get(ResourceId.Parse("ps::category/dossier_item"));
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, content.ItemFactory, dossierItems: category);
        shop.AddStartingItem(Item);
        Check(!shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.HiddenStash, 0, 0), "closed poster guards the hidden stash");
        Check(!shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.Dossier, 0, 0), "dossier rejects normal stock");
        Check(shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.DisplayCase, 0, 0), "display case holds regular stock");
        shop.AddStartingItem(Document);
        var paper = shop.Storage.GetItem(0, 0);
        paper.CustomName = "denied";
        Check(!shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.Dossier, 0, 0),
            "a session rule can veto the explicitly supplied dossier category");
        paper.CustomName = null;
        Check(shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.Dossier, 0, 0), "dossier accepts its registered category");
        shop.AddStartingItem(Item);
        Check(shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.Trash, 0, 0), "trash holds a retrievable item");
        shop.Get<ShopStorefront>().SetPosterRaised(true);
        Check(shop.TryMove(ShopArea.DisplayCase, 0, 0, ShopArea.HiddenStash, 0, 0), "raised poster exposes its two-by-two grid");
        shop.Get<ShopStorefront>().SetPosterRaised(false);
        shop.Mount(runtime);
        using var restoredPlayer = Player.CreateNew(content.Perks);
        using var restored = new ShopSession(restoredPlayer, content.ItemFactory, dossierItems: category);
        restored.ReadData(shop.SaveData());
        Check(!restored.Get<ShopStorefront>().IsPosterRaised && restored.GetGrid(ShopArea.HiddenStash).GetItem(0, 0) != null &&
            restored.GetGrid(ShopArea.Dossier).GetItem(0, 0)?.Definition.Id.Equals(Document) == true &&
            restored.TryMove(ShopArea.Trash, 0, 0, ShopArea.Storage, 0, 0), "restore all fixed holders and take back placed trash");
    }

    private static void CheckGroupAndShutter(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, content.ItemFactory);
        shop.AddStartingItem(Item);
        Check(shop.TryMove(ShopArea.Storage, 0, 0, ShopArea.Storage, 2, 0), "prepare second stock item");
        shop.AddStartingItem(Item);
        shop.Mount(runtime);
        var first = shop.Storage.GetItem(0, 0);
        var second = shop.Storage.GetItem(2, 0);
        var group = new HashSet<IGameItem>(ItemReferenceComparer.Instance) { first, second };
        Check(!shop.TryMoveGroup(ShopArea.Storage, ShopArea.FrontCounter, group, 0, 0), "guard the closed front counter");
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(!shop.TryMoveGroup(ShopArea.Storage, ShopArea.FrontCounter, group, 15, 0) &&
            ReferenceEquals(shop.Storage.GetItem(0, 0), first) && ReferenceEquals(shop.Storage.GetItem(2, 0), second),
            "reject a group that only partially fits");
        Check(shop.TryMoveGroup(ShopArea.Storage, ShopArea.Storage, group, 1, 0) &&
            ReferenceEquals(shop.Storage.GetItem(1, 0), first) && ReferenceEquals(shop.Storage.GetItem(3, 0), second),
            "move a group through its own previous cells");
        Check(shop.TryMoveGroup(ShopArea.Storage, ShopArea.FrontCounter, group, 1, 1) &&
            ReferenceEquals(shop.FrontCounter.GetItem(2, 1), first) && ReferenceEquals(shop.FrontCounter.GetItem(4, 1), second),
            "transfer both items with their original spacing");
        shop.Get<ShopStorefront>().SetShutterOpen(false);
        using var restoredPlayer = Player.CreateNew(content.Perks);
        using var restored = new ShopSession(restoredPlayer, content.ItemFactory);
        restored.ReadData(shop.SaveData());
        Check(!restored.Get<ShopStorefront>().IsShutterOpen && restored.FrontCounter.GetItem(2, 1) != null && restored.FrontCounter.GetItem(4, 1) != null,
            "restore occupied front counter behind the closed shutter");
        restored.Get<ShopStorefront>().SetShutterOpen(true);
        restored.ReturnCounterStock();
        Check(restored.FrontCounter.IsEmpty && restored.Counter.GetItem(0, 0) != null && restored.Counter.GetItem(2, 0) != null,
            "return front-counter stock to the inner counter first");
        restored.ReturnCounterStock();
        Check(restored.Counter.IsEmpty && restored.Storage.GetItem(0, 0) != null && restored.Storage.GetItem(2, 0) != null,
            "return the inner counter stock to storage");
        first = restored.Storage.GetItem(0, 0);
        second = restored.Storage.GetItem(2, 0);
        group.Clear(); group.Add(first); group.Add(second);
        var turn = new ShopFormation(0, 0, 1, true);
        Check(!restored.TryMoveGroup(ShopArea.Storage, ShopArea.Counter, group, 0, 0, turn)
            && first.Get<IItemShape>().Rotation == 0 && !second.Shape.Flip.Flipped,
            "an out-of-bounds group preview leaves both original shapes intact");
        Check(restored.TryMoveGroup(ShopArea.Storage, ShopArea.Counter, group, 5, 3, turn)
            && restored.Counter.GetItem(5, 3) == first && restored.Counter.GetItem(5, 0) == second,
            "turn and mirror both footprints and their spacing around the grabbed cell");
        using var anotherPlayer = Player.CreateNew(content.Perks);
        using var loaded = new ShopSession(anotherPlayer, content.ItemFactory);
        loaded.ReadData(restored.SaveData());
        var rotated = loaded.Counter.GetItem(5, 0).Get<IItemShape>();
        Check(rotated.Rotation == 1 && rotated.Flip.Flipped, "rotated and flipped placement survives loading");
    }

    private static bool ShopGridContainsRecoveredItem(ShopSession shop, IGameItem moved)
    {
        var recovered = shop.Counter.GetItem(2, 1);
        return shop.Counter.PendingCount == 0 && recovered?.IsMounted == true && !ReferenceEquals(moved, recovered) &&
            ReferenceEquals(moved, shop.Storage.GetItem(0, 0));
    }

    private static void CheckTrayBoundaries(ContentRegistration content)
    {
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, content.ItemFactory);
        shop.AddStartingItem(TwoTrays);
        shop.AddStartingItem(Tall);
        shop.AddStartingItem(Item);
        var host = shop.Storage.GetItem(0, 0);
        var tall = shop.Storage.GetItem(1, 0);
        var small = shop.Storage.GetItem(3, 0);
        var source = new InventorySurface(shop, ShopArea.Storage);
        var target = new ShopWindowTarget(ShopArea.Storage, host);
        var storage = host.Get<IWorkstationAccess>();
        var panel = host.Get<IItemInventoryPanel>();
        var first = new InventorySurface(shop, target, panel, storage, 0);
        var second = new InventorySurface(shop, target, panel, storage, 1);
        var selected = new HashSet<IGameItem> { tall };
        Check(!shop.TryPlaceSelection(source, first, selected, default, -1, 0) &&
            !shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 1, 0, ShopArea.Storage, 0, 0, 0) &&
            second.FindPackInput(tall) < 0 && shop.PackSelection(source, second, selected) == 0 &&
            ReferenceEquals(shop.Storage.GetItem(1, 0), tall), "oversize item stays at its source for direct, precise and automatic insertion");
        selected.Clear(); selected.Add(small);
        Check(second.FindPackInput(small) == 4 && shop.PackSelection(source, second, selected) == 1 &&
            storage.GetSlot(0).IsEmpty && ReferenceEquals(storage.GetSlot(4).Item, small),
            "automatic placement and its preview use the selected tray even when the first tray is also empty");
        var saved = content.ItemFactory.Save(host);
        using var restored = content.ItemFactory.Restore(saved);
        Check(restored.Get<IWorkstationAccess>().GetSlot(4).Item.Definition.Id.Equals(Item),
            "reloading preserves the selected region");
        var row = saved["components"][((IItemStateComponent)storage).StateKey]["contents"][0];
        row["slot"] = 0;
        row["item"] = content.ItemFactory.Save(tall);
        try
        {
            using var invalid = content.ItemFactory.Restore(saved);
            throw new InvalidOperationException("loaded a 2x3 placement across two tray regions");
        }
        catch (ArgumentException) { }
    }

    private sealed class TrayPanel : ItemComponent, IItemInventoryPanel
    {
        private readonly Workstation trays;
        internal TrayPanel(Workstation trays) => this.trays = trays;
        public int SectionCount => 2;
        public SlotGrid Region(int section) => new SlotGrid(4 * section, 2, 2);
        public int VisibleWidth(int section) => 2;
        public string SectionTitleKey(int section) => null;
        public bool TryGetPlacement(IGameItem item, out SlotPlacement p) => trays.Slots.TryGetPlacement(item, out p);
        public int Revision => trays.Slots.Version;
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private sealed class StockContent : ContentMod
    {
        private ItemCategoryDefinition dossierItems;
        internal StockContent() : base("ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Categories, RegisterCategories);
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
            plan.OnPostRegister(BuiltInFlows.Items, writer =>
                writer.Edit(writer.Shop.AdmitAreaItem).RegAfter(
                    (ref FunctionCall<(ShopSession Shop, ShopArea Area, IGameItem Item), bool> call) =>
                    {
                        if (call.Arguments.Area == ShopArea.Dossier && call.Arguments.Item.CustomName == "denied")
                            call.Result = false;
                    }));
        }

        private void RegisterCategories(CategoryWriter context) => dossierItems = context.RegisterCategory("dossier_item");
        private void RegisterItems(ItemWriter context)
        {
            var shape = ShapeGrid.Rectangle(2, 1);
            context.Register(new ItemDefinition(Item, builder => builder.Add<IItemShape>(new ItemShape(shape))));
            context.Register(new ItemDefinition(Tall, b => b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(2, 3)))));
            context.Register(new WorkstationDefinition(TwoTrays, ShapeGrid.Rectangle(1, 1), (b, definition) =>
            {
                var trays = new Workstation(definition, b.Factory, 8, (_, _) => true, new SlotGrid(0, 2, 2), new SlotGrid(4, 2, 2));
                b.Add<IWorkstationAccess>(trays);
                b.Add<IItemInventoryPanel>(new TrayPanel(trays));
            }));
            var document = new ItemDefinition(Document, builder => builder.Add<IItemShape>(new ItemShape(shape)));
            document.AddCategory(dossierItems);
            context.Register(document);
        }
    }
}
