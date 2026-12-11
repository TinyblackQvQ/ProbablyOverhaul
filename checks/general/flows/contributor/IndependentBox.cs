using System;
using System.Collections.Generic;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;

namespace Orchard;

/// <summary>A one-cell external inventory backed entirely by its own data.</summary>
public class IndependentBox : ItemComponent, IIndependentItemStorage, IItemGridStorage
{
    private sealed class Cell : ISlotBase
    {
        public IGameItem Item { get; set; }
        public bool IsEmpty => Item == null;
    }

    private sealed class ResizableBox : IndependentBox, IItemFootprintStorage
    {
        public bool CanResize(IGameItem item, ShapeGrid shape, int rotation, IGameItem vacating) =>
            IndexOf(item) >= 0 && !Locked && shape.GetWidth(rotation) == 1 && shape.GetHeight(rotation) == 1;
        public bool TryResize(IGameItem item, ShapeGrid shape, int rotation, (int X, int Y)? shrinkOffset, Action commit)
        {
            if (!CanResize(item, shape, rotation, null) || shrinkOffset.HasValue && shrinkOffset.Value != (0, 0))
                return false;
            commit();
            return true;
        }
    }

    private readonly Cell cell = new();
    public SlotGrid Grid => new(0, 1, 1);
    public int Revision { get; private set; }
    public bool Locked { get; set; }
    public bool FailRemoval { get; set; }
    public Action<IGameItem> AfterInsert { get; set; }
    public IEnumerable<IGameItem> ContainedItems { get { if (cell.Item != null) yield return cell.Item; } }
    public IEnumerable<IGameItem> PhysicalChildren => ContainedItems;
    public ISlotBase GetSlot(int index) => index == 0 ? cell : null;
    public int FindInput(IGameItem item) => !Locked && cell.IsEmpty ? 0 : -1;
    public int NextExport() => !Locked && !cell.IsEmpty ? 0 : -1;
    public int IndexOf(IGameItem item) => item != null && ReferenceEquals(cell.Item, item) ? 0 : -1;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement)
    {
        placement = IndexOf(item) == 0 ? new SlotPlacement(item, 0, 0, true) : default;
        return placement.Item != null;
    }
    public bool TryInsert(IGameItem item, int index, int? rotation, string side)
    {
        if (index != 0 || FindInput(item) < 0) return false;
        cell.Item = item;
        Revision++;
        AfterInsert?.Invoke(item);
        return true;
    }
    public IGameItem PeekExport(int index, string side) => index == 0 && !Locked ? cell.Item : null;
    public void RemoveStored(IGameItem item)
    {
        if (IndexOf(item) < 0) return;
        if (FailRemoval) throw new InvalidOperationException("Storage is temporarily busy.");
        cell.Item = null;
        Revision++;
    }
    protected override void OnDestroyed() => cell.Item?.Destroy();

    public static readonly ResourceId DefinitionId = ResourceId.Parse("orchard_barter::item/independent_box");
    public static ItemDefinition Definition(ResourceId id) => new(id, ShapeGrid.SingleCell, builder =>
    {
        var box = new IndependentBox();
        builder.Add<IItemGridStorage>(box);
    });

    public static void VerifyTransfers()
    {
        var registry = new ItemRegistry();
        var boxId = ResourceId.Parse("orchard::item/box");
        var partId = ResourceId.Parse("orchard::item/part");
        registry.Register(new ItemDefinition(partId, ShapeGrid.SingleCell));
        registry.Register(Definition(boxId));
        var resizableId = ResourceId.Parse("orchard::item/resize_box");
        registry.Register(new ItemDefinition(resizableId, ShapeGrid.SingleCell,
            builder => builder.Add<IIndependentItemStorage>(new ResizableBox())));
        var factory = new ItemFactory(registry);
        using var container = factory.Create(boxId);
        using var inner = factory.Create(boxId);
        using var part = factory.Create(partId);
        var box = (IndependentBox)container.Storage;
        IItemStorageAccess access = container.Storage;
        var native = new SlotStorage(new[] { new BasicSlot() });
        var title = new ItemPossession();
        ItemPossession.Transfer(container, title);
        bool sawCommitted = false;
        part.Components.HolderChanged += () =>
        {
            if (ReferenceEquals(part.ImmediateHolder(), box))
                sawCommitted |= box.IndexOf(part) == 0 && title.Contains(part);
        };
        Check(access.TryPutItem(part, 0) && sawCommitted && part.HolderIndex() == 0 &&
            !native.TryPutSingle(part, 0) && !inner.Storage.TryPutItem(part, 0));
        box.Locked = true;
        Check(!access.TryExportItem(0, out _) && ReferenceEquals(part.ImmediateHolder(), box));
        box.Locked = false;
        box.FailRemoval = true;
        CheckThrows(() => access.TryExportItem(0, out _));
        Check(title.Contains(part) && ReferenceEquals(part.ImmediateHolder(), box));
        box.FailRemoval = false;
        Check(access.TryExportItem(0, out var taken) && ReferenceEquals(taken, part) && !part.IsHeld() &&
            !title.Contains(part) && native.TryPutSingle(part, 0) && native.TryExport(0, out _));

        var formerTitle = new ItemPossession();
        ItemPossession.Transfer(part, formerTitle);
        box.AfterInsert = item =>
        {
            Check(!native.TryPutSingle(item, 0) && !access.TryExportItem(0, out _));
            throw new InvalidOperationException("Simulate a rejected placement after the local write.");
        };
        CheckThrows(() => access.TryPutItem(part, 0));
        Check(!part.IsHeld() && box.IndexOf(part) < 0 && formerTitle.Contains(part) && !title.Contains(part));
        box.FailRemoval = true;
        try
        {
            access.TryPutItem(part, 0);
            throw new Exception("Expected both inventory exceptions.");
        }
        catch (AggregateException errors) when (errors.InnerExceptions.Count == 2) { }
        Check(ReferenceEquals(part.ImmediateHolder(), box) && title.Contains(part) && !formerTitle.Contains(part));
        box.AfterInsert = null;
        box.FailRemoval = false;
        Check(access.TryExportItem(0, out taken) && ReferenceEquals(taken, part));
        foreach (bool grid in new[] { false, true })
        {
            bool Admit(int _) => access.TryPutItem(part, 0);
            bool accepted = grid ? native.TryPutGrid(part, new SlotGrid(0, 1, 1), 0, 0, 0, Admit) :
                native.TryPutSingle(part, 0, Admit);
            Check(!accepted && native.GetSlot(0).IsEmpty && ReferenceEquals(part.ImmediateHolder(), box));
            Check(access.TryExportItem(0, out taken) && ReferenceEquals(taken, part));
        }
        Check(access.TryPutItem(inner, 0) && !inner.Storage.TryPutItem(container, 0));
        Check(inner.Storage.TryPutItem(part, 0) && title.Contains(part));
        var runtime = new ItemRuntimeContext(new EventBus(error => throw error));
        container.Mount(runtime);
        Check(part.Runtime == runtime && inner.Runtime == runtime);
        Check(!part.CanChangeShape(part.Shape.Grid, 0) &&
            !part.TryChangeShape(part.Shape.Grid, 0, () => throw new Exception("Unexpected shape change.")));
        container.Unmount();
        Check(part.Runtime == null && inner.Runtime == null);
        part.Components.InformationChanged += () =>
        {
            if (part.Lifecycle == ItemLifecycle.Destroyed) throw new InvalidOperationException("Observer failed.");
        };
        try { part.Destroy(); throw new Exception("Expected the observer error."); }
        catch (AggregateException errors) when (errors.InnerException is InvalidOperationException) { }
        Check(inner.Storage.GetSlot(0).IsEmpty && !part.IsHeld() && !title.Contains(part));
        var innerBox = inner.Storage;
        inner.Destroy();
        Check(access.GetSlot(0).IsEmpty);
        using var resizable = factory.Create(resizableId);
        using var piece = factory.Create(partId);
        Check(!innerBox.TryPutItem(piece, 0));
        Check(resizable.Storage.TryPutItem(piece, 0));
        bool resized = false;
        Check(!piece.CanChangeShape(ShapeGrid.Rectangle(2, 1), 0) && piece.CanChangeShape(ShapeGrid.SingleCell, 0) &&
            piece.TryShrinkShape(ShapeGrid.SingleCell, () => resized = true) && resized);
        using var replacement = factory.Create(partId);
        Check(piece.TryReplaceWith(replacement) && !piece.IsHeld() && resizable.Storage.GetSlot(0).Item == replacement);
        var replaceBox = (IndependentBox)resizable.Storage;
        replaceBox.AfterInsert = item =>
        {
            if (item == piece) throw new InvalidOperationException("Replacement failed after writing.");
        };
        CheckThrows(() => replacement.TryReplaceWith(piece));
        Check(resizable.Storage.GetSlot(0).Item == replacement && !piece.IsHeld());
    }

    private static void Check(bool pass)
    {
        if (!pass) throw new Exception("Independent inventory handoff failed.");
    }
    private static void CheckThrows(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Expected the external storage to reject this operation.");
    }
}
