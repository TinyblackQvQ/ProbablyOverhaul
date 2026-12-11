using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

static class SlotReviewChecks
{
    private static int assertions;
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { assertions++; return; } throw new Exception("Expected " + typeof(T).Name); }
    internal static void Run()
    {
        var constructor = typeof(SlotPlacement).GetConstructor(new[] { typeof(IGameItem), typeof(int), typeof(int), typeof(bool) });
        Check(constructor != null, "an external inventory can construct a public slot placement");
        var registry = new ItemRegistry(); var factory = new ItemFactory(registry);
        var moduleId = new ResourceId("review", "item", "module");
        var singleId = new ResourceId("review", "item", "single");
        registry.Register(new ItemDefinition(moduleId, b => b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(2, 1)))));
        registry.Register(new ItemDefinition(singleId, b => b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1, 1)))));
        using var module = factory.Create(moduleId); using var other = factory.Create(singleId);
        var storage = new SlotStorage(Empty(4)); storage.Start(); var grid = new SlotGrid(0, 4, 1);
        Check(storage.TryPutGrid(module, grid, 0, 0, 0) && storage.GetSlot(1) is ModuleOccupy, "fixture has a real occupancy marker");
        Check(storage.CanPutSingle(module, 1) && storage.TryPutSingle(module, 1) && storage.GetSlot(1) is BasicSlot,
            "own marker is unwrapped by Remove before the single-slot cast");
        Check(storage.ItemCount == 1 && storage.GetSlot(0).IsEmpty && ReferenceEquals(storage.GetSlot(1).Item, module) &&
            storage.TryGetPlacement(module, out var placement) && !placement.IsGrid && placement.MainIndex == 1,
            "grid-to-single move retains one placement and frees the old cells");
        Check(storage.TryPutGrid(module, grid, 0, 0, 0) && !storage.CanPutSingle(other, 1) && !storage.TryPutSingle(other, 1),
            "a different item is rejected before touching someone else's marker");
        Check(storage.TryExport(1, out var exported) && ReferenceEquals(exported, module) && storage.ItemCount == 0,
            "exporting through a marker still resolves its main item");

        var tallId = new ResourceId("review", "item", "tall");
        registry.Register(new ItemDefinition(tallId, v => v.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(2, 3)))));
        using var tall = factory.Create(tallId);
        var shared = new SlotStorage(Empty(8));
        var first = new SlotGrid(0, 2, 2);
        var second = new SlotGrid(4, 2, 2);
        Expect<ArgumentOutOfRangeException>(() => first.Index(2, 0));
        Expect<ArgumentOutOfRangeException>(() => first.Index(0, 2));
        Check(!shared.CanPutGrid(tall, first, 0, 0, 0) && !shared.TryPutGrid(tall, first, 0, 0, 0) &&
            !shared.TryPutGrid(tall, second, 0, 0, 1) && shared.ItemCount == 0 && shared.Version == 0,
            "a 2x3 footprint cannot use the next empty 2x2 region in either orientation");
        Check(shared.TryPutGrid(module, first, 0, 1, 0), "put a two-cell item in the last row of the first region");
        int version = shared.Version;
        var split = new[] { 0, 1, 2, 4, 3, 5, 6, 7 };
        Check(!shared.Reconfigure(Empty(8), split, i => i < 4 ? first : second) && shared.Version == version &&
            shared.GetSlot(3) is ModuleOccupy && shared.GetSlot(4).IsEmpty,
            "remapping one occupied marker into the next region leaves the old layout intact");
        var wrap = new[] { 0, 3, 1, 2, 4, 5, 6, 7 };
        Check(!shared.Reconfigure(Empty(8), wrap) && shared.Version == version,
            "neighboring flat indices across the end of a row do not form a horizontal footprint");
        Check(shared.Reconfigure(Empty(8), new[] { 4, 5, 6, 7, 0, 1, 2, 3 }, i => i < 4 ? first : second) &&
            shared.TryExport(7, out var movedModule) && ReferenceEquals(module, movedModule),
            "an intact footprint can move to a different declared region");

        using var a = factory.Create(singleId); using var b = factory.Create(singleId);
        var source = new SlotStorage(Empty(2)); var occupied = new SlotStorage(Empty(1)); source.Start(); occupied.Start();
        source.TryPutSingle(a, 0); occupied.TryPutSingle(b, 0);
        var original = source.GetSlot(0); var incoming = occupied.GetSlot(0);
        Check(!source.Reconfigure(new ISlotBase[] { incoming, new BasicSlot() }, new[] { 0, 1 }),
            "reconfigure must reject silently overwriting a distinct occupied target");
        Check(source.Count == 2 && source.ItemCount == 1 && ReferenceEquals(source.GetSlot(0), original) &&
            source.TryGetPlacement(a, out var unchanged) && unchanged.MainIndex == 0 && ReferenceEquals(incoming.Item, b),
            "a rejected occupied-target remap preserves both items, slots and placements");
        Check(!source.Reconfigure(new ISlotBase[] { new BasicSlot(), new BasicSlot(), incoming }, new[] { 0, 1 }),
            "layout remap cannot inject untracked occupied cells outside the mapping");
        Check(source.Reconfigure(new ISlotBase[] { original, new BasicSlot() }, new[] { 0, 1 }),
            "same mapped occupied slot reference remains legal for machine upgrades");
        Check(source.Reconfigure(Empty(2), new[] { 1, 0 }) && ReferenceEquals(source.GetSlot(1), original) &&
            source.TryGetPlacement(a, out var moved) && moved.MainIndex == 1,
            "valid relocation into an empty template preserves slot identity and updates the placement");
        var locked = new LockableSlot();
        Check(source.Reconfigure(new ISlotBase[] { locked, original }, new[] { 0, 1 }) &&
            ReferenceEquals(source.GetSlot(0), locked) && locked.IsLocked, "empty remapped slot keeps its new policy");
        var newMain = new LockableSlot(false);
        var newMarker = new LockableSlot(true);
        Check(storage.TryPutGrid(module, grid, 0, 0, 0) &&
            storage.Reconfigure(new ISlotBase[] { newMain, newMarker, null, null }, new[] { 0, 1, 2, 3 }) &&
            ReferenceEquals(storage.GetSlot(0), newMain) &&
            storage.GetSlot(1) is ModuleOccupy occupiedCell && ReferenceEquals(occupiedCell.MainSlot, newMain) &&
            storage.TryExport(1, out var remapped) && ReferenceEquals(remapped, module) &&
            ReferenceEquals(storage.GetSlot(1), newMarker) && newMarker.IsLocked && newMain.IsEmpty,
            "both ends of an occupied footprint adopt the supplied special cells and reveal their policies on export");
        CheckRefresh(factory, registry, other);
        a.Destroy();
        Check(a.Components.Count == 0 && !a.Components.TryGet<IItemShape>(out _), "destroyed component collections read as empty");
        Expect<KeyNotFoundException>(() => a.Components.Get<IItemShape>());
        storage.DestroyContents(); source.DestroyContents(); occupied.DestroyContents();
        Console.WriteLine($"SLOT REVIEW PASS {assertions} assertions: actual marker moves, collision rejection and destroyed-query contract.");
    }
    private sealed class ChangingShape : ItemComponent, IItemShape
    {
        public IItemFlip Flip => null;
        public ShapeGrid Grid { get; set; } = ShapeGrid.Rectangle(1, 1);
        public int Rotation { get; set; }
    }

    private static void CheckRefresh(ItemFactory factory, ItemRegistry registry, IGameItem blocker)
    {
        var id = new ResourceId("review", "item", "growing");
        registry.Register(new ItemDefinition(id, b => {
            b.Add<IItemShape>(new ChangingShape());
        }));
        using var item = factory.Create(id);
        var shape = (ChangingShape)item.Get<IItemShape>();
        var grid = new SlotGrid(1, 3, 2);
        var storage = new SlotStorage(Empty(7));
        storage.Start();
        bool allowSecond = false;
        Check(storage.TryPutGrid(item, grid, 0, 0, 0, index => index != 2 || allowSecond), "initial single-cell placement");
        using var events = new ProbablyOverhaul.Events.EventBus(error => throw error);
        var runtime = new ProbablyOverhaul.Runtime.ItemRuntimeContext(events);
        storage.Mount(runtime);
        var sparse = new ShapeGrid(2, 2, new byte[] { 0, 1, 1, 1 });
        int version = storage.Version;
        Check(!storage.CanRefreshFootprint(item, sparse, 0), "refresh retains the holder's cell admission policy");
        allowSecond = true;
        Check(storage.CanRefreshFootprint(item, sparse, 0), "projected footprint fits");
        shape.Grid = sparse;
        Check(storage.TryRefreshFootprint(item) && storage.Version == version + 1 && storage.GetSlot(1).IsEmpty &&
            storage.TryGetPlacement(item, out var moved) && moved.MainIndex == 2 && moved.OriginIndex == 1 &&
            ReferenceEquals(item.Runtime, runtime), "growth moves the main cell without unmounting");
        shape.Grid = sparse.Mirrored(); shape.Rotation = 1;
        Check(storage.TryRefreshFootprint(item) && storage.GetSlot(1).Item == item && storage.GetSlot(5).IsEmpty,
            "rotated mirrored footprint rewrites the exact occupied cells");
        Check(storage.TryPutSingle(blocker, 3), "block the right edge");
        var before = storage.Version;
        shape.Grid = ShapeGrid.Rectangle(4, 1); shape.Rotation = 0;
        Check(!storage.TryRefreshFootprint(item) && storage.Version == before, "out-of-bounds rejected");
        shape.Grid = ShapeGrid.Rectangle(3, 1);
        Check(!storage.TryRefreshFootprint(item) && storage.Version == before && storage.GetSlot(3).Item == blocker &&
            storage.GetSlot(4) is ModuleOccupy, "collision preserves previous markers and other occupant");
        shape.Grid = ShapeGrid.Rectangle(1, 1);
        Check(storage.TryRefreshFootprint(item) && storage.GetSlot(2).IsEmpty && storage.GetSlot(4).IsEmpty &&
            storage.TryExport(1, out var exported) && ReferenceEquals(item, exported), "shrinking clears former occupancy");
        storage.TryExport(3, out _);
        storage.Unmount();
    }

    private static ISlotBase[] Empty(int count)
    { var result = new ISlotBase[count]; for (int i = 0; i < count; i++) result[i] = new BasicSlot(); return result; }
}
