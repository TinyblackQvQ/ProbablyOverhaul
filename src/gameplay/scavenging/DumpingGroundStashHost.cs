using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Scavenging;

/// <summary>Per-shop persistence and arrival/parking coordinator for the dumping ground hidden stash (101-rev2).</summary>
public class DumpingGroundStashHost : IHostStateComponent, IHostComponentLifetime
{
    public static readonly ResourceId State = new(ResourceId.VanillaSource, "component", "dumping_ground_stash");
    public static int ParkedGridWidth { get; } = 12;
    public static int ParkedGridHeight { get; } = 9;

    private readonly ShopSession shop;
    private readonly HiddenStashTexts texts;
    private ShopGrid parkedGrid;
    private ItemRuntimeContext mountedRuntime;

    public bool Found { get; private set; }
    public int FailedSearches { get; private set; }
    public bool HasParkedStash => FindStash(parkedGrid) != null;
    public ResourceId StateId => State;

    public DumpingGroundStashHost(ShopSession shop, HiddenStashTexts texts)
    {
        this.shop = shop ?? throw new ArgumentNullException(nameof(shop));
        this.texts = texts ?? throw new ArgumentNullException(nameof(texts));
        parkedGrid = CreateParkedGrid(shop);
        SyncRuntime();
        shop.CollectingNightItems += VisitNightItems;
        shop.CollectingStoredPlayerItems += VisitNightItems;
        shop.FixedStep += OnFixedStep;
        shop.AbortingOutingVisit += OnAbortingOutingVisit;
    }

    private static ShopGrid CreateParkedGrid(ShopSession shop)
    {
        var grid = new ShopGrid(ParkedGridWidth, ParkedGridHeight);
        grid.SetTemperatureScope(shop.Temperatures);
        return grid;
    }

    private void OnFixedStep(double elapsedSeconds)
    {
        SyncRuntime();
        parkedGrid.OnFixedUpdate(elapsedSeconds);
    }

    private void OnAbortingOutingVisit(ShopSession _) => Park();

    public static void HandleArrive(ShopSession shop)
    {
        if (shop != null && shop.TryGet<DumpingGroundStashHost>(out var host))
            host.OnArrive();
    }

    public static void HandleLeave(ShopSession shop)
    {
        if (shop != null && shop.TryGet<DumpingGroundStashHost>(out var host))
            host.Park();
    }

    public static bool HandleSearchCompleted(ShopSession shop, Random random) =>
        shop != null && random != null && shop.TryGet<DumpingGroundStashHost>(out var host) && host.TryRollDiscovery(random);

    public IGameItem FindActiveStash() => FindStash(shop.OutingGround) ?? FindStash(parkedGrid);

    public void OnArrive()
    {
        SyncRuntime();
        var ground = shop.OutingGround;
        if (!Found || ground == null) return;
        var onGround = FindStash(ground);
        if (onGround != null)
        {
            BindShop(onGround, shop);
            return;
        }
        using var transfer = ItemPossession.BeginTransfer();
        var stash = ExportStash(parkedGrid) ?? shop.ItemFactory.Create(HiddenStashContent.ItemId);
        BindShop(stash, shop);
        if (!TryPlaceInBottomRight(ground, stash, force: true))
        {
            BindShop(stash, null);
            if (!PlaceParked(stash)) stash.Destroy();
        }
    }

    public void Park()
    {
        SyncRuntime();
        var ground = shop.OutingGround;
        if (ground == null) return;
        using var transfer = ItemPossession.BeginTransfer();
        var stash = ExportStash(ground);
        if (stash == null) return;
        BindShop(stash, null);
        if (!PlaceParked(stash))
        {
            TryPlaceInBottomRight(ground, stash, force: true);
            BindShop(stash, shop);
        }
    }

    public bool TryRollDiscovery(Random random)
    {
        if (random == null) throw new ArgumentNullException(nameof(random));
        var ground = shop.OutingGround;
        if (Found || ground == null) return false;
        SyncRuntime();
        var policy = HiddenStashPolicyDefinition.Resolve(shop);
        double chance = policy?.ComputeDiscoveryChance.Value(shop) ?? 0;
        if (chance <= 0 || random.NextDouble() * 100.0 >= chance)
        {
            FailedSearches++;
            return false;
        }

        using var transfer = ItemPossession.BeginTransfer();
        var stash = shop.ItemFactory.Create(HiddenStashContent.ItemId);
        bool placed = false;
        try
        {
            placed = TryPlaceInBottomRight(ground, stash, force: false);
            if (!placed) return false;
            Found = true;
            BindShop(stash, shop);
            shop.Announce(texts.FoundNotice, GameAudio.MechanicalClick);
            return true;
        }
        finally
        {
            if (!placed && stash.Lifecycle == ItemLifecycle.Alive && !stash.IsHeld())
                stash.Destroy();
        }
    }

    public IEnumerable<IGameItem> EnumerateParkedItems()
    {
        foreach (var placed in parkedGrid.Placed)
            yield return placed.Item;
    }

    public IEnumerable<IGameItem> EnumerateParkedItemsRecursive(bool includeActiveOutingStash = false)
    {
        var stack = new Stack<IGameItem>();
        foreach (var placed in parkedGrid.Placed)
            stack.Push(placed.Item);
        if (includeActiveOutingStash && shop.OutingGround != null && FindStash(shop.OutingGround) is { } activeStash)
            stack.Push(activeStash);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            yield return current;
            if (current.Components.Contents?.PhysicalChildren is { } children)
                foreach (var child in children)
                    stack.Push(child);
        }
    }

    public static bool OwnsItemIncludingParkedStash(ShopSession shop, ResourceId itemId)
    {
        if (shop == null) return false;
        if (shop.Catalog.Results.Get(Content.BuiltInFlows.Items).TryGet(itemId, out var def) &&
            shop.Player.HeldItems.Count(def) > 0)
            return true;
        bool found = false;
        shop.CollectStoredPlayerItems(item => found |= item.Definition.Id.Equals(itemId));
        return found;
    }

    private void VisitNightItems(Action<IGameItem> visit)
    {
        SyncRuntime();
        bool yielded = false;
        foreach (var placed in parkedGrid.Placed)
        {
            visit(placed.Item);
            if (placed.Item.Definition.Id.Equals(HiddenStashContent.ItemId))
                yielded = true;
        }
        if (!yielded && shop.OutingGround != null)
        {
            var onGround = FindStash(shop.OutingGround);
            if (onGround != null) visit(onGround);
        }
    }

    private void SyncRuntime()
    {
        var current = shop.Runtime;
        if (ReferenceEquals(mountedRuntime, current)) return;
        if (mountedRuntime != null) parkedGrid.Unmount();
        mountedRuntime = current;
        if (mountedRuntime != null) parkedGrid.Mount(mountedRuntime);
    }

    private static IGameItem FindStash(ShopGrid grid)
    {
        if (grid == null) return null;
        foreach (var placed in grid.Placed)
            if (placed.Item.Definition.Id.Equals(HiddenStashContent.ItemId) && placed.Item.TryGet<IPersistentOutingStashItem>(out _))
                return placed.Item;
        return null;
    }

    private static void BindShop(IGameItem stash, ShopSession target)
    {
        if (stash.TryGet<HiddenStashContainer>(out var container))
            container.SetActiveShop(target);
    }

    private static IGameItem ExportStash(ShopGrid grid)
    {
        var stash = FindStash(grid);
        if (stash == null) return null;
        stash.TryGet<HiddenStashContainer>(out var container);
        container?.SetSystemRelocate(true);
        try { return grid.Export(stash) ? stash : null; }
        finally { container?.SetSystemRelocate(false); }
    }

    private bool PlaceParked(IGameItem stash)
    {
        stash.TryGet<HiddenStashContainer>(out var container);
        container?.SetSystemRelocate(true);
        try { return parkedGrid.PlaceInFirstSpace(stash); }
        finally { container?.SetSystemRelocate(false); }
    }

    private static bool TryPlaceInBottomRight(ShopGrid ground, IGameItem stash, bool force)
    {
        stash.TryGet<HiddenStashContainer>(out var container);
        container?.SetSystemRelocate(true);
        try
        {
            if (stash.Shape.Flip is { Flipped: true } flip) flip.Flipped = false;
            if (stash.Shape.Rotation != 0) stash.Shape.Rotation = 0;
            int width = stash.Shape.Grid.GetWidth(0);
            int height = stash.Shape.Grid.GetHeight(0);
            int tx = ground.Width - width;
            int ty = ground.Height - height;
            if (tx < 0 || ty < 0) return false;

            var displaced = new List<(IGameItem Item, int X, int Y, int Rotation, bool Flipped)>();
            var seen = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
            for (int dy = 0; dy < height; dy++)
            {
                for (int dx = 0; dx < width; dx++)
                {
                    if (!stash.Shape.Grid.Contains(dx, dy, 0)) continue;
                    var occupant = ground.GetItem(tx + dx, ty + dy);
                    if (occupant == null || ReferenceEquals(occupant, stash) || !seen.Add(occupant)) continue;
                    if (!ShopGrid.CanLift(occupant)) return false;
                    var pos = ground.Position(occupant);
                    displaced.Add((occupant, pos.OriginIndex % ground.Width, pos.OriginIndex / ground.Width,
                        occupant.Shape.Rotation, occupant.Shape.Flip?.Flipped == true));
                }
            }

            if (displaced.Count == 0) return ground.Place(stash, tx, ty);

            for (int i = 0; i < displaced.Count; i++)
                if (!ground.Export(displaced[i].Item))
                {
                    RestoreDisplaced(ground, displaced, i);
                    return false;
                }

            if (!ground.Place(stash, tx, ty))
            {
                RestoreDisplaced(ground, displaced, displaced.Count);
                return false;
            }

            var overflow = force ? new List<IGameItem>() : null;
            for (int i = 0; i < displaced.Count; i++)
            {
                var item = displaced[i].Item;
                if (ground.PlaceInFirstSpace(item)) continue;
                if (!force)
                {
                    ground.Export(stash);
                    for (int j = 0; j < i; j++) ground.Export(displaced[j].Item);
                    RestoreDisplaced(ground, displaced, displaced.Count);
                    return false;
                }
                overflow.Add(item);
            }

            if (overflow != null)
                for (int i = 0; i < overflow.Count; i++)
                    ground.RestoreDetached(overflow[i]);
            return true;
        }
        finally
        {
            container?.SetSystemRelocate(false);
        }
    }

    private static void RestoreDisplaced(ShopGrid ground, List<(IGameItem Item, int X, int Y, int Rotation, bool Flipped)> displaced, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var entry = displaced[i];
            if (entry.Item.Shape.Flip != null) entry.Item.Shape.Flip.Flipped = entry.Flipped;
            entry.Item.Shape.Rotation = entry.Rotation;
            if (!ground.Place(entry.Item, entry.X, entry.Y)) ground.RestoreDetached(entry.Item);
        }
    }

    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        if (!Found && FailedSearches == 0 && parkedGrid.IsEmpty) return null;
        var data = new JObject { ["found"] = Found };
        if (FailedSearches > 0) data["failedSearches"] = FailedSearches;
        if (!parkedGrid.IsEmpty) data["parked"] = parkedGrid.Save(factory);
        return data;
    }

    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        if (data?["found"]?.Type != JTokenType.Boolean)
            throw new ArgumentException("Invalid dumping ground stash state.");
        var failedToken = data["failedSearches"];
        int nextFailed = 0;
        if (failedToken != null && failedToken.Type != JTokenType.Null)
        {
            if (failedToken.Type != JTokenType.Integer || failedToken.Value<long>() is < 0 or > int.MaxValue)
                throw new ArgumentException("Invalid dumping ground stash failedSearches count.");
            nextFailed = failedToken.Value<int>();
        }
        var parkedToken = data["parked"];
        if (parkedToken != null && parkedToken.Type != JTokenType.Null && parkedToken.Type != JTokenType.Object)
            throw new ArgumentException("Invalid parked hidden stash grid.");

        bool nextFound = (bool)data["found"];
        var staged = CreateParkedGrid(shop);
        try
        {
            if (parkedToken is JObject parkedData)
                staged.Restore(factory, parkedData);
        }
        catch
        {
            staged.DestroyContents();
            throw;
        }

        var previous = parkedGrid;
        if (mountedRuntime != null) previous.Unmount();
        parkedGrid = staged;
        mountedRuntime = null;
        Found = nextFound;
        FailedSearches = nextFailed;
        previous.DestroyContents();
        SyncRuntime();
        if (shop.OutingGround != null && FindStash(shop.OutingGround) is { } onGround)
            BindShop(onGround, shop);
    }

    void IHostComponentLifetime.OnRemoved()
    {
        shop.CollectingNightItems -= VisitNightItems;
        shop.CollectingStoredPlayerItems -= VisitNightItems;
        shop.FixedStep -= OnFixedStep;
        shop.AbortingOutingVisit -= OnAbortingOutingVisit;
        if (mountedRuntime != null)
        {
            parkedGrid.Unmount();
            mountedRuntime = null;
        }
        parkedGrid.DestroyContents();
    }
}
