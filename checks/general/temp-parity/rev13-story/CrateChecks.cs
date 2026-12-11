// TEMP-PARITY: REV13
using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

internal static partial class Program
{
    private static readonly ResourceId PackedBandageOrder = new("test", "shop_order", "packed_bandage");
    private static readonly ResourceId TestCard = new("test", "item", "medical_pass");
    private static readonly ResourceId TestSample = new("test", "item", "cold_sample");
    private static readonly ResourceId TestCase = new("test", "item", "supply_case");

    private sealed class TestCardTool : IItemTargetTool, ISharableComponent
    {
        public bool CanUseOn(IGameItem target) => true;
        public bool TryUseOn(IGameItem target) => throw new Exception("Sealed target did not receive the drop");
    }

    private sealed class TestSupplyLocker : ItemGridContainer, ILockableStorage, IItemNewInstanceInitializer
    {
        private readonly IItemFactory factory;
        private bool sealedLocker = true;
        public bool IsLocked => sealedLocker && Owner?.Lifecycle != ItemLifecycle.Constructing;
        internal TestSupplyLocker(ItemBuilder b) : base(b.Factory, 3, 2, _ => true)
        {
            factory = b.Factory;
            b.Add<IItemNewInstanceInitializer>(this);
            b.Add<ILockableStorage>(this);
            b.Add<IItemContents>(this);
            ItemDropTarget.For(b);
        }
        public void InitializeNew()
        {
            var sample = factory.Create(TestSample);
            if (TryPutItem(sample, 2)) return;
            sample.Destroy();
            throw new Exception("Could not pack the sample");
        }
        protected override void OnCreated()
        {
            base.OnCreated();
            Owner.Get<IItemDropTarget>().OnDropItem.Subscribe(Unlock);
            CrateLockType.Supply.SealedCrates.SetActive(Owner, true);
        }
        protected override void OnDestroyed()
        {
            if (Owner != null && Owner.TryGet<IItemDropTarget>(out var target)) target.OnDropItem.Unsubscribe(Unlock);
            base.OnDestroyed();
        }
        public void Unlock()
        {
            sealedLocker = false;
            CrateLockType.Supply.SealedCrates.SetActive(Owner, false);
        }
        private ItemDropResult Unlock(IGameItem item, ItemDropPhase phase)
        {
            if (!IsLocked) return ItemDropResult.Pass;
            if (!item.Definition.Id.Equals(TestCard)) return ItemDropResult.Reject;
            if (phase == ItemDropPhase.Use) Unlock();
            return ItemDropResult.Accept;
        }
    }

    private static void RegisterCrateFixture(ItemWriter w)
    {
        var card = new CrateKeycard(CrateLockType.Medical);
        w.Register(new ItemDefinition(TestCard, ShapeGrid.SingleCell, b =>
        {
            b.Add<ICrateKeycard>(card);
            b.Add<IItemTargetTool>(new TestCardTool());
        }));
        w.Register(new ItemDefinition(TestSample, ShapeGrid.SingleCell, b =>
            b.Add<IItemTemperature>(new ItemTemperature(0, 1))));
        w.Register(new ItemDefinition(TestCase, ShapeGrid.SingleCell, b =>
            new TestSupplyLocker(b)));
        w.Items.Get(Id("item/med_box")).Extend(b =>
        {
            var factory = b.Factory;
            b.Add<IItemNewInstanceInitializer>(new PackMedicalCrate(factory));
        });
    }

    private sealed class PackMedicalCrate : ItemComponent, IItemNewInstanceInitializer
    {
        private readonly IItemFactory factory;
        internal PackMedicalCrate(IItemFactory factory) => this.factory = factory;
        public void InitializeNew()
        {
            var bandage = factory.Create(Id("item/bandage_item"));
            if (Owner.Get<IItemGridStorage>().TryPutItem(bandage, 0)) return;
            bandage.Destroy();
            throw new Exception("Could not pack the medical crate during private initialization");
        }
    }

    private static void CheckCrateDrop(ShopSession shop)
    {
        var factory = shop.ItemFactory;
        var wrong = factory.Create(Id("item/eng_keycard"));
        var pass = factory.Create(TestCard);
        Check(shop.Storage.Place(wrong, 0, 0) && shop.Storage.Place(pass, 2, 0), "place actual cards");
        IGameItem crate = null;
        Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(Id("item/med_box"), 0, box => crate = box), "visitor offers sealed crate");
        var sounds = new System.Collections.Generic.List<ResourceId>();
        using var audio = crate.Runtime.Events.Subscribe<ItemSound>(e => sounds.Add(e.Clip));
        var at = shop.FrontCounter.Position(crate).OriginIndex;
        int x = at % shop.FrontCounter.Width, y = at / shop.FrontCounter.Width;
        Check(shop.TryMove(ShopArea.FrontCounter, x, y, ShopArea.Counter, 0, 0), "weigh consigned crate");
        bool Drop(int sourceX) => shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, sourceX, 0, ShopArea.Counter, 0, 0);
        var slots = crate.Get<ILockableStorage>();
        var held = shop.Player.HeldItems;
        IGameItem goods;
        var contents = crate.Get<IItemContents>();
        Check(ReferenceEquals(slots, crate.Storage) && ReferenceEquals(slots, crate.Get<IItemStorageAccess>()) &&
            ReferenceEquals(slots, crate.Get<IItemGridStorage>()) && ReferenceEquals(slots, contents) &&
            !contents.ContainedItems.Any() && contents.PhysicalChildren.Single().Definition.Id.Equals(Id("item/bandage_item")),
            "a sealed crate retains its registered capabilities and distinguishes inventory access from physical membership");
        Check(slots.IsLocked && ItemWindows.Build(crate) == null &&
            held.Count(CrateLockType.Medical.SealedCrates) == 0 && !Drop(2), "visitor retains title before purchase");
        Check(shop.Get<ShopCounterTrade>().TryTradeAt(crate, TradeDirection.PlayerBuys, 0) && held.Count(CrateLockType.Medical.SealedCrates) == 1, "buying a sealed crate updates the player's lock count");
        goods = shop.OwnedItems().Single(i => i.Definition.Id.Equals(Id("item/bandage_item")) && !shop.OwnedItems(true).Contains(i));
        Check(shop.Get<ShopOrderBoard>().TryIssueOrder(PackedBandageOrder), "issue an order for the packed bandage");
        var order = shop.Get<ShopOrderBoard>().Orders.Single(o => o.Definition.Id.Equals(PackedBandageOrder));
        Check(!shop.Get<ShopOrderBoard>().CanDeliverOrder(order) && !shop.Get<ShopOrderBoard>().TryDeliverOrder(order), "the order cannot consume sealed stock");
        Check(shop.Get<ShopItemActions>().DropOn(ShopArea.Storage, 0, 0, ShopArea.Counter, 0, 0) == ItemDropResult.Reject && shop.Storage.Contains(wrong) && slots.IsLocked && TradeValue.Of(crate) == 200 &&
            slots.GetSlot(0) == null && slots.NextExport() == -1 && !slots.TryExportItem(0, out _) &&
            slots.FindInput(wrong) == -1 && !slots.TryPutItem(wrong, 3) && !shop.OwnedItems(accessibleOnly: true).Contains(goods),
            "wrong card, quick transfer and order selection leave the seal and packed goods untouched");
        Check(sounds.SequenceEqual(new[] { SupplyCrates.WrongCardSound }), "single wrong-card beep on use");
        using (var restored = factory.Restore(factory.Save(crate)))
            Check(ReferenceEquals(restored.Storage, restored.Get<ILockableStorage>()) && restored.Get<ILockableStorage>().IsLocked &&
                !restored.Get<ITradeContents>().ContainedItems.Any() && restored.Get<IItemContents>().PhysicalChildren.Count() == 1, "sealed crate restores packed contents privately");
        Check(ShopItemActions.MayDropOn(pass, crate) && Drop(2) && pass.Lifecycle == ItemLifecycle.Destroyed &&
            !slots.IsLocked && held.Count(CrateLockType.Medical.SealedCrates) == 0 && slots.GetSlot(0).Item == goods &&
            crate.UnitValue == 15 && TradeValue.Of(crate) == 15 + goods.UnitValue &&
            ItemWindows.Build(crate) is ItemInventoryWindow && shop.OwnedItems(accessibleOnly: true).Contains(goods),
            "one target callback consumes the mod card, opens the original contents and updates price and title");
        Check(sounds.SequenceEqual(new[] { SupplyCrates.WrongCardSound, SupplyCrates.OpenSound }), "preview is silent and successful use clicks once");
        using (var reopened = factory.Restore(factory.Save(crate)))
            Check(reopened.Storage is ILockableStorage { IsLocked: false } && reopened.Get<IItemStorageAccess>().NextExport() == 0 &&
                reopened.UnitValue == 15, "opened crate stays accessible");
        var security = factory.Create(Id("item/sec_box"));
        var command = factory.Create(Id("item/cmd_keycard"));
        Check(shop.Storage.Place(security, 4, 0) && shop.Storage.Place(command, 10, 0) &&
            shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,10,0,ShopArea.Storage,4,0) && command.Lifecycle == ItemLifecycle.Destroyed &&
            security.Get<IContraband>().Level == 0 && security.Get<IItemSpriteVariant>().Art.Id.Id.EndsWith("sec_box_u"),
            "command card opens security crate and updates contraband and art");
        var bag = factory.Create(Id("item/fanny_pack"));
        var engineering = factory.Create(Id("item/eng_box"));
        var dispatch = bag.Get<IItemGridStorage>();
        Check(shop.Storage.Place(bag, 4, 5) && shop.Storage.Place(engineering, 9, 5) && shop.Storage.Export(wrong) &&
            dispatch.TryPutItem(wrong, 0), "put engineering card in a carried container");
        Check(shop.Get<ShopItemActions>().DropOn(new ShopWindowTarget(new ShopWindowTarget(ShopArea.Storage, bag), dispatch, 0, wrong),
            new ShopWindowTarget(ShopArea.Storage, engineering)) == ItemDropResult.Accept && wrong.Lifecycle == ItemLifecycle.Destroyed &&
            dispatch.NextExport() < 0 && engineering.Storage != null &&
            !engineering.Categories.Contains(Id("category/supply_crate")), "the engineering card opens the engineering crate through a nested card drop");
        using var spare = factory.Create(Id("item/med_keycard"));
        Check(shop.Storage.Place(spare, 0, 0) && crate.Get<IItemDropTarget>().OnDropItem.Invoke(spare, ItemDropPhase.Use) == ItemDropResult.Pass && spare.Lifecycle == ItemLifecycle.Alive &&
            shop.Get<ShopItemActions>().TryEject(ShopArea.Counter,0,0), "open seal does not spend another card and contents can be removed");
        Check(shop.Get<ShopOrderBoard>().TryDeliverOrder(order) && order.Delivered && goods.Lifecycle == ItemLifecycle.Destroyed,
            "deliver the original goods after opening the crate");
        var locker = factory.Create(TestCase);
        var reusableKey = factory.Create(TestCard);
        var watch = new System.Diagnostics.Stopwatch();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        var first = locker.Storage;
        watch.Stop();
        double firstMs = watch.Elapsed.TotalMilliseconds;
        long firstBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        int available = 0;
        bytes = GC.GetAllocatedBytesForCurrentThread();
        watch.Restart();
        for (int i = 0; i < 100000; i++)
            if (((i & 1) == 0 ? locker : crate).Storage != null) available++;
        watch.Stop();
        long repeatedBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Check(ReferenceEquals(first, locker.Get<ILockableStorage>()) && available == 100000 && repeatedBytes == 0,"open and sealed storage reads are direct and allocation-free");
        Console.WriteLine($"Crate storage, offline: first {firstMs:F4} ms / {firstBytes} B, 100000 alternating reads {watch.Elapsed.TotalMilliseconds:F3} ms / {repeatedBytes} B.");
        Check(shop.Storage.Place(locker, 0, 7) && shop.Storage.Place(reusableKey, 1, 7), "place the external lockbox and key");
        var externalContents = locker.Get<IItemContents>();
        var sample = externalContents.PhysicalChildren.Single();
        shop.OnFixedUpdate(1);
        Check(!externalContents.ContainedItems.Any() && held.Contains(sample) && sample.Get<IItemTemperature>().Temperature > 0,
            "sealed mod stock receives ownership and ambient heat through the ordinary contents binding");
        Check(locker.Storage is ILockableStorage { IsLocked: true } &&
            shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,1,7,ShopArea.Storage,0,7) && locker.Storage is TestSupplyLocker &&
            reusableKey.Lifecycle == ItemLifecycle.Alive,
            "an external storage receives the original drop itself and decides to keep its reusable key");

        var dispatchTarget = locker.Get<IItemDropTarget>().OnDropItem;
        int calls = 0;
        ItemDropResult Listen(IGameItem item, ItemDropPhase phase)
        {
            Check(ReferenceEquals(item, spare), "additional listener receives the actual item");
            if (phase == ItemDropPhase.Use) calls++;
            return ItemDropResult.Accept;
        }
        using var loose = factory.Create(Id("item/service_box"));
        using var looseKey = factory.Create(Id("item/cmd_keycard"));
        Check(loose.Get<IItemDropTarget>().OnDropItem.Invoke(looseKey, ItemDropPhase.Use) == ItemDropResult.Accept &&
            !loose.Get<ILockableStorage>().IsLocked && looseKey.Lifecycle == ItemLifecycle.Destroyed,
            "standalone interaction has no shop possession dependency");
        dispatchTarget.Subscribe(Listen);
        Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Storage, 0, 7) && calls == 1 &&
            shop.Storage.Contains(spare), "a second listener can handle a drop after unlock");
        dispatchTarget.Unsubscribe(Listen);
        Check(shop.Storage.Export(spare) && dispatch.TryPutItem(spare, 0), "move the same card into the source bag");
        var nestedCard = new ShopWindowTarget(new ShopWindowTarget(ShopArea.Storage, bag), dispatch, 0, spare);
        Check(shop.Get<ShopItemActions>().DropOn(nestedCard, new ShopWindowTarget(ShopArea.Storage, locker)) == ItemDropResult.Accept && calls == 1 &&
            dispatch.NextExport() < 0 &&
            locker.Storage.GetSlot(0)?.Item == spare, "after unsubscribing ordinary placement handles the same drop");
    }
}
