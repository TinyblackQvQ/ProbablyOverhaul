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

public enum ShopArea { Storage, Counter, FrontCounter, DisplayCase, HiddenStash, Trash, Dossier, CassetteStorage, CassetteDeck, Facilities }

/// <summary>Read-only information for a placement rule, after checking footprint and occupied cells.</summary>
public readonly struct ShopPlacementRequest
{
    public ItemDefinition Item { get; }
    public int InstanceId { get; }
    public ShopArea Source { get; }
    public ShopArea Destination { get; }
    public int SourceX { get; }
    public int SourceY { get; }
    public int X { get; }
    public int Y { get; }

    internal ShopPlacementRequest(IGameItem item, ShopArea source, int sourceX, int sourceY, ShopArea destination, int x, int y)
    {
        Item = item.Definition;
        InstanceId = item.InstanceId;
        Source = source;
        SourceX = sourceX;
        SourceY = sourceY;
        Destination = destination;
        X = x;
        Y = y;
    }
}

/// <summary>Coordinates player storage and the holders belonging to the shop.</summary>
public partial class ShopSession : StatefulComponentHost, IFixedUpdatable
{
    internal ItemTemperatureScope Temperatures { get; }
    public IEnvironmentTemperature EnvironmentTemperature
    {
        get => Temperatures.Environment;
        set
        {
            RequireAccess();
            Temperatures.Environment = value ?? throw new ArgumentNullException(nameof(value));
        }
    }
    internal I18n.I18n Texts => Catalog.Texts;
    private readonly IItemFactory factory;
    public IItemFactory ItemFactory => factory;
    private readonly ItemCategoryDefinition dossierItems;
    private readonly (string Key, ShopGrid Grid)[] grids;
    private readonly List<Func<ShopPlacementRequest, bool>> placementRules = new List<Func<ShopPlacementRequest, bool>>();
    private ItemRuntimeContext runtime;
    public ItemRuntimeContext Runtime => runtime;
    private bool changing, changingShutter, disposed;
    public ShopDialogueHistory DialogueHistory { get; } = new();
    public ShopGrid Storage => GetGrid(ShopArea.Storage);
    public ShopGrid Counter => GetGrid(ShopArea.Counter);
    public ShopGrid FrontCounter => GetGrid(ShopArea.FrontCounter);
    public bool IsShutterOpen { get; private set; }
    public bool ClosedForDay { get; private set; }
    public bool CanCloseShutter => !EndingPending && IsShutterOpen && Catalog.VisitInteractive.Value(this) && Conversation.AllowsDismiss && (!HasDayCycle || Catalog.CanSettleDay.Value(this) &&
        CurrentCustomer?.RequiresVisitBeforeClosing != true && !waiting.Any(v => Catalog.TryGetCustomer(v.Customer, out var c) && c.RequiresVisitBeforeClosing));
    public bool IsPosterRaised { get; private set; }

    public ShopSession(Player player, IItemFactory factory, int storageWidth = 24, int storageHeight = 10,
        int counterWidth = 18, int counterHeight = 4, ItemCategoryDefinition dossierItems = null)
        : this(player, factory, (player ?? throw new ArgumentNullException(nameof(player))).Get<ShopCatalog>(), storageWidth, storageHeight, counterWidth, counterHeight, dossierItems) { }

    public ShopSession(Player player, IItemFactory factory, ShopCatalog catalog, int storageWidth = 24, int storageHeight = 10,
        int counterWidth = 18, int counterHeight = 4, ItemCategoryDefinition dossierItems = null)
        : this(player, factory, catalog, storageWidth, storageHeight, counterWidth, counterHeight, dossierItems, null) { }

    private ShopSession(Player player, IItemFactory factory, ShopCatalog catalog, int storageWidth, int storageHeight,
        int counterWidth, int counterHeight, ItemCategoryDefinition dossierItems, Action<Exception> reportListenerError,
        GameRun run = null, IRunContent content = null, ResourceId scene = default)
    {
        this.run = run;
        this.scene = scene;
        stories = content?.Stories;
        SceneRegistry = content?.Scenes;
        Conversation.Completed += ResumeTradeDialogue;
        shopEvents = new EventBus(reportListenerError ?? (error => throw error));
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        Player = player ?? throw new ArgumentNullException(nameof(player));
        Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        Temperatures = new ItemTemperatureScope(new AmbientTemperature(26), catalog.SimulationRate);
        if (!catalog.IsReady) throw new InvalidOperationException("Publish the shop catalog before creating a session.");
        this.dossierItems = dossierItems;
        grids = new[]
        {
            ("storage", player.GetOrCreateInventory(storageWidth, storageHeight, factory)),
            ("counter", new ShopGrid(counterWidth, counterHeight)),
            ("frontCounter", new ShopGrid(counterWidth, counterHeight)),
            ("displayCase", new ShopGrid(7, 5)),
            ("hiddenStash", new ShopGrid(2, 2)),
            ("trash", new ShopGrid(10, 10)),
            ("dossier", new ShopGrid(10, 10)),
            ("cassetteStorage", new ShopGrid(6, 6)),
            ("cassetteDeck", new ShopGrid(6, 6)),
            ("facilities", new ShopGrid(2, 1))
        };
        if (Storage.Session != null) throw new InvalidOperationException("The player already has an attached shop. Use the existing session to browse it.");
        if (reportListenerError != null) Player.HeldItems.ReportListenerError = reportListenerError;
        for (int i = 0; i < grids.Length; i++)
        {
            grids[i].Grid.Session = this;
            grids[i].Grid.Area = (ShopArea)i;
        }
        foreach (var entry in grids) entry.Grid.SetTemperatureScope(Temperatures);
        Player.Carry.RefreshTemperatures();
        if (Player.Get<PlayerOuting>().Ground is { } ground) { ground.SetTemperatureScope(Temperatures); ground.GroundAdmission = MayLeaveOnGround; }
        RefreshCustomerChoices();
        if (Player.Carry.HasPendingReturns)
        {
            WatchCarrySpace(true);
            carrySpaceChanged = true; // A restored player is attaching to a new set of shop grids.
        }
        try
        {
            Catalog.Assemble(this);
        }
        catch { Dispose(); throw; }
    }

    /// <summary>Resolve a personal inventory for this view. All fixture areas belong to the viewed shop.</summary>
    public ShopGrid GetGrid(ShopArea area, Player inventoryOwner)
    {
        if (inventoryOwner == null) throw new ArgumentNullException(nameof(inventoryOwner));
        return area == ShopArea.Storage ? inventoryOwner.Inventory ??
            throw new InvalidOperationException("The viewing player has no inventory yet.") : GetGrid(area);
    }

    public ShopGrid GetGrid(ShopArea area)
    {
        if ((uint)area >= (uint)grids.Length) throw new ArgumentOutOfRangeException(nameof(area));
        return area switch
        {
            ShopArea.Counter when awayCounter != null => awayCounter,
            ShopArea.FrontCounter when awayStock != null => awayStock,
            _ => HomeGrid(area)
        };
    }

    internal ShopGrid HomeGrid(ShopArea area) => grids[(int)area].Grid;

    public void SetShutterOpen(bool open)
    {
        RequireAccess();
        if (changingShutter || open == IsShutterOpen || IsOutside || Ending != null) return;
        changingShutter = true;
        try
        {
            if (open)
            {
                if (ClosedForDay || HasDayCycle && runtime == null) return;
                if (HasDayCycle) GenerateCustomersForToday();
                else ReviewPreviousSales();
                IsShutterOpen = true;
                shopEvents.Publish(new ShopShutterOpened(Day));
            }
            else if (CanCloseShutter)
            {
                if (CurrentVisit != null && !TryDismissCustomer()) return;
                if (HasDayCycle) ShutterClosing?.Invoke(this);
                IsShutterOpen = false;
                ClosedForDay = HasDayCycle;
                ClearWaiting();
            }
        }
        finally { changingShutter = false; }
    }

    public void SetPosterRaised(bool raised)
    {
        RequireAccess();
        IsPosterRaised = raised;
    }

    internal void ReturnCounterStock()
    {
        RequireAccess();
        bool fromFront = IsShutterOpen && FrontCounter.HasPlacedItems;
        var source = fromFront ? ShopArea.FrontCounter : ShopArea.Counter;
        var destination = fromFront ? ShopArea.Counter : ShopArea.Storage;
        var from = GetGrid(source);
        foreach (var placement in new List<SlotPlacement>(from.Placed))
        {
            if (!from.Contains(placement.Item) || InventoryOrganization.IsPinned(placement.Item)) continue;
            int fromX = placement.MainIndex % from.Width, fromY = placement.MainIndex / from.Width;
            TryStow(source, fromX, fromY, destination);
        }
    }

    internal bool CanStow(ShopArea source, int x, int y, ShopArea destination)
    {
        var item = GetGrid(source).GetItem(x, y);
        if (source == destination || !CanAccess(source) || !CanAccess(destination) || item == null || !Accepts(item, destination)) return false;
        var grid = GetGrid(destination);
        for (int row = 0; row < grid.Height; row++)
            for (int col = 0; col < grid.Width; col++)
                if (grid.CanPlace(item, col, row)) return true;
        return false;
    }

    // Snapshot only this gesture's selection. The item callbacks may change either holder.
    // A limited destination receives goods in the holder's item order, including irregular shapes.
    internal int DropSelection(ShopArea source, ISet<IGameItem> selection, ShopArea destination, int? targetCell = null)
    {
        RequireAccess();
        if (selection.Count == 0 || !CanAccess(source) || !CanAccess(destination)) return 0;
        var from = GetGrid(source);
        var to = GetGrid(destination);
        int tx = targetCell.GetValueOrDefault() % to.Width, ty = targetCell.GetValueOrDefault() / to.Width;
        var target = targetCell.HasValue ? to.GetItem(tx, ty) : null;
        if (targetCell.HasValue && (target == null || selection.Contains(target))) return 0;

        var order = new List<SlotPlacement>(selection.Count);
        foreach (var placement in from.Placed)
            if (selection.Contains(placement.Item)) order.Add(placement);
        int accepted = 0;
        foreach (var placement in order)
        {
            if (targetCell.HasValue && !ReferenceEquals(to.GetItem(tx, ty), target)) break;
            if (!from.Contains(placement.Item)) continue;
            int cell = from.Position(placement.Item).MainIndex;
            int x = cell % from.Width, y = cell / from.Width;
            if (targetCell.HasValue ? TryDropOn(source, x, y, destination, tx, ty) : TryStow(source, x, y, destination))
                accepted++;
        }
        return accepted;
    }

    internal bool MayInteract(ShopArea source, ISet<IGameItem> selection, ShopArea destination, IGameItem target)
    {
        if (target == null || selection.Contains(target) || !CanAccess(source) || !CanAccess(destination)) return false;
        var from = GetGrid(source);
        foreach (var item in selection)
        {
            if (!from.Contains(item) || VisitTradeStock.Contains(CurrentVisit, item)) continue;
            if (VisitTradeStock.Contains(CurrentVisit, target))
            {
                if (TryCommissionWork(target, item, out _) && MayDropOn(item, target)) return true;
                if (item.TryGet<IItemInspectionTool>(out var inspection) && inspection.CanInspect(target)) return true;
                continue;
            }
            if (MayDropOn(item, target)) return true;
        }
        return false;
    }

    public bool TryStow(ShopArea source, int x, int y, ShopArea destination)
    {
        RequireAccess();
        var item = GetGrid(source).GetItem(x, y);
        if (source == destination || !CanAccess(source) || !CanAccess(destination) || item == null || !Accepts(item, destination)) return false;
        var from=new InventorySurface(this,source); var to=new InventorySurface(this,destination);
        if (UsesLayout(from,to))
        {
            var selected=new HashSet<IGameItem>(ItemReferenceComparer.Instance){item};
            return PlaceSuggested(from,to,selected,SuggestPlacement(from,to,selected))!=0;
        }
        var grid = GetGrid(destination);
        for (int row = 0; row < grid.Height; row++)
            for (int column = 0; column < grid.Width; column++)
                if (TryMove(source, x, y, destination, column, row)) return true;
        return false;
    }

    /// <summary>Rules run in registration order before player moves; return false to leave both holders undisturbed.</summary>
    public void AddPlacementRule(Func<ShopPlacementRequest, bool> rule)
    {
        RequireAccess();
        placementRules.Add(rule ?? throw new ArgumentNullException(nameof(rule)));
    }

    public bool RemovePlacementRule(Func<ShopPlacementRequest, bool> rule)
    {
        RequireAccess();
        return placementRules.Remove(rule);
    }

    internal bool TryPlaceProductionOverflow(ShopGrid origin, IGameItem item)
    {
        if (Catalog.TryRouteOverflow.Value(origin, item)) return true;
        if (origin == awayCounter || origin == awayStock) return origin.PlaceInFirstSpace(item);
        foreach (var area in ProductionOverflowOrder)
        {
            var grid = HomeGrid(area);
            if (Accepts(item, area) && grid.PlaceInFirstSpace(item)) return true;
        }
        return false;
    }
    private static readonly ShopArea[] ProductionOverflowOrder = { ShopArea.Counter, ShopArea.Storage, ShopArea.DisplayCase, ShopArea.FrontCounter };

    /// <summary>Places a new, optionally prepared item in its first fitting cell before opening the shop.</summary>
    public void AddStartingItem(ResourceId id, ShopArea destination = ShopArea.Storage, Action<IGameItem> prepare = null)
    {
        RequireAccess();
        if (runtime != null) throw new InvalidOperationException("Prepare starting items before mounting the shop.");
        var grid = GetGrid(destination);
        var item = factory.Create(id);
        try
        {
            item.TransferOwnership(Player.OwnerId);
            prepare?.Invoke(item);
            if (!Accepts(item, destination) || item.Shape.Grid.GetWidth(item.Shape.Rotation) > grid.Width ||
                item.Shape.Grid.GetHeight(item.Shape.Rotation) > grid.Height)
                throw new InvalidOperationException($"Starting item {id} cannot fit in {destination}.");
            if (!grid.PlaceInFirstSpace(item)) grid.KeepForNextSpace(item);
        }
        finally { if (!grid.Owns(item)) item.Destroy(); }
    }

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
        RequireAccess();
        if (!CanAccess(source) || !CanAccess(destination)) return ItemDropResult.Reject;
        var from = GetGrid(source);
        var to = GetGrid(destination);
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
            if (IsOutside && ReferenceEquals(grid, OutingGround))
                return new ShopWindowTarget(OutingPocket.Ground, item);
            if (ReferenceEquals(grid.Session, this) && ReferenceEquals(grid, GetGrid(grid.Area)))
                return new ShopWindowTarget(grid.Area, item);
            return null;
        }
        if (ReferenceEquals(holder, Player.Carry))
        {
            foreach (var pocket in equippedPockets)
                if (ReferenceEquals(Player.Carry[Hand(pocket)], item)) return new ShopWindowTarget(pocket, item);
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
        if (item == null || !Player.HeldItems.Contains(item)) return null;
        var holder = item.ImmediateHolder();
        if (holder is ShopGrid grid)
            return grid == GetGrid(grid.Area) ? new ShopWindowTarget(grid.Area,item) : null;
        if (holder == Player.Carry)
        {
            foreach (var pocket in equippedPockets)
                if (ReferenceEquals(Player.Carry[Hand(pocket)],item)) return new ShopWindowTarget(pocket,item);
            return null;
        }
        if (holder is not IItemOwnedComponent { Owner: { } parent } || HeldToolPosition(parent) is not { } path) return null;
        var storage = holder as IItemStorageAccess ?? parent.Storage;
        int slot = item.HolderIndex();
        return slot < 0 || storage == null ? null : new ShopWindowTarget(path,storage,slot,item);
    }

    internal bool UseHeldWriter<T>(IReadOnlyList<IGameItem> tools,ShopWindowTarget target,bool execute) where T : class,IItemTargetTool
    {
        RequireAccess();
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
        RequireAccess();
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
            ? VisitTradeStock.Contains(CurrentVisit, itemTarget.Item) || VisitTradeStock.Contains(CurrentVisit, itemTarget.Root)
            : VisitTradeStock.Contains(CurrentVisit, targetItem);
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
        RequireAccess();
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
            if (srcItem?.Lifecycle != ItemLifecycle.Alive || !shop.ToolAvailable(sourceTarget))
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
            shop.PreviewTool(sourceTarget, target, out var result, itemTarget);
            Current = result;
            Revision++;
            return result;
        }
    }

    internal EquippablePreview ReadToolPreview(ToolPreviewCache cache, ShopWindowTarget source, ToolTarget target, ShopWindowTarget itemTarget = null) =>
        (cache ?? throw new ArgumentNullException(nameof(cache))).Read(this, source, target, itemTarget);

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
        bool customer = VisitTradeStock.Contains(CurrentVisit, target.Item) || VisitTradeStock.Contains(CurrentVisit, target.Root);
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
            Announce(capture.FirstLine, warning: true);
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
        var wasChanging = changing;
        changing = true;
        try
        {
            var runtime = source.Item.Runtime;
            var cue = source.Item.TryGet<IItemInteractionSounds>(out var sound) ? sound.Target : null;
            bool applied = apply();
            if (applied)
            {
                if (cue is { } clip) runtime?.Events.Publish(new ItemSound(clip));
                complete?.Invoke();
                source.RootGrid(this)?.RetryPending();
            }
            return applied;
        }
        finally { changing = wasChanging; }
    }

    internal ItemDropResult DropOn(ShopWindowTarget source, ShopWindowTarget target, int? intoSlot = null, int fromCell = -1, int toCell = -1)
    {
        RequireAccess();
        using var transfer = ItemPossession.BeginTransfer();
        if (!CanInteractWith(source) || !source.CanTake() || !CanInteractWith(target, readOnly: true) ||
            target.Includes(source.Item) || source.Includes(target.Item)) return ItemDropResult.Reject;
        var item = source.Item;
        changing = true;
        try
        {
            if (VisitTradeStock.Contains(CurrentVisit, target.Root) || VisitTradeStock.Contains(CurrentVisit, target.Item))
            {
                if (ReferenceEquals(target.Root, target.Item) && TryCommissionWork(target.Item, item, out var commission))
                {
                    var completed = commission.PrepareWork(target.Item, item);
                    var applied = UseOrPlace(source, target, intoSlot, fromCell, toCell);
                    if (applied == ItemDropResult.Accept) { completed?.Invoke(); source.RootGrid(this)?.RetryPending(); }
                    return applied;
                }
                return !intoSlot.HasValue && item.TryGet<IItemInspectionTool>(out var inspector) && inspector.TryInspect(target.Item)
                    ? ItemDropResult.Accept : ItemDropResult.Reject;
            }

            var result = UseOrPlace(source, target, intoSlot, fromCell, toCell);
            if (result == ItemDropResult.Accept) source.RootGrid(this)?.RetryPending();
            return result;
        }
        finally { changing = false; }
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

        if (!source.IsPresent(this) || !target.IsPresent(this)) return ItemDropResult.Reject;
        var storage = target.Item.Storage;
        int index = -1;
        if (socket == null)
        {
            if (storage == null) return ItemDropResult.Pass;
            index = intoSlot ?? storage.FindInput(item);
            if (index < 0) return ItemDropResult.Pass;
        }
        if (!source.Locate(this, out var origin, out var placement)) return ItemDropResult.Reject;
        if (!source.Pocket.HasValue && !target.Pocket.HasValue)
        {
            var from = GetGrid(source.Area);
            var to = GetGrid(target.Area);
            if (fromCell < 0) fromCell = from.Position(source.Root).MainIndex;
            if (toCell < 0) toCell = to.Position(target.Root).MainIndex;
            if (!AllowsMove(item, source.Area, fromCell % from.Width, fromCell / from.Width,
                target.Area, toCell % to.Width, toCell / to.Width)) return ItemDropResult.Reject;
        }

        if (socket == null) return PutDrop(origin, placement, new InventorySurface(this, target, storage, index), index)
            ? ItemDropResult.Accept : ItemDropResult.Reject;
        try { return origin.Remove(placement) && socket.TryInstall(item) ? ItemDropResult.Accept : ItemDropResult.Reject; }
        finally
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !ReferenceEquals(socket.Installed, item) && !origin.Locate(item, out _))
                RestoreAt(origin, placement);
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
                return Exchange(from, to, new InventoryMove { From = placement, To = index,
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
                RestoreAt(from, placement);
        }
    }

    internal bool TryCommissionWork(IGameItem item, IGameItem supply, out ICounterCommission order)
    {
        order = null;
        return CurrentVisit?.TryGet(out order) == true && order.Pending && order.AllowsWork(item, supply);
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
        RequireAccess();
        if (target == null || !HasExport(target)) return false;
        Unload(target);
        return true;
    }

    internal void Unload(ShopWindowTarget target)
    {
        if (!HasExport(target)) return;
        if (target.Pocket.HasValue)
        {
            var gridAtHand = IsOutside ? OutingGround : HomeGrid(ShopArea.Counter);
            if (gridAtHand == null) return;
            var storage = target.Item.Storage;
            using var transfer = ItemPossession.BeginTransfer();
            while (true)
            {
                var socket = FindSocket(target.Item,null,skipPinned:true);
                int slot = NextUnpinned(storage);
                var child = socket?.Installed ?? (slot < 0 ? null : storage.GetSlot(slot)?.Item);
                if (child == null || IsOutside && !MayLeaveOnGround(child) || gridAtHand.FindInput(child) < 0) break;
                bool socketed = ReferenceEquals(socket?.Installed,child);
                if (!(socketed ? socket.TryRemove(out child) : storage.TryExportItem(slot,out child))) break;
                try { if (!gridAtHand.PlaceInFirstSpace(child)) break; }
                finally { if (!child.IsHeld() && child.Lifecycle == ItemLifecycle.Alive && !(socketed ? socket.TryInstall(child) : storage.TryPutItem(child,slot))) gridAtHand.KeepForNextSpace(child); }
            }
            return;
        }
        var grid = GetGrid(target.Area);
        int pos = grid.Position(target.Root).MainIndex;
        // Every successful ejection takes at least one free cell in the destination.
        int limit = grid.Width * grid.Height;
        for (int i = 0; i < limit && TryEject(target.Area, pos % grid.Width, pos / grid.Width, null, target.Area, null, target, skipPinned:true); i++) { }
    }

    internal bool TryEject(ShopArea area, int hostX, int hostY, int? fromSlot, ShopArea destination, int? toCell, ShopWindowTarget window = null, ShopFormation formation = default, bool skipPinned = false)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (!CanAccess(area) || !CanAccess(destination)) return false;
        var root = GetGrid(area).GetItem(hostX, hostY);
        if (window != null && (window.Area != area || !ReferenceEquals(root, window.Root) || !CanOpenWindow(window))) return false;
        var host = window?.Item ?? root;
        var grid = GetGrid(destination);
        if (host == null || VisitTradeStock.Contains(CurrentVisit, host) && !TryCommissionWork(host, null, out _) || host.Storage is ILockableStorage { IsLocked: true }) return false;
        var retainedBy = VisitTradeStock.Contains(CurrentVisit, host) ? Player.HeldItems : null;
        var socket = fromSlot.HasValue ? null : FindSocket(host, null, skipPinned, retainedBy);
        var machine = host.Storage;
        int slot = fromSlot ?? (socket?.Installed == null ? (skipPinned ? NextUnpinned(machine) : machine?.NextExport() ?? -1) : -1);
        var item = slot < 0 ? socket?.Installed : machine?.GetSlot(slot)?.Item;
        if (item == null || retainedBy != null && !retainedBy.Contains(item) || !Accepts(item, destination)) return false;
        var shape = item.Shape;
        if (formation.Flip && shape.Flip == null) return false;
        var projected = formation.Project(shape, 0, 0);
        int originalRotation = shape.Rotation;
        bool wasFlipped = shape.Flip?.Flipped == true;
        changing = true;
        try
        {
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    if (toCell.HasValue && y * grid.Width + x != toCell.Value) continue;
                    if (!grid.Fits(projected.Grid, projected.Rotation, x, y) || !AllowsMove(item, area, hostX, hostY, destination, x, y)) continue;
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
        finally { changing = false; }
    }

    public bool CanUseHeldItem(IGameItem item) => CanUseHeldItem(item, null);

    internal bool CanUseHeldItem(IGameItem item, ShopGrid expectedGrid)
    {
        if (item == null || Ending != null || !Player.HeldItems.Contains(item)) return false;
        for (var child = item; child != null;)
        {
            var holder = child.ImmediateHolder();
            if (holder is IItemExportPolicy policy && !policy.CanExportItem(child)) return false;
            if (holder is ShopGrid grid)
                return (expectedGrid == null || expectedGrid == grid) && grid.Session == this &&
                    CanAccess(grid.Area) && GetGrid(grid.Area) == grid && grid.Contains(child);
            if (holder == Player.Carry) return IsOutside && expectedGrid == null;
            child = (holder as IItemOwnedComponent)?.Owner;
        }
        return false;
    }

    public bool TryActivate(ShopArea area, int x, int y)
    {
        RequireAccess();
        var item = CanAccess(area) ? GetGrid(area).GetItem(x, y) : null;
        return item != null && TryActivate(new ShopWindowTarget(area,item));
    }
    public bool TryActivate(ShopWindowTarget target)
    {
        RequireAccess();
        if (target == null || !CanInteractWith(target)) return false;
        var item = target.Item;
        changing = true;
        try
        {
            var runtime = item.Runtime;
            var cue = item.TryGet<IItemInteractionSounds>(out var sound) ? sound.Activate : null;
            bool applied = item.TryGet<IPlayerItemUse>(out var use) ? use.TryUse(Player) :
                item.TryGet<IManualMachineAction>(out var action) && action.Activate();
            if (applied && cue is { } clip) runtime?.Events.Publish(new ItemSound(clip));
            return applied;
        }
        finally { changing = false; }
    }

    public bool TryExecutePanelCommand(ShopWindowTarget window, IItemCommands commands, int index)
    {
        RequireAccess();
        if (window == null || commands == null || !CanOpenWindow(window) || index < 0 || index >= commands.Count || !commands.CanExecute(index)) return false;
        changing = true;
        try { return ExecuteInGrid(commands, index, window); }
        finally { changing = false; }
    }

    private bool ExecuteInGrid(IItemCommands commands, int index, ShopWindowTarget window) =>
        commands is IShopItemCommands contextual ? contextual.Execute(index, new ShopItemCommandContext(this, window)) : commands.Execute(index);

    public bool TryExecuteCommand(ShopArea area, int x, int y, int index)
    {
        RequireAccess();
        var item = CanAccess(area) ? GetGrid(area).GetItem(x, y) : null;
        if (item == null || VisitTradeStock.Contains(CurrentVisit, item) || index < 0) return false;
        item.TryGet<IItemCommands>(out var commands);
        int count = commands?.Count ?? 0;
        changing = true;
        try
        {
            if (index < count) return commands.CanExecute(index) && ExecuteInGrid(commands, index, new ShopWindowTarget(area, item));
            return index == count && item.TryGet<IPlayerItemUse>(out var use) && use.TryUse(Player);
        }
        finally { changing = false; }
    }

    public bool TryMove(ShopArea source, int fromX, int fromY, ShopArea destination, int toX, int toY)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (!CanAccess(source) || !CanAccess(destination)) return false;
        var from = GetGrid(source);
        var to = GetGrid(destination);
        var item = from.GetItem(fromX, fromY);
        if (item == null || !Accepts(item, destination) || !to.CanPlace(item, toX, toY)) return false;
        changing = true;
        try
        {
            if (!AllowsMove(item, source, fromX, fromY, destination, toX, toY)) return false;
            if (ReferenceEquals(from, to))
            {
                if (!to.Place(item, toX, toY)) return false;
            }
            else
            {
                var old = from.Position(item);
                if (!from.Export(fromX, fromY, out _)) return false;
                try { if (!to.Place(item, toX, toY)) return false; }
                finally
                {
                    if (!to.Contains(item))
                    {
                        int x = old.OriginIndex % from.Width, y = old.OriginIndex / from.Width;
                        try { from.Place(item, x, y); }
                        finally { if (!from.Contains(item)) from.KeepPending(item, x, y); }
                    }
                }
                from.RetryPending();
            }
            to.RetryPending();
            changing = false;
            if (IsTradeArea(source) || IsTradeArea(destination)) ActiveTrade?.UpdateItem(Player, item);
            return true;
        }
        finally { changing = false; }
    }

    public bool CanOpenWindow(ShopWindowTarget window, bool readOnly = false) =>
        CanInteractWith(window, readOnly) && window.Item.Storage is not ILockableStorage { IsLocked: true };

    public bool CanInteractWith(ShopWindowTarget window, bool readOnly = false) =>
        window != null &&
        (window.IsBoundHome ? Ending == null && window.HasOwnedPath(this) : window.Pocket.HasValue ? Ending == null : CanAccess(window.Area)) && window.IsPresent(this) &&
        (readOnly || !VisitTradeStock.Contains(CurrentVisit, window.Root) && !VisitTradeStock.Contains(CurrentVisit, window.Item));

    internal bool CanOrganize(ShopArea area) => CanAccess(area) && area != ShopArea.Facilities;
    public bool CanAccess(ShopArea area) => Ending == null && (IsOutside ? HasMerchantCounters && IsTradeArea(area) : area switch
    {
        ShopArea.FrontCounter => IsShutterOpen,
        ShopArea.HiddenStash => IsPosterRaised,
        _ => true
    });

    internal bool IsDossierItem(IGameItem item) => item.Categories.Contains(dossierItems);

    internal bool Accepts(IGameItem item, ShopArea destination) =>
        item != null && destination != ShopArea.Facilities &&
        (destination == ShopArea.FrontCounter || destination == ShopArea.Counter || !VisitTradeStock.Contains(CurrentVisit, item)) &&
        Catalog.AdmitAreaItem.Value((this, destination, item));

    internal bool CanMoveGroup(ShopArea source, ShopArea destination, ISet<IGameItem> items, int dx, int dy, ShopFormation formation = default)
    {
        if (items.Count == 0 || !CanAccess(source) || !CanAccess(destination)) return false;
        var from = GetGrid(source);
        var to = GetGrid(destination);
        foreach (var item in items)
        {
            if (!from.Contains(item) || !ShopGrid.CanLift(item) || !Accepts(item, destination)) return false;
            var origin = from.Position(item).OriginIndex;
            var old = item.Shape;
            if (formation.Flip && old.Flip == null) return false;
            var shape = formation.Project(old, origin % from.Width, origin / from.Width, dx, dy);
            int x = shape.X, y = shape.Y;
            int width = shape.Grid.GetWidth(shape.Rotation), height = shape.Grid.GetHeight(shape.Rotation);
            if (x < 0 || y < 0 || x > to.Width - width || y > to.Height - height) return false;
            for (int sy = 0; sy < height; sy++)
                for (int sx = 0; sx < width; sx++)
                {
                    if (!shape.Grid.Contains(sx, sy, shape.Rotation)) continue;
                    var occupant = to.GetItem(x + sx, y + sy);
                    if (occupant != null && (from != to || !items.Contains(occupant))) return false;
                }
        }
        return true;
    }

    internal bool TryMoveGroup(ShopArea source, ShopArea destination, ISet<IGameItem> items, int dx, int dy, ShopFormation formation = default)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (!CanMoveGroup(source, destination, items, dx, dy, formation)) return false;
        if (source == destination && dx == 0 && dy == 0 && !formation.Changed) return true;
        var from = GetGrid(source);
        var to = GetGrid(destination);
        var placements = new List<SlotPlacement>(items.Count);
        var original = new List<(int Rotation, bool Flipped)>(items.Count);
        changing = true;
        try
        {
            foreach (var item in items)
            {
                var placement = from.Position(item);
                var shape = item.Shape;
                var target = formation.Project(shape, placement.OriginIndex % from.Width, placement.OriginIndex / from.Width, dx, dy);
                if (!AllowsMove(item, source, placement.MainIndex % from.Width, placement.MainIndex / from.Width,
                    destination, target.X, target.Y)) return false;
                placements.Add(placement);
                original.Add((shape.Rotation, shape.Flip?.Flipped == true));
            }
            if (!CanMoveGroup(source, destination, items, dx, dy, formation)) return false;
            try
            {
                foreach (var placed in placements)
                    if (!from.Export(placed.Item)) throw new InvalidOperationException("Could not detach an item in the selection.");
                foreach (var placed in placements)
                {
                    var shape = placed.Item.Shape;
                    var target = formation.Project(shape, placed.OriginIndex % from.Width, placed.OriginIndex / from.Width, dx, dy);
                    shape.Rotation = target.Rotation;
                    if (shape.Flip is { } f) f.Flipped = target.Flipped;
                    if (!to.Place(placed.Item, target.X, target.Y))
                        throw new InvalidOperationException("The destination changed during the move.");
                }
            }
            catch (Exception moveError)
            {
                RestoreGroup(from, to, placements, original, moveError);
                throw;
            }
            from.RetryPending();
            if (from != to) to.RetryPending();
            changing = false;
            var trade = ActiveTrade;
            if (trade != null && (IsTradeArea(source) || IsTradeArea(destination)))
                foreach (var placed in placements) trade.UpdateItem(Player, placed.Item);
            return true;
        }
        finally { changing = false; }
    }

    private static void RestoreGroup(ShopGrid from, ShopGrid to, List<SlotPlacement> placements, List<(int Rotation, bool Flipped)> original, Exception moveError)
    {
        List<Exception> errors = null;
        for (int i = 0; i < placements.Count; i++)
        {
            var placed = placements[i];
            var item = placed.Item;
            var shape = item.Shape;
            if (!to.Contains(item) || from == to && to.Position(item).OriginIndex == placed.OriginIndex &&
                shape.Rotation == original[i].Rotation && (shape.Flip?.Flipped == true) == original[i].Flipped) continue;
            try { to.Export(item); }
            catch (Exception error) { (errors ??= new List<Exception> { moveError }).Add(error); }
        }
        for (int i = 0; i < placements.Count; i++)
        {
            var placed = placements[i];
            var item = placed.Item;
            if (from.Contains(item) || to.Contains(item) || item.Lifecycle == ItemLifecycle.Destroyed) continue;
            var shape = item.Shape;
            shape.Rotation = original[i].Rotation;
            if (shape.Flip is { } f) f.Flipped = original[i].Flipped;
            int x = placed.OriginIndex % from.Width, y = placed.OriginIndex / from.Width;
            try { from.Place(item, x, y); }
            catch (Exception error) { (errors ??= new List<Exception> { moveError }).Add(error); }
            finally { if (!from.Contains(item)) from.KeepPending(item, x, y); }
        }
        if (errors != null) throw new AggregateException(errors);
    }

    internal bool AllowsGridArrangement(ShopArea area, IGameItem item, int from, int to)
    {
        var grid = GetGrid(area);
        return CanAccess(area) && !VisitTradeStock.Contains(CurrentVisit, item) && Accepts(item, area) && grid.Grid.ContainsIndex(to) &&
            AllowsMove(item, area, from % grid.Width, from / grid.Width, area, to % grid.Width, to / grid.Width);
    }

    private bool AllowsMove(IGameItem item, ShopArea source, int fromX, int fromY, ShopArea destination, int toX, int toY)
    {
        if (!ShopGrid.CanLift(item)) return false;
        var request = new ShopPlacementRequest(item, source, fromX, fromY, destination, toX, toY);
        foreach (var rule in placementRules)
            if (!rule(request)) return false;
        return true;
    }

    public event Action<double> FixedStep;

    public void OnFixedUpdate(double elapsedSeconds)
    {
        if (runtime == null || disposed) return;
        TickPendingEnding(elapsedSeconds);
        FixedStep?.Invoke(elapsedSeconds);
        var carry = Player.Carry;
        carry.Tick(elapsedSeconds);
        Outing.Ground?.OnFixedUpdate(elapsedSeconds);
        awayCounter?.OnFixedUpdate(elapsedSeconds);
        awayStock?.OnFixedUpdate(elapsedSeconds);
        foreach (var holder in grids) holder.Grid.OnFixedUpdate(elapsedSeconds);
        RetryReturnedItems();
    }

    public void Mount(ItemRuntimeContext context)
    {
        RequireAccess();
        if (context == null) throw new ArgumentNullException(nameof(context));
        context.RequireMainThread();
        if (ReferenceEquals(runtime, context)) return;
        if (runtime != null) throw new InvalidOperationException("Unmount the shop before changing runtime.");
        runtime = context;
        changing = true;
        try
        {
            foreach (var holder in grids) holder.Grid.Mount(context);
            awayCounter?.Mount(context);
            awayStock?.Mount(context);
            changing = false;
            MountStoryEvents();
        }
        catch (Exception error)
        {
            try { ReleaseRuntime(); }
            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
        finally { changing = false; }
    }

    public JObject SaveData() => factory.WithSharedReferences(SaveData);
    internal JObject SaveData(IItemFactory snapshot)
    {
        RequireAccess();
        var data = new JObject { ["shutterOpen"] = IsShutterOpen, ["closedForDay"] = ClosedForDay, ["posterRaised"] = IsPosterRaised };
        WriteVisits(data, snapshot);
        data["dialogueHistory"] = DialogueHistory.Save();
        foreach (var holder in grids)
            if (holder.Grid != Storage) data[holder.Key] = holder.Grid.Save(snapshot);
        if (HasMerchantCounters)
            data["destinationCounters"] = new JObject { ["counter"] = awayCounter.Save(snapshot), ["stock"] = awayStock.Save(snapshot) };
        WriteServices(data);
        data["baseAttractiveness"] = AttractionBase.BaseValue;
        data["garbageLevel"] = GarbageLevel;
        WriteInvitations(data);
        WritePendingEnding(data);
        WritePastSales(data, snapshot);
        WriteComponentState(data, snapshot);
        return data;
    }

    /// <summary>Refresh derived state once the shop has restored its counters, visit, services and shutter.</summary>
    public event Action SnapshotRestored;

    public void ReadData(JObject data)
        => factory.WithSharedReferences(snapshot => { ReadData(data, snapshot); return true; });
    internal void ReadData(JObject data, IItemFactory snapshot)
    {
        using (ItemPossession.BeginTransfer()) RestoreContents(data, snapshot);
        SnapshotRestored?.Invoke();
    }

    private void RestoreContents(JObject data, IItemFactory snapshot)
    {
        RequireAccess();
        if (runtime != null) throw new InvalidOperationException("Restore before mounting the shop.");
        if (!(data?["counter"] is JObject))
            throw new ArgumentException("A shop snapshot requires a counter.", nameof(data));
        foreach (var holder in grids)
            if (holder.Grid != Storage && !holder.Grid.IsEmpty) throw new InvalidOperationException("Restore into an empty shop.");
        var placements = new List<ShopGrid.PreparedPlacement>();
        changing = true;
        try
        {
            bool shutter = data.Value<bool?>("shutterOpen") ?? false;
            bool poster = data.Value<bool?>("posterRaised") ?? false;
            foreach (var holder in grids)
            {
                if (holder.Grid == Storage) continue;
                var saved = data[holder.Key];
                if (saved == null) continue;
                if (!(saved is JObject state)) throw new ArgumentException("Invalid shop holder: " + holder.Key, nameof(data));
                if (holder.Grid == HomeGrid(ShopArea.Counter) || holder.Grid == HomeGrid(ShopArea.FrontCounter))
                    placements.Add(holder.Grid.PrepareRestore(snapshot, state));
                else holder.Grid.Restore(snapshot, state);
            }
            AttractionBase.SetBase((int)data["baseAttractiveness"]);
            GarbageLevel = Math.Clamp(data.Value<int>("garbageLevel"), 0, 10);
            DialogueHistory.Restore(data["dialogueHistory"] as JArray);
            ReadInvitations(data);
            ReadServices(data);
            ReadPastSales(data, snapshot);
            ReadPendingEnding(data);
            if (CurrentDestination?.Merchant is {} merchant)
            {
                if (data["destinationCounters"] is not JObject counters)
                    throw new ArgumentException("Invalid merchant destination visit.");
                CreateMerchantCounters(merchant);
                placements.Add(awayCounter.PrepareRestore(snapshot, (JObject)counters["counter"]));
                placements.Add(awayStock.PrepareRestore(snapshot, (JObject)counters["stock"]));
            }
            ReadVisits(data, snapshot);
            if (CurrentDestination?.Merchant is { } destinationMerchant && CurrentVisit?.Customer.Equals(destinationMerchant.Customer) != true)
                throw new ArgumentException("Invalid merchant destination visit.");
            foreach (var placement in placements) placement.Apply();
            ReadComponentState(data["components"], snapshot);
            foreach (var item in VisitTradeStock.Items(CurrentVisit))
                if (!Counter.Owns(item) && !FrontCounter.Owns(item))
                    throw new ArgumentException("Customer stock requires an item on this visit's counters.");
            if (CurrentVisit != null && CurrentCustomer == null)
            {
                ReleaseVisitorGoods();
                CurrentVisit?.Dispose();
                CurrentVisit = null;
            }
            IsShutterOpen = shutter;
            ClosedForDay = !shutter && data.Value<bool>("closedForDay");
            IsPosterRaised = poster;
        }
        catch (Exception error)
        {
            try
            {
                ReleaseMerchantCounters();
                ReleaseSales(pastSales);
                ClearWaiting();
                CurrentVisit?.Purchases?.Release();
                CurrentVisit?.Dispose();
                CurrentVisit = null;
                for (int i = grids.Length - 1; i > 0; i--) grids[i].Grid.DestroyContents();
            }
            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
        finally
        {
            try { foreach (var placement in placements) placement.Dispose(); }
            finally { changing = false; }
        }
    }

    private void ReleaseRuntime()
    {
        AnswerConfirmation(PendingConfirmation, false);
        try { StoryEvents?.Dispose(); }
        finally
        {
            CloseTrade();
            Conversation.Close();
            StoryEvents = null;
            awayStock?.Unmount();
            awayCounter?.Unmount();
            for (int i = grids.Length - 1; i >= 0; i--) grids[i].Grid.Unmount();
            runtime = null;
        }
    }

    internal void RequireSessionThread()
    {
        if (disposed) throw new ObjectDisposedException(nameof(ShopSession));
        runtime?.RequireMainThread();
    }

    internal void RequireAccess()
    {
        RequireSessionThread();
        if (changing) throw new InvalidOperationException("Shop mutations cannot be reentered.");
    }

    protected override void RequireComponentChange()
    {
        base.RequireComponentChange();
        RequireAccess();
    }

    public override void Dispose()
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        if (disposed) return;
        RequireAccess();
        if (IsSettlingDay || committingTrade || reviewingSales) throw new InvalidOperationException("Finish the current shop operation before disposing the session.");
        StoryEvents?.RequireOutsideDispatch();
        WatchCarrySpace(false);
        changing = true;
        try
        {
            try { ReleaseRuntime(); }
            finally
            {
                ReleaseMerchantCounters();
                foreach (var entry in grids)
                    if (ReferenceEquals(entry.Grid.Session, this))
                    {
                        entry.Grid.Session = null;
                        entry.Grid.SetTemperatureScope(null);
                    }
                if (Player.TryGet<PlayerCarryInventory>(out var carry)) carry.RefreshTemperatures();
                if (Player.TryGet<PlayerOuting>(out var outing) && outing.Ground is { } ground)
                {
                    ground.GroundAdmission = null;
                    ground.SetTemperatureScope(null);
                }
                for (int i = grids.Length - 1; i > 0; i--) grids[i].Grid.DestroyContents();
                Player.HeldItems.ReportListenerError = null;
                shopEvents.Dispose();
                CurrentVisit?.Purchases?.Release();
                ReleaseSales(pastSales);
                ClearWaiting();
                CurrentVisit?.Dispose();
                CurrentVisit = null;
                placementRules.Clear();
            }
        }
        finally
        {
            disposed = true;
            changing = false;
            base.Dispose();
        }
    }
}
