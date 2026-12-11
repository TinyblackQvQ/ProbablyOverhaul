using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopItemActions : Components.IHostComponentLifetime
{
    private readonly ShopSession shop;
    internal ShopItemActions(ShopSession shop) => this.shop = shop;
    void Components.IHostComponentLifetime.OnRemoved() => CancelPicking();

    internal static IItemSocket FindSocket(IGameItem host, IGameItem incoming, bool skipPinned = false, ItemPossession retainedBy = null)
    {
        bool Available(IItemSocket slot) => incoming == null ? slot.Installed is { } part && (retainedBy == null || retainedBy.Contains(part)) &&
            !(skipPinned && InventoryOrganization.IsPinned(part)) : slot.CanInstall(incoming);
        if (host.TryGet<IItemSocket>(out var single) && Available(single)) return single;
        if (host.TryGet<IItemSockets>(out var group))
            foreach (var slot in group.Sockets) if (Available(slot)) return slot;
        return null;
    }

    public bool TryDropOn(ShopArea source, int fromX, int fromY, ShopArea destination, int toX, int toY, int? intoSlot = null) =>
        DropOn(source, fromX, fromY, destination, toX, toY, intoSlot) == ItemDropResult.Accept;

    /// <summary>Reject ends the gesture. Pass lets the caller attempt ordinary grid placement.</summary>
    public ItemDropResult DropOn(ShopArea source, int fromX, int fromY, ShopArea destination, int toX, int toY, int? intoSlot = null)
    {
        shop.RequireAccess();
        if (!shop.CanAccess(source) || !shop.CanAccess(destination)) return ItemDropResult.Reject;
        var from = shop.GetGrid(source);
        var to = shop.GetGrid(destination);
        var item = from.GetItem(fromX, fromY);
        var target = to.GetItem(toX, toY);
        if (item == null || target == null || ReferenceEquals(item, target)) return ItemDropResult.Pass;
        return DropOn(new ShopWindowTarget(source, item), new ShopWindowTarget(destination, target), intoSlot,
            fromY * from.Width + fromX, toY * to.Width + toX);
    }

    private static IItemTargetTool TargetTool(IGameItem item, out IEquippable equippable)
    {
        item.TryGet(out equippable);
        if (equippable != null) return equippable;
        if (item.TryGet<IItemTargetTool>(out var tool))
        {
            equippable = tool as IEquippable;
            return tool;
        }
        return null;
    }

    private bool ToolAvailable(ShopWindowTarget source) =>
        source != null && CanInteractWith(source) && source.CanTake() &&
        (!source.Item.TryGet<IItemToolAvailability>(out var availability) || availability.CanSelect);

    public bool CanSelectTool(ShopWindowTarget source) => ToolAvailable(source) &&
        (TargetTool(source.Item, out _) != null || source.Item.TryGet<IItemInspectionTool>(out _));

    public ShopWindowTarget ResolveTarget(IGameItem item)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return null;
        var holder = item.ImmediateHolder();
        if (holder is ShopGrid grid)
        {
            if (shop.Get<ShopTravel>().IsOutside && ReferenceEquals(grid, shop.Get<ShopTravel>().OutingGround))
                return new ShopWindowTarget(OutingPocket.Ground, item);
            if (ReferenceEquals(grid.Session, shop) && ReferenceEquals(grid, shop.GetGrid(grid.Area)))
                return new ShopWindowTarget(grid.Area, item);
            return null;
        }
        if (ReferenceEquals(holder, shop.Player.Get<PlayerCarryInventory>()))
        {
            foreach (var pocket in ShopTravel.EquippedPockets)
                if (ReferenceEquals(shop.Player.Get<PlayerCarryInventory>()[ShopTravel.Hand(pocket)], item)) return new ShopWindowTarget(pocket, item);
            return null;
        }
        if (holder is not IItemOwnedComponent { Owner: { } parent }) return null;
        var storage = holder as IItemStorageAccess ?? parent.Storage;
        if (storage == null) return null;
        int slot = item.HolderIndex();
        if (slot < 0 && storage is IItemMachine machine)
        {
            for (int i = 0; i < machine.SlotCount; i++)
                if (ReferenceEquals(machine.GetSlot(i)?.Item, item)) { slot = i; break; }
        }
        else if (slot < 0 && storage is ISocketStorage && ReferenceEquals(storage.GetSlot(0)?.Item, item))
            slot = 0;
        if (slot < 0 || ResolveTarget(parent) is not { } parentTarget) return null;
        return new ShopWindowTarget(parentTarget, storage, slot, item);
    }

    private ShopWindowTarget HeldToolPosition(IGameItem item)
    {
        if (item == null || !shop.Player.HeldItems.Contains(item)) return null;
        var holder = item.ImmediateHolder();
        if (holder is ShopGrid grid)
            return grid == shop.GetGrid(grid.Area) ? new ShopWindowTarget(grid.Area,item) : null;
        if (holder == shop.Player.Get<PlayerCarryInventory>())
        {
            foreach (var pocket in ShopTravel.EquippedPockets)
                if (ReferenceEquals(shop.Player.Get<PlayerCarryInventory>()[ShopTravel.Hand(pocket)],item)) return new ShopWindowTarget(pocket,item);
            return null;
        }
        if (holder is not IItemOwnedComponent { Owner: { } parent } || HeldToolPosition(parent) is not { } path) return null;
        var storage = holder as IItemStorageAccess ?? parent.Storage;
        int slot = item.HolderIndex();
        return slot < 0 || storage == null ? null : new ShopWindowTarget(path,storage,slot,item);
    }

    internal bool UseHeldWriter<T>(IReadOnlyList<IGameItem> tools,ShopWindowTarget target,bool execute) where T : class,IItemTargetTool
    {
        shop.RequireAccess();
        if (!CanInteractWith(target) || !CanUseHeldItem(target.Item)) return false;
        foreach (var held in tools)
        {
            if (!held.TryGet<T>(out var writer) || HeldToolPosition(held) is not { } source ||
                !UseSelectedTool(source,target,false,writer)) continue;
            return !execute || UseSelectedTool(source,target,true,writer) && CanInteractWith(target) && CanUseHeldItem(target.Item);
        }
        return false;
    }

    public bool CanUseOn(IGameItem source, IGameItem target) =>
        ResolveTarget(source) is { } s && ResolveTarget(target) is { } t && CanUseOn(s, t);

    public bool TryUseOn(IGameItem source, IGameItem target) =>
        ResolveTarget(source) is { } s && ResolveTarget(target) is { } t && TryUseOn(s, t);

    public bool CanUseOn(ShopWindowTarget source, ShopWindowTarget target) => UseSelectedTool(source, target, false, out _);

    public bool TryUseOn(ShopWindowTarget source, ShopWindowTarget target) => TryUseOn(source, target, out _);

    public bool TryUseOn(ShopWindowTarget source, ShopWindowTarget target, out bool opensWindow)
    {
        shop.RequireAccess();
        return UseSelectedTool(source, target, true, out opensWindow);
    }

    internal bool PreviewTool(ShopWindowTarget source, ToolTarget target, out EquippablePreview preview, ShopWindowTarget itemTarget = null)
    {
        preview = default;
        if (!ToolAvailable(source)) return false;
        var item = source.Item;
        var tool = TargetTool(item, out var equippable);
        if (target.Kind != ToolTargetKind.Item)
        {
            if (equippable == null) return false;
            preview = equippable.PreviewTarget(target);
            return preview.Allowed;
        }

        if (itemTarget != null && (!CanInteractWith(itemTarget, readOnly: true) ||
            itemTarget.Includes(item) || source.Includes(itemTarget.Item))) return false;

        var targetItem = itemTarget?.Item ?? target.Item;
        if (targetItem == null || ReferenceEquals(item, targetItem)) return false;

        bool customer = itemTarget != null
            ? VisitTradeStock.Contains(shop.CurrentVisit, itemTarget.Item) || VisitTradeStock.Contains(shop.CurrentVisit, itemTarget.Root)
            : VisitTradeStock.Contains(shop.CurrentVisit, targetItem);
        bool commissioned = customer && itemTarget != null &&
            ReferenceEquals(itemTarget.Item, itemTarget.Root) && TryCommissionWork(itemTarget.Item, item, out _);
        bool readOnly = target.IsReadOnly || customer && !commissioned;
        bool hasTool = tool != null;
        item.TryGet<IItemInspectionTool>(out var inspector);

        if (readOnly || !hasTool)
        {
            bool canInspect = inspector != null && inspector.CanInspect(targetItem);
            if (equippable != null)
            {
                preview = equippable.PreviewTarget(ToolTarget.ForItem(targetItem, readOnly: true));
                if (!canInspect) preview = EquippablePreview.Deny(preview.Tooltip);
            }
            else preview = new EquippablePreview(canInspect);
            return preview.Allowed;
        }

        if (equippable != null)
        {
            preview = equippable.PreviewTarget(ToolTarget.ForItem(targetItem, readOnly: false));
            return preview.Allowed;
        }

        bool allowed = tool.CanUseOn(targetItem);
        preview = new EquippablePreview(allowed);
        return allowed;
    }

    internal bool TryUseTool(ShopWindowTarget source, ToolTarget target, out bool opensWindow, ShopWindowTarget itemTarget = null)
    {
        shop.RequireAccess();
        opensWindow = false;
        if (target.Kind == ToolTargetKind.Item)
            return itemTarget != null && UseSelectedTool(source, itemTarget, true, out opensWindow);

        if (!ToolAvailable(source) || TargetTool(source.Item, out var equippable) == null || equippable == null)
            return false;

        var preview = equippable.PreviewTarget(target);
        if (!preview.Allowed) return false;
        bool applied = RunToolAction(source, () => equippable.TryUseOnTarget(target));
        opensWindow = applied && preview.OpensWindow;
        return applied;
    }

    internal sealed class ToolPreviewCache
    {
        private IGameItem source;
        private int sourceVersion, targetVersion, policyVersion;
        private ToolTarget target;
        private ItemPossession targetOwner;
        private bool dirty = true;

        internal int Revision { get; private set; }
        internal EquippablePreview Current { get; private set; }

        internal void Invalidate()
        {
            if (dirty && source == null) return;
            dirty = true;
            source = null;
        }

        internal EquippablePreview Read(ShopSession shop, ShopWindowTarget sourceTarget, ToolTarget target, ShopWindowTarget itemTarget = null)
        {
            var srcItem = sourceTarget?.Item;
            if (srcItem?.Lifecycle != ItemLifecycle.Alive || !shop.Get<ShopItemActions>().ToolAvailable(sourceTarget))
            {
                if (source != null || !dirty) { source = null; Current = default; dirty = true; Revision++; }
                return default;
            }
            int srcVer = srcItem.Components.InformationVersion;
            var tgtItem = target.Kind == ToolTargetKind.Item ? (itemTarget?.Item ?? target.Item) : null;
            int tgtVer = tgtItem?.Lifecycle == ItemLifecycle.Alive ? tgtItem.Components.InformationVersion : 0;
            var tgtOwner = tgtItem?.Lifecycle == ItemLifecycle.Alive ? tgtItem.Components.Possession : null;
            int policyVer = shop.PlacementPolicyVersion;
            if (!dirty && ReferenceEquals(source, srcItem) && sourceVersion == srcVer &&
                this.target.Equals(target) && targetVersion == tgtVer &&
                ReferenceEquals(targetOwner, tgtOwner) && policyVersion == policyVer)
                return Current;

            source = srcItem;
            sourceVersion = srcVer;
            this.target = target;
            targetVersion = tgtVer;
            targetOwner = tgtOwner;
            policyVersion = policyVer;
            dirty = false;
            shop.Get<ShopItemActions>().PreviewTool(sourceTarget, target, out var result, itemTarget);
            Current = result;
            Revision++;
            return result;
        }
    }

    internal EquippablePreview ReadToolPreview(ToolPreviewCache cache, ShopWindowTarget source, ToolTarget target, ShopWindowTarget itemTarget = null) =>
        (cache ?? throw new ArgumentNullException(nameof(cache))).Read(shop, source, target, itemTarget);

    internal ItemInputResult DispatchItemInput(ShopWindowTarget target, ItemInputEvent input)
    {
        if (target?.Item?.Lifecycle != ItemLifecycle.Alive || !CanInteractWith(target, readOnly: true))
            return ItemInputResult.Pass;
        return ItemInteractions.DispatchInput(target.Item, input);
    }

    internal ItemInteractionResult DispatchItemInteraction(ShopWindowTarget target, ItemInteractionEvent interaction)
    {
        if (target?.Item?.Lifecycle != ItemLifecycle.Alive || !CanInteractWith(target, readOnly: true))
            return ItemInteractionResult.Pass;
        return ItemInteractions.DispatchInteraction(target.Item, interaction);
    }

    private bool UseSelectedTool(ShopWindowTarget source, ShopWindowTarget target, bool execute, IItemTargetTool selectedTool = null) =>
        UseSelectedTool(source, target, execute, out _, selectedTool);

    private bool UseSelectedTool(ShopWindowTarget source, ShopWindowTarget target, bool execute, out bool opensWindow, IItemTargetTool selectedTool = null)
    {
        opensWindow = false;
        if (!ToolAvailable(source) || target == null || !CanInteractWith(target, readOnly: true) ||
            target.Includes(source.Item) || source.Includes(target.Item)) return false;
        var item = source.Item;
        ICounterCommission commission = null;
        bool customer = VisitTradeStock.Contains(shop.CurrentVisit, target.Item) || VisitTradeStock.Contains(shop.CurrentVisit, target.Root);
        if (customer && ReferenceEquals(target.Item, target.Root) && TryCommissionWork(target.Item, item, out var approved))
            commission = approved;
        var tool = selectedTool ?? TargetTool(item, out _);
        var equippable = tool as IEquippable;
        bool hasTool = tool != null;
        bool inspect = customer && commission == null || !hasTool;
        item.TryGet<IItemInspectionTool>(out var inspector);
        bool readOnlyTarget = customer && commission == null;
        EquippablePreview equipPreview = default;
        if (equippable != null) equipPreview = equippable.PreviewTarget(ToolTarget.ForItem(target.Item, readOnly: readOnlyTarget));
        bool allowed = inspect
            ? inspector != null && inspector.CanInspect(target.Item) && (equippable == null || equipPreview.Allowed)
            : equippable != null ? equipPreview.Allowed : tool.CanUseOn(target.Item);
        if (!allowed)
        {
            if (execute && !inspect && equippable != null && !equipPreview.Tooltip.IsEmpty)
                AnnouncePreviewReason(equipPreview.Tooltip);
            return false;
        }
        opensWindow = equippable != null && equipPreview.OpensWindow;
        if (!execute) return true;
        var complete = commission?.PrepareWork(target.Item, item);
        return RunToolAction(source, () => inspect
            ? inspector.TryInspect(target.Item)
            : equippable != null ? equippable.TryUseOnTarget(ToolTarget.ForItem(target.Item, readOnly: false)) : tool.TryUseOn(target.Item), complete);
    }

    private void AnnouncePreviewReason(ItemInfo tooltip)
    {
        var capture = new PreviewReasonWriter();
        tooltip.Write(ItemInfoView.Summary, capture);
        if (!string.IsNullOrEmpty(capture.FirstLine))
            shop.Announce(capture.FirstLine, warning: true);
    }

    private sealed class PreviewReasonWriter : IItemInfoWriter
    {
        public string FirstLine { get; private set; }
        public void Add(ItemInfoEntry entry)
        {
            if (string.IsNullOrEmpty(FirstLine) && !string.IsNullOrEmpty(entry.Text))
                FirstLine = entry.Text;
        }
    }

    private bool RunToolAction(ShopWindowTarget source, Func<bool> apply, Action complete = null)
    {
        using var transfer = ItemPossession.BeginTransfer();
        var wasChanging = shop.ChangingInventory;
        shop.ChangingInventory = true;
        try
        {
            var runtime = source.Item.Runtime;
            var cue = source.Item.TryGet<IItemInteractionSounds>(out var sound) ? sound.Target : null;
            bool applied = apply();
            if (applied)
            {
                if (cue is { } clip) runtime?.Events.Publish(new ItemSound(clip));
                complete?.Invoke();
                source.RootGrid(shop)?.RetryPending();
            }
            return applied;
        }
        finally { shop.ChangingInventory = wasChanging; }
    }

    internal ItemDropResult DropOn(ShopWindowTarget source, ShopWindowTarget target, int? intoSlot = null, int fromCell = -1, int toCell = -1)
    {
        shop.RequireAccess();
        using var transfer = ItemPossession.BeginTransfer();
        if (!CanInteractWith(source) || !source.CanTake() || !CanInteractWith(target, readOnly: true) ||
            target.Includes(source.Item) || source.Includes(target.Item)) return ItemDropResult.Reject;
        var item = source.Item;
        shop.ChangingInventory = true;
        try
        {
            if (VisitTradeStock.Contains(shop.CurrentVisit, target.Root) || VisitTradeStock.Contains(shop.CurrentVisit, target.Item))
            {
                if (ReferenceEquals(target.Root, target.Item) && TryCommissionWork(target.Item, item, out var commission))
                {
                    var completed = commission.PrepareWork(target.Item, item);
                    var applied = UseOrPlace(source, target, intoSlot, fromCell, toCell);
                    if (applied == ItemDropResult.Accept) { completed?.Invoke(); source.RootGrid(shop)?.RetryPending(); }
                    return applied;
                }
                return !intoSlot.HasValue && item.TryGet<IItemInspectionTool>(out var inspector) && inspector.TryInspect(target.Item)
                    ? ItemDropResult.Accept : ItemDropResult.Reject;
            }

            var result = UseOrPlace(source, target, intoSlot, fromCell, toCell);
            if (result == ItemDropResult.Accept) source.RootGrid(shop)?.RetryPending();
            return result;
        }
        finally { shop.ChangingInventory = false; }
    }

    private ItemDropResult UseOrPlace(ShopWindowTarget source, ShopWindowTarget target, int? intoSlot, int fromCell, int toCell)
    {
        var item = source.Item;
        IItemSocket socket = null;
        if (!intoSlot.HasValue)
        {
            var runtime = item.Runtime;
            var cue = item.TryGet<IItemInteractionSounds>(out var sounds) ? sounds.Target : null;
            var result = ItemDropTarget.Offer(target.Item, item, ItemDropPhase.Use, out var ordinary);
            if (result != ItemDropResult.Pass)
            {
                if (result == ItemDropResult.Accept && cue is { } clip) runtime?.Events.Publish(new ItemSound(clip));
                return result;
            }
            socket = FindSocket(target.Item, item);
            if (socket == null && (ItemDropTarget.SourceAction(item, target.Item, ItemDropPhase.Use) ||
                ordinary?.Invoke(item, ItemDropPhase.Use) == ItemDropResult.Accept))
            {
                if (cue is { } clip) runtime?.Events.Publish(new ItemSound(clip));
                return ItemDropResult.Accept;
            }
        }

        if (!source.IsPresent(shop) || !target.IsPresent(shop)) return ItemDropResult.Reject;
        var storage = target.Item.Storage;
        int index = -1;
        if (socket == null)
        {
            if (storage == null) return ItemDropResult.Pass;
            index = intoSlot ?? storage.FindInput(item);
            if (index < 0) return ItemDropResult.Pass;
        }
        if (!source.Locate(shop, out var origin, out var placement)) return ItemDropResult.Reject;
        if (!source.Pocket.HasValue && !target.Pocket.HasValue)
        {
            var from = shop.GetGrid(source.Area);
            var to = shop.GetGrid(target.Area);
            if (fromCell < 0) fromCell = from.Position(source.Root).MainIndex;
            if (toCell < 0) toCell = to.Position(target.Root).MainIndex;
            if (!shop.AllowsMove(item, source.Area, fromCell % from.Width, fromCell / from.Width,
                target.Area, toCell % to.Width, toCell / to.Width)) return ItemDropResult.Reject;
        }

        if (socket == null) return PutDrop(origin, placement, new InventorySurface(shop, target, storage, index), index)
            ? ItemDropResult.Accept : ItemDropResult.Reject;
        try { return origin.Remove(placement) && socket.TryInstall(item) ? ItemDropResult.Accept : ItemDropResult.Reject; }
        finally
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !ReferenceEquals(socket.Installed, item) && !origin.Locate(item, out _))
                ShopSession.RestoreAt(origin, placement);
        }
    }

    private bool PutDrop(InventorySurface from, SlotPlacement placement, InventorySurface to, int index)
    {
        var item = placement.Item;
        if (to.Storage is IItemPutReceiver receiver)
        {
            var preview = receiver.PreviewPut(new SlotPutRequest(item, index));
            if (!preview.Accepted) return false;
            if (preview.ReturnedItem != null)
            {
                var shape = item.Shape;
                bool flipped = shape.Flip?.Flipped == true;
                return shop.Exchange(from, to, new ShopSession.InventoryMove { From = placement, To = index,
                    Rotation = shape.Rotation, OldRotation = shape.Rotation, Flipped = flipped, OldFlipped = flipped });
            }
        }
        else if (to.Storage is IItemSlotAdmission admission && !admission.CanPutItem(item, index))
            return false;
        bool placed = false;
        try
        {
            if (!from.Remove(placement)) return false;
            return placed = to.Put(item, index);
        }
        finally
        {
            if (!placed && item.Lifecycle == ItemLifecycle.Alive && !to.Locate(item, out _) && !from.Locate(item, out _))
                ShopSession.RestoreAt(from, placement);
        }
    }

    internal bool TryCommissionWork(IGameItem item, IGameItem supply, out ICounterCommission order)
    {
        order = null;
        return shop.CurrentVisit?.TryGet(out order) == true && order.Pending && order.AllowsWork(item, supply);
    }

    internal static bool MayDropOn(IGameItem item, IGameItem target)
    {
        var result = ItemDropTarget.Offer(target, item, ItemDropPhase.Preview, out var ordinaryAction);
        if (result != ItemDropResult.Pass) return result == ItemDropResult.Accept;
        return FindSocket(target, item) != null ||
            ItemDropTarget.SourceAction(item, target, ItemDropPhase.Preview) ||
            ordinaryAction?.Invoke(item, ItemDropPhase.Preview) == ItemDropResult.Accept ||
            target.Storage?.FindInput(item) >= 0;
    }

    /// <summary>Return installed equipment to the first fitting free cell in the holder's shop grid.</summary>
    public bool TryEject(ShopArea area, int hostX, int hostY)
        => TryEject(area, hostX, hostY, null, area, null);

    private static int NextUnpinned(IItemStorageAccess storage)
    {
        if (storage == null) return -1;
        int first = storage.NextExport();
        if (first < 0 || !InventoryOrganization.IsPinned(storage.GetSlot(first)?.Item)) return first;
        if (storage is IItemMachine machine)
            for (int i=0;i<machine.SlotCount;i++)
                if (machine.GetSlot(i)?.Item is {} candidate && !InventoryOrganization.IsPinned(candidate) &&
                    (storage is not IItemExportPolicy rules || rules.CanExportItem(candidate))) return i;
        if (storage is IRearrangeableGrid grid)
            foreach (var item in grid.ContainedItems)
                if (!InventoryOrganization.IsPinned(item) && grid.TryGetPlacement(item,out var p)) return p.MainIndex;
        return -1;
    }
    public bool HasExport(ShopWindowTarget target) => CanOpenWindow(target) &&
        (FindSocket(target.Item, null, true)?.Installed != null || NextUnpinned(target.Item.Storage) >= 0);

    public bool TryUnload(ShopWindowTarget target)
    {
        shop.RequireAccess();
        if (target == null || !HasExport(target)) return false;
        Unload(target);
        return true;
    }

    internal void Unload(ShopWindowTarget target)
    {
        if (!HasExport(target)) return;
        if (target.Pocket.HasValue)
        {
            var gridAtHand = shop.Get<ShopTravel>().IsOutside ? shop.Get<ShopTravel>().OutingGround : shop.HomeGrid(ShopArea.Counter);
            if (gridAtHand == null) return;
            var storage = target.Item.Storage;
            using var transfer = ItemPossession.BeginTransfer();
            while (true)
            {
                var socket = FindSocket(target.Item,null,skipPinned:true);
                int slot = NextUnpinned(storage);
                var child = socket?.Installed ?? (slot < 0 ? null : storage.GetSlot(slot)?.Item);
                if (child == null || shop.Get<ShopTravel>().IsOutside && !shop.Get<ShopTravel>().MayLeaveOnGround(child) || gridAtHand.FindInput(child) < 0) break;
                bool socketed = ReferenceEquals(socket?.Installed,child);
                if (!(socketed ? socket.TryRemove(out child) : storage.TryExportItem(slot,out child))) break;
                try { if (!gridAtHand.PlaceInFirstSpace(child)) break; }
                finally { if (!child.IsHeld() && child.Lifecycle == ItemLifecycle.Alive && !(socketed ? socket.TryInstall(child) : storage.TryPutItem(child,slot))) gridAtHand.KeepForNextSpace(child); }
            }
            return;
        }
        var grid = shop.GetGrid(target.Area);
        int pos = grid.Position(target.Root).MainIndex;
        // Every successful ejection takes at least one free cell in the destination.
        int limit = grid.Width * grid.Height;
        for (int i = 0; i < limit && TryEject(target.Area, pos % grid.Width, pos / grid.Width, null, target.Area, null, target, skipPinned:true); i++) { }
    }

    internal bool TryEject(ShopArea area, int hostX, int hostY, int? fromSlot, ShopArea destination, int? toCell, ShopWindowTarget window = null, ShopFormation formation = default, bool skipPinned = false)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        shop.RequireAccess();
        if (!shop.CanAccess(area) || !shop.CanAccess(destination)) return false;
        var root = shop.GetGrid(area).GetItem(hostX, hostY);
        if (window != null && (window.Area != area || !ReferenceEquals(root, window.Root) || !CanOpenWindow(window))) return false;
        var host = window?.Item ?? root;
        var grid = shop.GetGrid(destination);
        if (host == null || VisitTradeStock.Contains(shop.CurrentVisit, host) && !TryCommissionWork(host, null, out _) || host.Storage is ILockableStorage { IsLocked: true }) return false;
        var retainedBy = VisitTradeStock.Contains(shop.CurrentVisit, host) ? shop.Player.HeldItems : null;
        var socket = fromSlot.HasValue ? null : FindSocket(host, null, skipPinned, retainedBy);
        var machine = host.Storage;
        int slot = fromSlot ?? (socket?.Installed == null ? (skipPinned ? NextUnpinned(machine) : machine?.NextExport() ?? -1) : -1);
        var item = slot < 0 ? socket?.Installed : machine?.GetSlot(slot)?.Item;
        if (item == null || retainedBy != null && !retainedBy.Contains(item) || !shop.Accepts(item, destination)) return false;
        var shape = item.Shape;
        if (formation.Flip && shape.Flip == null) return false;
        var projected = formation.Project(shape, 0, 0);
        int originalRotation = shape.Rotation;
        bool wasFlipped = shape.Flip?.Flipped == true;
        shop.ChangingInventory = true;
        try
        {
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    if (toCell.HasValue && y * grid.Width + x != toCell.Value) continue;
                    if (!grid.Fits(projected.Grid, projected.Rotation, x, y) || !shop.AllowsMove(item, area, hostX, hostY, destination, x, y)) continue;
                    IGameItem removed;
                    if (!(slot < 0 ? socket.TryRemove(out removed) : machine.TryExportItem(slot, out removed))) return false;
                    try
                    {
                        shape.Rotation = projected.Rotation;
                        if (shape.Flip is { } mirrored) mirrored.Flipped = projected.Flipped;
                        return grid.Place(removed, x, y);
                    }
                    finally
                    {
                        if (!grid.Contains(removed) && removed.Lifecycle == ItemLifecycle.Alive)
                        {
                            shape.Rotation = originalRotation;
                            if (shape.Flip is { } mirrored) mirrored.Flipped = wasFlipped;
                            if (slot >= 0)
                            {
                                try { machine.TryPutItem(removed, slot); }
                                finally
                                {
                                    if (!ReferenceEquals(machine.GetSlot(slot)?.Item, removed)) grid.KeepPending(removed, x, y);
                                    else if (retainedBy != null) ItemPossession.Transfer(removed, retainedBy);
                                }
                            }
                            else
                            {
                                try { socket.TryInstall(removed); }
                                finally
                                {
                                    if (!ReferenceEquals(socket.Installed, removed)) grid.KeepPending(removed, x, y);
                                    else if (retainedBy != null) ItemPossession.Transfer(removed,retainedBy);
                                }
                            }
                        }
                    }
                }
            return false;
        }
        finally { shop.ChangingInventory = false; }
    }

    public bool CanUseHeldItem(IGameItem item) => CanUseHeldItem(item, null);

    internal bool CanUseHeldItem(IGameItem item, ShopGrid expectedGrid)
    {
        if (item == null || shop.Get<RunOutcome>().Ending != null || !shop.Player.HeldItems.Contains(item)) return false;
        for (var child = item; child != null;)
        {
            var holder = child.ImmediateHolder();
            if (holder is IItemExportPolicy policy && !policy.CanExportItem(child)) return false;
            if (holder is ShopGrid grid)
                return (expectedGrid == null || expectedGrid == grid) && grid.Session == shop &&
                    shop.CanAccess(grid.Area) && shop.GetGrid(grid.Area) == grid && grid.Contains(child);
            if (holder == shop.Player.Get<PlayerCarryInventory>()) return shop.Get<ShopTravel>().IsOutside && expectedGrid == null;
            child = (holder as IItemOwnedComponent)?.Owner;
        }
        return false;
    }

    public bool TryActivate(ShopArea area, int x, int y)
    {
        shop.RequireAccess();
        var item = shop.CanAccess(area) ? shop.GetGrid(area).GetItem(x, y) : null;
        return item != null && TryActivate(new ShopWindowTarget(area,item));
    }
    public bool TryActivate(ShopWindowTarget target)
    {
        shop.RequireAccess();
        if (target == null || !CanInteractWith(target)) return false;
        var item = target.Item;
        shop.ChangingInventory = true;
        try
        {
            var runtime = item.Runtime;
            var cue = item.TryGet<IItemInteractionSounds>(out var sound) ? sound.Activate : null;
            bool applied = item.TryGet<IPlayerItemUse>(out var use) ? use.TryUse(shop.Player) :
                item.TryGet<IManualMachineAction>(out var action) && action.Activate();
            if (applied && cue is { } clip) runtime?.Events.Publish(new ItemSound(clip));
            return applied;
        }
        finally { shop.ChangingInventory = false; }
    }

    public bool TryExecutePanelCommand(ShopWindowTarget window, IItemCommands commands, int index)
    {
        shop.RequireAccess();
        if (window == null || commands == null || !CanOpenWindow(window) || index < 0 || index >= commands.Count || !commands.CanExecute(index)) return false;
        shop.ChangingInventory = true;
        try { return ExecuteInGrid(commands, index, window); }
        finally { shop.ChangingInventory = false; }
    }

    private bool ExecuteInGrid(IItemCommands commands, int index, ShopWindowTarget window) =>
        commands is IShopItemCommands contextual ? contextual.Execute(index, new ShopItemCommandContext(shop, window)) : commands.Execute(index);

    public bool TryExecuteCommand(ShopArea area, int x, int y, int index)
    {
        shop.RequireAccess();
        var item = shop.CanAccess(area) ? shop.GetGrid(area).GetItem(x, y) : null;
        if (item == null || VisitTradeStock.Contains(shop.CurrentVisit, item) || index < 0) return false;
        item.TryGet<IItemCommands>(out var commands);
        int count = commands?.Count ?? 0;
        shop.ChangingInventory = true;
        try
        {
            if (index < count) return commands.CanExecute(index) && ExecuteInGrid(commands, index, new ShopWindowTarget(area, item));
            return index == count && item.TryGet<IPlayerItemUse>(out var use) && use.TryUse(shop.Player);
        }
        finally { shop.ChangingInventory = false; }
    }

    public bool CanOpenWindow(ShopWindowTarget window, bool readOnly = false) =>
        CanInteractWith(window, readOnly) && window.Item.Storage is not ILockableStorage { IsLocked: true };

    public bool CanInteractWith(ShopWindowTarget window, bool readOnly = false) =>
        window != null &&
        (window.IsBoundHome ? shop.Get<RunOutcome>().Ending == null && window.HasOwnedPath(shop) : window.Pocket.HasValue ? shop.Get<RunOutcome>().Ending == null : shop.CanAccess(window.Area)) && window.IsPresent(shop) &&
        (readOnly || !VisitTradeStock.Contains(shop.CurrentVisit, window.Root) && !VisitTradeStock.Contains(shop.CurrentVisit, window.Item));
}
