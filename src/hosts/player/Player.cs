using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Players;

public sealed class Player : StatefulComponentHost
{
    private readonly PlayerPropertyRegistry properties;
    private IItemFactory inventoryFactory;
    private PlayerEffectBinding runtimeEffects;
    public static ResourceId DefaultOwnerId { get; } = new(ResourceId.VanillaSource, "owner", "player");
    /// <summary>Persistent identity used when this player acquires an item.</summary>
    public ResourceId OwnerId { get; }
    /// <summary>Active holdings across personal and shop inventories, including nested items and equipment.</summary>
    public ItemPossession HeldItems { get; }
    /// <summary>Personal storage. Viewing another shop leaves this holder attached to its player.</summary>
    public ShopGrid Inventory { get; private set; }
    public PlayerCarryInventory Carry => Get<PlayerCarryInventory>();
    public event Action<Player> DayAdvanced;
    internal void AdvanceDay() => DayAdvanced?.Invoke(this);

    private bool changing, faulted, disposed, disposingComponents;
    public PlayerProperties Properties => Get<PlayerProperties>();
    public PlayerReputation Reputation => Get<PlayerReputation>();
    public ItemRuntimeContext Runtime { get; private set; }
    public bool IsMounted => Runtime != null && !changing && !faulted;

    private Player(PerkRegistry catalog, ResourceId ownerId)
    {
        if (ownerId.Kind != "owner") throw new ArgumentException("Expected an owner ID.", nameof(ownerId));
        OwnerId = ownerId;
        HeldItems = new ItemPossession(this);
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        if (!catalog.IsReady) throw new InvalidOperationException("Publish perk definitions before creating a player.");
        properties = catalog.OwnerProperties;
        Set(new PlayerProperties(this, properties));
    }

    internal static Player Assemble(PerkRegistry catalog, ResourceId ownerId, IEnumerable<ResourceId> startingPerks, Action<Player> assemble)
    {
        var player = new Player(catalog, ownerId);
        try
        {
            catalog.OwnerProperties.Initialize(player);
            var perks = catalog.CreatePlayerPerks.Value(player);
            if (!ReferenceEquals(perks?.Owner, player))
                throw new InvalidOperationException("The perk factory must return a collection for this player.");
            player.SetScoped(perks);
            if (startingPerks != null)
                foreach (var id in startingPerks) perks.TryAdd(id);
            catalog.OwnerProperties.Assemble(player);
            assemble?.Invoke(player);
            player.Get<PlayerPerks>().AttachPrepared();
            return player;
        }
        catch { player.Dispose(); throw; }
    }

    public static Player CreateNew(PerkRegistry catalog, IEnumerable<ResourceId> startingPerks = null)
        => CreateNew(catalog, DefaultOwnerId, startingPerks);

    public static Player CreateNew(PerkRegistry catalog, ResourceId ownerId, IEnumerable<ResourceId> startingPerks = null)
    {
        var player = Assemble(catalog, ownerId, startingPerks, null);
        try
        {
            player.changing = true;
            try { player.Get<PlayerPerks>().InitializeNew(); }
            finally { player.changing = false; }
            return player;
        }
        catch { player.Dispose(); throw; }
    }

    public static Player CreateNew(IRunContent content, int inventoryWidth = 24, int inventoryHeight = 10)
        => CreateNew(content, DefaultOwnerId, inventoryWidth, inventoryHeight);

    public static Player CreateNew(IRunContent content, ResourceId ownerId, int inventoryWidth = 24, int inventoryHeight = 10)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));
        var player = CreateNew(content.Perks, ownerId);
        player.GetOrCreateInventory(inventoryWidth, inventoryHeight, content.ItemFactory);
        return player;
    }

    public static Player Restore(IRunContent content, JObject data)
    {
        var player = Restore(content.Perks, data, content.ItemFactory);
        return player;
    }

    public static Player Restore(PerkRegistry catalog, JObject data, IItemFactory factory = null, Action<Player> assemble = null)
        => factory == null ? Restore(catalog, data, null, assemble, null) :
            factory.WithSharedReferences(snapshot => Restore(catalog, data, factory, assemble, snapshot));

    internal static Player Restore(PerkRegistry catalog, JObject data, IItemFactory factory, Action<Player> assemble, IItemFactory snapshot)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        var ownerId = data["ownerId"] switch
        {
            null => DefaultOwnerId,
            { Type: JTokenType.String } value => ResourceId.Parse((string)value),
            _ => throw new ArgumentException("Expected a player owner ID.", nameof(data))
        };
        long balance = PlayerWallet.ReadSavedBalance(data);
        IPlayerWallet initializedWallet = null;
        var alreadyRead = new Dictionary<string, IHostStateComponent>(StringComparer.Ordinal);
        var restored = Assemble(catalog, ownerId, PlayerPerks.ReadSelection(data), player =>
        {
            player.inventoryFactory = factory;
            assemble?.Invoke(player);
            player.ReadComponentState(data["components"], snapshot, alreadyRead);
            initializedWallet = player.GetPermanent<IPlayerWallet>();
            initializedWallet.SetBalance(balance);
            if (data["inventory"] != null)
            {
                if (data["inventory"] is not JObject inventory) throw new ArgumentException("Invalid player inventory.");
                player.GetOrCreateInventory(inventory.Value<int>("width"), inventory.Value<int>("height"), factory).Restore(snapshot, inventory);
            }
        });
        // Perk Attach can install additional permanent state during assembly.
        try
        {
            restored.ReadComponentState(data["components"], snapshot, alreadyRead);
            var finalWallet = restored.GetPermanent<IPlayerWallet>();
            if (!ReferenceEquals(initializedWallet, finalWallet)) finalWallet.SetBalance(balance);
            return restored;
        }
        catch { restored.Dispose(); throw; }
    }

    public JObject SaveData() => inventoryFactory == null ? SaveData(null) : inventoryFactory.WithSharedReferences(SaveData);
    internal JObject SaveData(IItemFactory snapshot)
    {
        RequireChange();
        var data = new JObject { ["ownerId"] = OwnerId.FullId, ["credits"] = GetPermanent<IPlayerWallet>().Balance };
        GetPermanent<PlayerPerks>().WriteSelection(data);
        WriteComponentState(data, snapshot);
        if (Inventory != null)
        {
            var inventory = Inventory.Save(snapshot);
            inventory["width"] = Inventory.Width;
            inventory["height"] = Inventory.Height;
            data["inventory"] = inventory;
        }
        return data;
    }

    public void Mount(ItemRuntimeContext context)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        context.RequireMainThread();
        RequireChange();
        if (Get<PlayerPerks>().IsPreparing) throw new InvalidOperationException("Finish assembling the player before mounting it.");
        if (ReferenceEquals(Runtime, context)) return;
        if (Runtime != null) throw new InvalidOperationException("Unmount the player before changing runtime.");
        Runtime = context;
        changing = true;
        try
        {
            runtimeEffects = new PlayerEffectBinding(this, context);
            try { properties.Mount(runtimeEffects); }
            finally { runtimeEffects.Seal(); }
        }
        catch (Exception bindError)
        {
            try { ReleaseRuntime(); }
            catch (Exception cleanupError) { throw new AggregateException(bindError, cleanupError); }
            throw;
        }
        finally { changing = false; }
    }

    public void Unmount()
    {
        RequireAccess();
        if (changing) throw new InvalidOperationException("Player runtime transitions cannot be reentered.");
        if (Runtime == null) return;
        changing = true;
        try { ReleaseRuntime(); }
        finally { changing = false; }
    }

    private void ReleaseRuntime()
    {
        // Retain the runtime and remaining bindings if a handle fails to release.
        faulted = true;
        runtimeEffects?.Release();
        runtimeEffects = null;
        Runtime = null;
        faulted = false;
    }

    protected override void RequireComponentChange()
    {
        base.RequireComponentChange();
        RequireAccess();
    }

    internal void RequireAccess()
    {
        if (disposed) throw new ObjectDisposedException(nameof(Player));
        Runtime?.RequireMainThread();
    }

    internal void RequireMounted()
    {
        RequireAccess();
        if (!IsMounted) throw new InvalidOperationException("Mount the player before applying gameplay effects.");
    }

    internal void DuringTransition(Action action)
    {
        RequireChange();
        changing = true;
        try { action(); }
        finally { changing = false; }
    }

    internal void MarkFaulted() => faulted = true;

    internal void RequireChange()
    {
        RequireAccess();
        if (changing || faulted) throw new InvalidOperationException("Finish or clean up the player binding transition first.");
    }

    internal bool HasItemFactory => inventoryFactory != null;

    internal ShopGrid GetOrCreateInventory(int width, int height, IItemFactory factory)
    {
        RequireChange();
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        if (inventoryFactory != null && !ReferenceEquals(inventoryFactory, factory))
            throw new InvalidOperationException("Player inventory belongs to a different content registry.");
        inventoryFactory = factory;
        Inventory ??= new ShopGrid(width, height, HeldItems);
        if (Inventory.Width != width || Inventory.Height != height)
            throw new InvalidOperationException("The player's storage already has a different layout.");
        return Inventory;
    }

    public override void Dispose()
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        if (disposed || disposingComponents) return;
        Unmount();
        changing = true;
        try
        {
            if (TryGet<PlayerPerks>(out var perks)) perks.DetachAll();
        }
        catch { faulted = true; throw; }
        finally { changing = false; }
        Inventory?.DestroyContents();
        disposingComponents = changing = true;
        try { base.Dispose(); }
        finally
        {
            disposed = true;
            disposingComponents = changing = false;
            HeldItems.Close();
        }
    }
}
