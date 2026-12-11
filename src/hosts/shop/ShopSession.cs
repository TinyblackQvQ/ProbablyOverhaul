using ProbablyOverhaul.Dialogue;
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
    private bool changing, disposed;
    internal bool ChangingInventory { get => changing; set => changing = value; }
    public ShopGrid Storage => GetGrid(ShopArea.Storage);
    public ShopGrid Counter => GetGrid(ShopArea.Counter);
    public ShopGrid FrontCounter => GetGrid(ShopArea.FrontCounter);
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
        SetScoped(run?.Get<RunOutcome>() ?? new RunOutcome(this));
        SetScoped(run?.Get<RunOpening>() ?? new RunOpening(null, null, Array.Empty<ResourceId>(), Array.Empty<ResourceId>()));
        this.scene = scene;
        stories = content?.Stories;
        SceneRegistry = content?.Scenes;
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
        if (HomeGrid(ShopArea.Storage).Session != null) throw new InvalidOperationException("The player already has an attached shop. Use the existing session to browse it.");
        if (reportListenerError != null) Player.HeldItems.ReportListenerError = reportListenerError;
        for (int i = 0; i < grids.Length; i++)
        {
            grids[i].Grid.Session = this;
            grids[i].Grid.Area = (ShopArea)i;
        }
        foreach (var entry in grids) entry.Grid.SetTemperatureScope(Temperatures);
        Player.Get<PlayerCarryInventory>().RefreshTemperatures();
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
            ShopArea.Counter when Get<ShopTravel>().AwayCounter != null => Get<ShopTravel>().AwayCounter,
            ShopArea.FrontCounter when Get<ShopTravel>().AwayStock != null => Get<ShopTravel>().AwayStock,
            _ => HomeGrid(area)
        };
    }

    internal int GridCount => grids.Length;
    internal ShopGrid HomeGrid(ShopArea area) => grids[(int)area].Grid;

    internal void ReturnCounterStock()
    {
        RequireAccess();
        bool fromFront = Get<ShopStorefront>().IsShutterOpen && FrontCounter.HasPlacedItems;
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
            if (targetCell.HasValue ? Get<ShopItemActions>().TryDropOn(source, x, y, destination, tx, ty) : TryStow(source, x, y, destination))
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
                if (Get<ShopItemActions>().TryCommissionWork(target, item, out _) && ShopItemActions.MayDropOn(item, target)) return true;
                if (item.TryGet<IItemInspectionTool>(out var inspection) && inspection.CanInspect(target)) return true;
                continue;
            }
            if (ShopItemActions.MayDropOn(item, target)) return true;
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

    internal bool CanOrganize(ShopArea area) => CanAccess(area) && area != ShopArea.Facilities;
    public bool CanAccess(ShopArea area) => Get<RunOutcome>().Ending == null && (Get<ShopTravel>().IsOutside ? Get<ShopTravel>().HasMerchantCounters && IsTradeArea(area) : area switch
    {
        ShopArea.FrontCounter => Get<ShopStorefront>().IsShutterOpen,
        ShopArea.HiddenStash => Get<ShopStorefront>().IsPosterRaised,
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

    internal bool AllowsMove(IGameItem item, ShopArea source, int fromX, int fromY, ShopArea destination, int toX, int toY)
    {
        if (!ShopGrid.CanLift(item)) return false;
        var request = new ShopPlacementRequest(item, source, fromX, fromY, destination, toX, toY);
        foreach (var rule in placementRules)
            if (!rule(request)) return false;
        return true;
    }

    internal event Action<DialogueText, Resources.ResourceId?, bool> Feedback;
    internal void Announce(DialogueText message, Resources.ResourceId? sound = null, bool warning = false) => Feedback?.Invoke(message, sound, warning);

    public event Action<double> FixedStep;

    public void OnFixedUpdate(double elapsedSeconds)
    {
        if (runtime == null || disposed) return;
        Get<RunOutcome>().TickPendingEnding(elapsedSeconds);
        FixedStep?.Invoke(elapsedSeconds);
        var carry = Player.Get<PlayerCarryInventory>();
        carry.Tick(elapsedSeconds);
        Get<ShopTravel>().OutingGround?.OnFixedUpdate(elapsedSeconds);
        Get<ShopTravel>().AwayCounter?.OnFixedUpdate(elapsedSeconds);
        Get<ShopTravel>().AwayStock?.OnFixedUpdate(elapsedSeconds);
        foreach (var holder in grids) holder.Grid.OnFixedUpdate(elapsedSeconds);
        Get<ShopTravel>().RetryReturnedItems();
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
            Get<ShopTravel>().AwayCounter?.Mount(context);
            Get<ShopTravel>().AwayStock?.Mount(context);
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
        var data = Get<ShopStorefront>().Save();
        WriteVisits(data, snapshot);
        data["dialogueHistory"] = Get<ShopDialogueHistory>().Save();
        foreach (var holder in grids)
            if (holder.Grid != Storage) data[holder.Key] = holder.Grid.Save(snapshot);
        if (Get<ShopTravel>().HasMerchantCounters)
            data["destinationCounters"] = new JObject { ["counter"] = Get<ShopTravel>().AwayCounter.Save(snapshot), ["stock"] = Get<ShopTravel>().AwayStock.Save(snapshot) };
        Get<ShopServiceAccess>().WriteIntroductions(data);
        Get<ShopPhoneServices>().Write(data);
        Get<ShopAttraction>().Write(data);
        Get<RunOutcome>().WritePendingEnding(data);
        Get<ShopSalesHistory>().WritePastSales(data, snapshot);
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
            Get<ShopAttraction>().Read(data);
            Get<ShopDialogueHistory>().Restore(data["dialogueHistory"] as JArray);
            Get<ShopServiceAccess>().ReadIntroductions(data);
            Get<ShopPhoneServices>().Read(data);
            Get<ShopSalesHistory>().ReadPastSales(data, snapshot);
            Get<RunOutcome>().ReadPendingEnding(data);
            if (Get<ShopTravel>().CurrentDestination?.Merchant is {} merchant)
            {
                if (data["destinationCounters"] is not JObject counters)
                    throw new ArgumentException("Invalid merchant destination visit.");
                Get<ShopTravel>().CreateMerchantCounters(merchant);
                placements.Add(Get<ShopTravel>().AwayCounter.PrepareRestore(snapshot, (JObject)counters["counter"]));
                placements.Add(Get<ShopTravel>().AwayStock.PrepareRestore(snapshot, (JObject)counters["stock"]));
            }
            ReadVisits(data, snapshot);
            if (Get<ShopTravel>().CurrentDestination?.Merchant is { } destinationMerchant && CurrentVisit?.Customer.Equals(destinationMerchant.Customer) != true)
                throw new ArgumentException("Invalid merchant destination visit.");
            foreach (var placement in placements) placement.Apply();
            ReadComponentState(data["components"], snapshot);
            foreach (var item in VisitTradeStock.Items(CurrentVisit))
                if (!Counter.Owns(item) && !FrontCounter.Owns(item))
                    throw new ArgumentException("Customer stock requires an item on this visit's counters.");
            if (CurrentVisit != null && CurrentCustomer == null)
            {
                Get<ShopCounterTrade>().ReleaseVisitorGoods();
                CurrentVisit?.Dispose();
                CurrentVisit = null;
            }
            Get<ShopStorefront>().Read(data);
        }
        catch (Exception error)
        {
            try
            {
                Get<ShopTravel>().ReleaseMerchantCounters();
                Get<ShopSalesHistory>().Clear();
                Get<ShopVisitQueue>().ClearWaiting();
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
        Get<ShopConfirmations>().AnswerConfirmation(Get<ShopConfirmations>().PendingConfirmation, false);
        try { StoryEvents?.Dispose(); }
        finally
        {
            Get<ShopCounterTrade>().CloseTrade();
            Get<DialogueSession>().Close();
            StoryEvents = null;
            Get<ShopTravel>().AwayStock?.Unmount();
            Get<ShopTravel>().AwayCounter?.Unmount();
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
        if (IsSettlingDay || Get<ShopCounterTrade>().CommittingTrade || Get<ShopSalesHistory>().Reviewing) throw new InvalidOperationException("Finish the current shop operation before disposing the session.");
        StoryEvents?.RequireOutsideDispatch();
        Get<ShopTravel>().WatchCarrySpace(false);
        changing = true;
        try
        {
            try { ReleaseRuntime(); }
            finally
            {
                Get<ShopTravel>().ReleaseMerchantCounters();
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
                Get<ShopSalesHistory>().Clear();
                if (TryGet<ShopVisitQueue>(out var queue)) queue.ClearWaiting();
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
