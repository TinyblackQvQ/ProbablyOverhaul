using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Players;

internal enum WoundRecovery { Stabilized, Healed, MobilityRegained, Healing, MobilityLost, MajorWorsening, MinorWorsening }

public sealed class Player : StatefulComponentHost
{
    private readonly PerkRegistry catalog;
    private readonly List<PerkDefinition> perks = new List<PerkDefinition>();
    private readonly List<PerkBinding> bindings = new List<PerkBinding>();
    private IItemFactory inventoryFactory;
    /// <summary>Actual title across personal and shop inventories, including nested items and equipment.</summary>
    public ItemPossession HeldItems { get; }
    /// <summary>Personal storage. Viewing another shop leaves this holder attached to its player.</summary>
    public ShopGrid Inventory { get; private set; }
    public ShopGrid ShopStorage => Inventory;
    public PlayerCarryInventory Carry => Get<PlayerCarryInventory>();
    public long AnimalsButchered { get; private set; }
    internal void RecordAnimalButchered()
    {
        RequireAccess();
        if (AnimalsButchered < long.MaxValue) AnimalsButchered++;
    }
    public long Credits { get; private set; } = 600;
    public event Action<Player> DayAdvanced;
    internal void AdvanceDay() => DayAdvanced?.Invoke(this);

    public int WoundState { get; private set; }
    public bool WoundStable { get; private set; } = true;

    internal WoundRecovery? RecoverOvernight(Random random)
    {
        if (WoundState == 0) return null;
        int before = WoundState;
        if (before > 10)
        {
            if (!WoundStable) { SetWoundState(9, true); return WoundRecovery.Stabilized; }
            before = 10;
        }
        if (WoundStable)
        {
            SetWoundState(Math.Max(0, before - 4), true);
            return WoundState == 0 ? WoundRecovery.Healed : before > 5 && WoundState <= 5
                ? WoundRecovery.MobilityRegained : WoundRecovery.Healing;
        }
        if (random.Next(100) < 10)
        {
            SetWoundState(before + 1, false);
            return WoundState == 6 ? WoundRecovery.MobilityLost :
                WoundState > 6 ? WoundRecovery.MajorWorsening : WoundRecovery.MinorWorsening;
        }
        if (random.Next(100) >= 50) return null;
        SetWoundState(before, true);
        return WoundRecovery.Stabilized;
    }
    public void SetWoundState(int value) => SetWoundState(value, value > WoundState ? false : WoundStable);
    public void SetWoundState(int value, bool stable)
    {
        RequireAccess();
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        WoundState = value;
        WoundStable = value == 0 || stable;
    }
    private bool preparingPerks = true;
    private bool changing, faulted, disposed;
    public IReadOnlyList<PerkDefinition> Perks { get; }
    public PlayerProperties Properties => Get<PlayerProperties>();
    public PlayerReputation Reputation { get; }
    public ItemRuntimeContext Runtime { get; private set; }
    public bool IsMounted => Runtime != null && !changing && !faulted;

    private Player(PerkRegistry catalog)
    {
        HeldItems = new ItemPossession(this);
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        if (!catalog.IsReady) throw new InvalidOperationException("Publish perk definitions before creating a player.");
        Set(new PlayerProperties(this, catalog.OwnerProperties));
        Set(new StoryFlags());
        Set(new PlayerCarryInventory(this));
        Set(new PlayerOuting());
        Set<ITradeAbility>(new PlayerTrade(this));
        Perks = perks.AsReadOnly();
        Reputation = new PlayerReputation(this);
    }

    internal static Player Assemble(PerkRegistry catalog, IEnumerable<ResourceId> startingPerks, Action<Player> assemble)
    {
        var player = new Player(catalog);
        try
        {
            if (startingPerks != null)
                foreach (var id in startingPerks) player.TryAddPerk(id);
            catalog.OwnerProperties.Assemble(player);
            assemble?.Invoke(player);
            player.AttachPreparedPerks();
            return player;
        }
        catch { player.Dispose(); throw; }
    }

    private void AttachPreparedPerks()
    {
        preparingPerks = false;
        changing = true;
        int index = 0;
        try
        {
            for (; index < perks.Count; index++) perks[index].Attach(this);
        }
        catch
        {
            // Dispose releases every attempted attachment, including the one that failed.
            perks.RemoveRange(index + 1, perks.Count - index - 1);
            throw;
        }
        finally { changing = false; }
    }

    public static Player CreateNew(PerkRegistry catalog, IEnumerable<ResourceId> startingPerks = null)
    {
        var player = Assemble(catalog, startingPerks, null);
        try
        {
            player.changing = true;
            try { foreach (var perk in player.perks) perk.InitializeNew(player); }
            finally { player.changing = false; }
            return player;
        }
        catch { player.Dispose(); throw; }
    }

    public static Player CreateNew(ContentRegistration content, int inventoryWidth = 24, int inventoryHeight = 10)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));
        var player = CreateNew(content.Perks);
        player.Reputation.Definitions = content.Shop.Factions;
        player.GetShopStorage(inventoryWidth, inventoryHeight, content.ItemFactory);
        return player;
    }

    public static Player Restore(ContentRegistration content, JObject data)
    {
        var player = Restore(content.Perks, data, content.ItemFactory);
        player.Reputation.Definitions = content.Shop.Factions;
        return player;
    }

    public static Player Restore(PerkRegistry catalog, JObject data, IItemFactory factory = null, Action<Player> assemble = null)
        => factory == null ? Restore(catalog, data, null, assemble, null) :
            factory.WithSharedReferences(snapshot => Restore(catalog, data, factory, assemble, snapshot));

    internal static Player Restore(PerkRegistry catalog, JObject data, IItemFactory factory, Action<Player> assemble, IItemFactory snapshot)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (!(data["perks"] is JArray ids) || !(data["reputation"] is JObject reputation))
            throw new ArgumentException("A player snapshot requires perks and reputation.", nameof(data));
        IEnumerable<ResourceId> ReadIds()
        {
            foreach (var id in ids)
            {
                if (id.Type != JTokenType.String) throw new ArgumentException("Expected a perk resource ID.", nameof(data));
                yield return ResourceId.Parse(id.Value<string>());
            }
        }
        Dictionary<string, IHostStateComponent> alreadyRead = null;
        var restored = Assemble(catalog, ReadIds(), player =>
        {
            player.inventoryFactory = factory;
            assemble?.Invoke(player);
            if (player.perks.Count != 0) alreadyRead = new(StringComparer.Ordinal);
            player.ReadComponentState(data["components"], snapshot, alreadyRead);
            player.Reputation.ReadData(reputation);
            player.AnimalsButchered = Math.Max(0, data.Value<long?>("animalsButchered") ?? 0);
            player.SetCredits(data.Value<long?>("credits") ?? 600);
            player.SetWoundState(data.Value<int?>("woundState") ?? 0, data.Value<bool?>("woundStable") ?? true);
            if (data["inventory"] != null)
            {
                if (data["inventory"] is not JObject inventory) throw new ArgumentException("Invalid player inventory.");
                player.GetShopStorage(inventory.Value<int>("width"), inventory.Value<int>("height"), factory).Restore(snapshot, inventory);
            }
        });
        // Perk Attach can install additional permanent state during assembly.
        try
        {
            if (alreadyRead != null) restored.ReadComponentState(data["components"], snapshot, alreadyRead);
            return restored;
        }
        catch { restored.Dispose(); throw; }
    }

    public JObject SaveData() => inventoryFactory == null ? SaveData(null) : inventoryFactory.WithSharedReferences(SaveData);
    internal JObject SaveData(IItemFactory snapshot)
    {
        RequireChange();
        var ids = new JArray();
        foreach (var perk in perks) ids.Add(perk.Id.FullId);
        var data = new JObject { ["perks"] = ids, ["reputation"] = Reputation.SaveData(), ["credits"] = Credits,
            ["animalsButchered"] = AnimalsButchered, ["woundState"] = WoundState, ["woundStable"] = WoundStable };
        WriteComponentState(data, snapshot);
        if (ShopStorage != null)
        {
            var inventory = ShopStorage.Save(snapshot);
            inventory["width"] = ShopStorage.Width;
            inventory["height"] = ShopStorage.Height;
            data["inventory"] = inventory;
        }
        return data;
    }

    public void AddCredits(long amount) => SetCredits(checked(Credits + amount));

    internal void SetCredits(long amount)
    {
        RequireAccess();
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        Credits = amount;
    }

    /// <summary>Adds ownership. New-game effects execute separately during CreateNew.</summary>
    public bool TryAddPerk(ResourceId id)
    {
        RequireChange();
        if (IndexOf(id) >= 0) return false;
        var perk = catalog.Get(id);
        int firstBinding = bindings.Count;
        perks.Add(perk);
        if (preparingPerks) return true;
        changing = true;
        try
        {
            perk.Attach(this);
            Bind(perk);
        }
        catch (Exception bindError)
        {
            try
            {
                if (bindings.Count > firstBinding) ReleaseAt(firstBinding);
                perk.Detach(this);
                perks.RemoveAt(perks.Count - 1);
            }
            catch (Exception cleanupError) { faulted = true; throw new AggregateException(bindError, cleanupError); }
            throw;
        }
        finally { changing = false; }
        return true;
    }

    public bool TryRemovePerk(ResourceId id)
    {
        RequireChange();
        int ownedIndex = IndexOf(id);
        if (ownedIndex < 0) return false;
        var perk = perks[ownedIndex];
        changing = true;
        try
        {
            for (int i = 0; i < bindings.Count; i++)
                if (ReferenceEquals(bindings[i].Definition, perk)) { ReleaseAt(i); break; }
            if (!preparingPerks) perk.Detach(this);
            perks.RemoveAt(ownedIndex);
        }
        catch { faulted = true; throw; }
        finally { changing = false; }
        return true;
    }

    private int IndexOf(ResourceId id)
    {
        for (int i = 0; i < perks.Count; i++) if (perks[i].Id.Equals(id)) return i;
        return -1;
    }

    public void Mount(ItemRuntimeContext context)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        context.RequireMainThread();
        RequireChange();
        if (preparingPerks) throw new InvalidOperationException("Finish assembling the player before mounting it.");
        if (ReferenceEquals(Runtime, context)) return;
        if (Runtime != null) throw new InvalidOperationException("Unmount the player before changing runtime.");
        Runtime = context;
        changing = true;
        try
        {
            foreach (var perk in perks) Bind(perk);
            Carry.Mount(context);
            Get<PlayerOuting>().Ground?.Mount(context);
            Reputation.Mount();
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

    private void Bind(PerkDefinition perk)
    {
        if (Runtime == null || !perk.HasRuntimeEffects) return;
        var binding = new PerkBinding(perk, this, Runtime);
        bindings.Add(binding);
        try { perk.BindEffects(binding); }
        finally { binding.Seal(); }
    }

    private void ReleaseAt(int index)
    {
        bindings[index].Release();
        bindings.RemoveAt(index);
    }

    private void ReleaseRuntime()
    {
        // Retain the runtime and remaining bindings if a handle fails to release.
        faulted = true;
        if (TryGet<PlayerOuting>(out var outing)) outing.Ground?.Unmount();
        if (TryGet<PlayerCarryInventory>(out var carry)) carry.Unmount();
        Reputation.Unmount();
        while (bindings.Count != 0) ReleaseAt(bindings.Count - 1);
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

    private void RequireChange()
    {
        RequireAccess();
        if (changing || faulted) throw new InvalidOperationException("Finish or clean up the player binding transition first.");
    }

    internal bool HasItemFactory => inventoryFactory != null;

    internal ShopGrid GetShopStorage(int width, int height, IItemFactory factory)
    {
        RequireChange();
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        if (inventoryFactory != null && !ReferenceEquals(inventoryFactory, factory))
            throw new InvalidOperationException("Player inventory belongs to a different content registry.");
        inventoryFactory = factory;
        Inventory ??= new ShopGrid(width, height, HeldItems);
        if (ShopStorage.Width != width || ShopStorage.Height != height)
            throw new InvalidOperationException("The player's storage already has a different layout.");
        return ShopStorage;
    }

    public override void Dispose()
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        if (disposed) return;
        Unmount();
        changing = true;
        try
        {
            while (perks.Count != 0)
            {
                int index = perks.Count - 1;
                if (!preparingPerks) perks[index].Detach(this);
                perks.RemoveAt(index);
            }
        }
        catch { faulted = true; throw; }
        finally { changing = false; }
        ShopStorage?.DestroyContents();
        disposed = true;
        try { base.Dispose(); }
        finally { HeldItems.Close(); }
    }
}
