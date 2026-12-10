using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class AutomaticTransferSaveChecks
{
    internal static void Run()
    {
        var definition = new ItemDefinition(ResourceId.Parse("synthetic::item/transfer_save_check"), ShapeGrid.Rectangle(1, 1));
        var registry = new ItemRegistry();
        registry.Register(definition);
        var factory = new ItemFactory(registry);
        var ownership = new ItemPossession();
        var origin = new ShopGrid(1, 1, ownership);
        var reloaded = new ShopGrid(1, 1);
        using var item = factory.Create(definition);
        using var blocker = factory.Create(definition);
        item.CustomName = "original";
        blocker.CustomName = "blocker";
        var target = new RejectingHolder(() => Check(origin.Place(blocker, 0, 0), "destination fills the source slot then rejects"));
        try
        {
            Check(origin.Place(item, 0, 0), "place original");
            Check(!origin.InventoryRegion.TryTransfer(item, target.Region), "the destination rejects the transfer");
            Check(target.Attempts == 1 && ReferenceEquals(origin.GetItem(0, 0), blocker) &&
                origin.WaitingForSpace.Single() == item && ownership.Contains(item) && ownership.Contains(blocker),
                "the original stays in the persisted source queue and the blocker is never exported");

            reloaded.Restore(factory, origin.Save(factory));
            Check(reloaded.GetItem(0, 0).CustomName == "blocker" && reloaded.PendingCount == 1 &&
                reloaded.WaitingForSpace.Single().CustomName == "original",
                "save and reload preserve exactly one original and one blocker");
            Check(reloaded.Export(0, 0, out var removed), "release the occupied source slot");
            removed.Destroy();
            reloaded.RetryPending();
            Check(reloaded.PendingCount == 0 && reloaded.GetItem(0, 0).CustomName == "original",
                "when space becomes available the original returns exactly once");
        }
        finally
        {
            reloaded.DestroyContents();
            origin.DestroyContents();
        }
        VerifyNestedContainer(registry, factory, definition);
        Console.WriteLine("Automatic transfer: real shop recovery queue survives save/load and returns the item exactly once.");
    }

    private static void VerifyNestedContainer(ItemRegistry registry, ItemFactory factory, ItemDefinition itemDefinition)
    {
        var definition = new ItemDefinition(ResourceId.Parse("synthetic::item/transfer_save_container"), ShapeGrid.Rectangle(1, 1));
        definition.Extend(builder => builder.Add<NestedStorage>(new NestedStorage()));
        registry.Register(definition);
        var source = new ShopGrid(1, 1, new ItemPossession());
        var reloaded = new ShopGrid(1, 1);
        using var container = factory.Create(definition);
        using var item = factory.Create(itemDefinition);
        using var blocker = factory.Create(itemDefinition);
        item.CustomName = "nested original";
        blocker.CustomName = "nested blocker";
        var nested = container.Get<NestedStorage>();
        try
        {
            Check(source.Place(container, 0, 0) && nested.Place(item), "put the original in the installed container");
            var target = new RejectingHolder(() => Check(nested.Place(blocker), "occupy the vacated nested slot"));
            Check(!nested.Region.TryTransfer(item, target.Region) && target.Attempts == 1 &&
                nested.Contents == blocker && source.WaitingForSpace.Single() == item,
                "walk the holder chain to the shop when a nested source cannot restore its item");
            reloaded.Restore(factory, source.Save(factory));
            Check(reloaded.GetItem(0, 0).Get<NestedStorage>().Contents.CustomName == "nested blocker" &&
                reloaded.WaitingForSpace.Single().CustomName == "nested original",
                "round-trip both the nested slot and the fallback queue");
        }
        finally
        {
            reloaded.DestroyContents();
            source.DestroyContents();
        }
    }

    private sealed class NestedStorage : ItemComponent, ISlotStorageOwner, IItemDocumentStateComponent
    {
        private static readonly SlotGrid Grid = new(0, 1, 1);
        private readonly SlotStorage contents;
        internal NestedStorage() => contents = new SlotStorage(new[] { new BasicSlot() }, this);
        internal InventoryRegion Region => new(contents, Grid);
        internal IGameItem Contents => contents.GetSlot(0).Item;
        internal bool Place(IGameItem item) => contents.TryPutGrid(item, Grid, 0, 0, 0);
        public string StateKey => "synthetic::component/test_transfer_container";
        public int SchemaVersion => 1;
        public JObject SaveData() => throw new NotSupportedException();
        public void ReadData(JObject data, int schemaVersion) => throw new NotSupportedException();
        public JObject SaveData(IItemFactory operation) =>
            Contents == null ? new JObject() : new JObject { ["item"] = operation.Save(Contents) };
        public void ReadData(JObject data, int schemaVersion, IItemFactory operation)
        {
            if (data["item"] is not JObject saved) return;
            var item = operation.Restore(saved);
            if (Place(item)) return;
            item.Destroy();
            throw new InvalidOperationException("nested restore rejected");
        }
        protected override void OnDestroyed() => contents.DestroyContents();
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private sealed class RejectingHolder : ItemComponent, IItemSlotTransfer, IItemSlotAdmission, ISlotStorageOwner
    {
        private readonly Action reject;
        internal InventoryRegion Region { get; }
        internal int Attempts { get; private set; }
        internal RejectingHolder(Action reject)
        {
            this.reject = reject;
            Region = new InventoryRegion(new SlotStorage(new[] { new BasicSlot(), new BasicSlot() }, this), new SlotGrid(0, 2, 1));
        }
        public bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) => true;
        public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
        {
            if (Attempts++ == 0) reject();
            return false;
        }
        public ISlotBase GetSlot(int index) => Region.Storage.GetSlot(index);
        public bool TryExportItem(int index, out IGameItem item, string side = null) => Region.Storage.TryExport(index, out item);
    }
}
