using System;
using System.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

internal static class InventoryTransferChecks
{
    internal static void Run()
    {
        var id = ResourceId.Parse("warehouse::item/transfer_check");
        var registry = new ItemRegistry();
        registry.Register(new ItemDefinition(id, ShapeGrid.Rectangle(1, 1)));
        var factory = new ItemFactory(registry);

        var single = new SlotGrid(0, 1, 1);
        var doubleWide = new SlotGrid(0, 2, 1);

        IGameItem Create(string name)
        {
            var item = factory.Create(id);
            item.CustomName = name;
            return item;
        }
        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }
        static void Expect(InvalidOperationException expected, Action move)
        {
            try { move(); }
            catch (InvalidOperationException actual) when (ReferenceEquals(expected, actual)) { return; }
            throw new Exception("Missing original transfer exception.");
        }

        using (var item = Create("original"))
        using (var blocker = Create("blocker"))
        {
            var root = new RecoveryHolder();
            var source = new SlotStorage(new[] { new BasicSlot() }, root);
            var target = new ScriptedTarget(doubleWide, (_, _, _) =>
            {
                Check(source.TryPutGrid(blocker, single, 0, 0, 0), "callback occupies the vacated slot");
                return false;
            });
            Check(source.TryPutGrid(item, single, 0, 0, 0), "initial placement");
            Check(!new InventoryRegion(source, single).TryTransfer(item, target.Region), "intentionally rejected move");
            Check(target.Attempts == 1 && source.TryGetPlacement(blocker, out _) && root.Pending.Single() == item,
                "keep the blocker in place and recover only the original");
            Check(item.IsHeld() && blocker.IsHeld() && target.Storage.ItemCount == 0, "both items retain unique homes");

            var data = factory.SaveMany(source.Items.Concat(root.Pending));
            var restored = factory.RestoreMany(data);
            try
            {
                Check(restored.Count == 2 && restored.Count(i => i.CustomName == "original") == 1 &&
                    restored.Count(i => i.CustomName == "blocker") == 1, "both instances survive one save/reload");
            }
            finally { foreach (var i in restored) i.Destroy(); }
        }

        using (var item = Create("export observer"))
        {
            var root = new RecoveryHolder();
            var source = new SlotStorage(new[] { new BasicSlot() }, root);
            var target = new ScriptedTarget(single, (_, _, _) => false);
            var error = new InvalidOperationException("export observer failed after detach");
            Check(source.TryPutGrid(item, single, 0, 0, 0), "initial placement");
            source.LayoutChanged += FailOnce;
            void FailOnce() { source.LayoutChanged -= FailOnce; throw error; }
            Expect(error, () => new InventoryRegion(source, single).TryTransfer(item, target.Region));
            Check(source.TryGetPlacement(item, out _) && !root.Pending.Any() && target.Attempts == 0,
                "export exception returns original to its slot and propagates");
        }

        using (var item = Create("target accepted before notification"))
        {
            var root = new RecoveryHolder();
            var source = new SlotStorage(new[] { new BasicSlot() }, root);
            var error = new InvalidOperationException("destination threw after attaching");
            var target = new ScriptedTarget(single, (holder, incoming, _) =>
            {
                Check(holder.Storage.TryPutGrid(incoming, single, 0, 0, 0), "destination takes custody");
                throw error;
            });
            Check(source.TryPutGrid(item, single, 0, 0, 0), "initial placement");
            Expect(error, () => new InventoryRegion(source, single).TryTransfer(item, target.Region));
            Check(target.Storage.TryGetPlacement(item, out _) && !source.TryGetPlacement(item, out _) && !root.Pending.Any(),
                "an already-accepted item is never rolled back or duplicated");
        }

        using (var item = Create("extract-only source"))
        {
            var source = new ExtractOnlySource();
            var target = new ScriptedTarget(single, (_, _, _) => false);
            Check(source.Storage.TryPutGrid(item, single, 0, 0, 0), "initial output placement");
            Check(!new InventoryRegion(source.Storage, single).TryTransfer(item, target.Region) &&
                source.Storage.TryGetPlacement(item, out _) && source.Restores == 1 && source.Recoveries == 0,
                "source-specific restore is used without treating extract-only slots as inputs");
        }

        using (var item = Create("attached despite false result"))
        {
            var root = new RecoveryHolder();
            var source = new SlotStorage(new[] { new BasicSlot() }, root);
            var target = new ScriptedTarget(single, (holder, incoming, _) =>
            {
                Check(holder.Storage.TryPutGrid(incoming, single, 0, 0, 0), "destination takes custody");
                return false;
            });
            Check(source.TryPutGrid(item, single, 0, 0, 0), "initial placement");
            Check(new InventoryRegion(source, single).TryTransfer(item, target.Region) &&
                target.Storage.TryGetPlacement(item, out _) && source.ItemCount == 0 && !root.Pending.Any(),
                "physical commit wins over a misleading false return");
        }

        using (var item = Create("blocked source before export"))
        using (var blocker = Create("new occupant during preview"))
        {
            var root = new RecoveryHolder();
            var source = new SlotStorage(new[] { new BasicSlot() }, root);
            var target = new ScriptedTarget(single, (_, _, _) => throw new Exception("should never commit"))
            {
                Preview = () => source.TryExport(0, out _) && source.TryPutGrid(blocker, single, 0, 0, 0)
            };
            Check(source.TryPutGrid(item, single, 0, 0, 0), "initial placement");
            Check(!new InventoryRegion(source, single).TryTransfer(item, target.Region), "preview changed the source");
            Check(source.TryGetPlacement(blocker, out _) && root.Pending.Single() == item && target.Attempts == 0,
                "revalidate after preview, preserve the blocker and rehome the original");
        }

        using (var item = Create("retry in next target slot"))
        {
            var root = new RecoveryHolder();
            var source = new SlotStorage(new[] { new BasicSlot() }, root);
            var target = new ScriptedTarget(doubleWide, (holder, incoming, index) =>
                index == 1 && holder.Storage.TryPutGrid(incoming, doubleWide, 1, 0, 0));
            Check(source.TryPutGrid(item, single, 0, 0, 0), "initial placement");
            Check(new InventoryRegion(source, single).TryTransfer(item, target.Region) &&
                target.Attempts == 2 && target.Storage.TryGetPlacement(item, out var position) && position.OriginIndex == 1 &&
                source.ItemCount == 0 && !root.Pending.Any(), "retry is allowed after exact recovery to source");
        }

        using (var item = Create("no persisted owner"))
        {
            var source = new SlotStorage(new[] { new BasicSlot() });
            var target = new ScriptedTarget(single, (_, _, _) => true);
            Check(source.TryPutGrid(item, single, 0, 0, 0), "initial placement");
            Check(!new InventoryRegion(source, single).TryTransfer(item, target.Region) &&
                source.TryGetPlacement(item, out _) && target.Attempts == 0, "no fallback: refuse before detaching");
        }
        Console.WriteLine("Automatic transfer: exact rollback, durable handoff, callback exceptions, source identity and retry passed.");
    }

    private sealed class RecoveryHolder : IItemTransferRecovery
    {
        private readonly PendingSlotItems<int> items = new();
        internal System.Collections.Generic.IEnumerable<IGameItem> Pending => items.UnplacedItems;
        public void KeepDetachedTransferItem(IGameItem item) => items.Add(0, item);
    }

    private sealed class ExtractOnlySource : ItemComponent, IItemSlotTransfer, IItemSlotRestore, IItemTransferRecovery
    {
        internal SlotStorage Storage { get; }
        internal int Restores { get; private set; }
        internal int Recoveries { get; private set; }
        private readonly PendingSlotItems<int> pending = new();
        internal ExtractOnlySource() => Storage = new SlotStorage(new[] { new BasicSlot() }, this);
        public bool TryRestoreItem(IGameItem item, SlotPlacement placement, SlotGrid region)
        {
            Restores++;
            return Storage.TryPutGrid(item, region, 0, 0, item.Shape.Rotation);
        }
        public void KeepDetachedTransferItem(IGameItem item) { Recoveries++; pending.Add(0, item); }
        public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) => false;
        public ISlotBase GetSlot(int index) => Storage.GetSlot(index);
        public bool TryExportItem(int index, out IGameItem item, string side = null) => Storage.TryExport(index, out item);
    }

    private sealed class ScriptedTarget : ItemComponent, ISlotStorageOwner, IItemSlotAdmission, IItemSlotTransfer
    {
        private readonly Func<ScriptedTarget, IGameItem, int, bool> commit;
        internal Func<bool> Preview { get; set; }
        internal InventoryRegion Region { get; }
        internal SlotStorage Storage => Region.Storage;
        internal int Attempts { get; private set; }
        internal ScriptedTarget(SlotGrid grid, Func<ScriptedTarget, IGameItem, int, bool> commit)
        {
            this.commit = commit;
            Region = new InventoryRegion(new SlotStorage(Enumerable.Range(0, grid.Width).Select(_ => new BasicSlot()), this), grid);
        }
        public bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) => Preview?.Invoke() ?? true;
        public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
        {
            Attempts++;
            return commit(this, item, index);
        }
        public ISlotBase GetSlot(int index) => Storage.GetSlot(index);
        public bool TryExportItem(int index, out IGameItem item, string side = null) => Storage.TryExport(index, out item);
    }
}
