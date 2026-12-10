using System;
using System.Collections.Generic;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Contract implemented by firearms that can be disassembled into materials (with optional lossless mode via precision tools).</summary>
public interface IDisassemblableFirearm : IItemComponent
{
    bool CanDisassemble(IGameItem tool, bool lossless);
    bool TryDisassemble(IGameItem tool, bool lossless);
}

/// <summary>Base firearm disassembly component triggered by screwdrivers (<see cref="ISalvageTarget"/>) and precision tools (<see cref="IDisassemblableFirearm"/>).</summary>
public class FirearmDisassembly : ItemComponent, IDisassemblableFirearm, ISalvageTarget
{
    private static readonly ResourceId ScrewdriverId = StockItem.Item("screwdriver");
    private readonly IItemFactory factory;

    public FirearmDisassembly(IItemFactory factory) =>
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));

    public static ResourceId RecipeIdFor(ResourceId firearmId) =>
        new(firearmId.Source, "firearm_disassembly", firearmId.Id);

    public bool CanSalvage(ResourceId toolId, IGameItem source) =>
        toolId.Equals(ScrewdriverId) && CanDisassemble(source, lossless: false);

    public bool TrySalvage(ResourceId toolId, IGameItem source) =>
        toolId.Equals(ScrewdriverId) && TryDisassemble(source, lossless: false);

    public bool CanDisassemble(IGameItem tool, bool lossless)
    {
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive || tool == null || tool.Lifecycle != ItemLifecycle.Alive)
            return false;
        var gunOwner = Owner.Components.Possession?.Owner as Player;
        if (gunOwner == null || !ReferenceEquals(tool.Components.Possession?.Owner, gunOwner)) return false;
        var session = SalvageContent.ShopHolder(Owner)?.Session ?? gunOwner.Inventory?.Session;
        return session != null;
    }

    public bool TryDisassemble(IGameItem tool, bool lossless)
    {
        if (!CanDisassemble(tool, lossless)) return false;
        var gun = Owner;
        gun.Runtime?.RequireMainThread();
        var gunOwner = (Player)gun.Components.Possession.Owner;
        var grid = SalvageContent.ShopHolder(gun);
        var session = grid?.Session ?? gunOwner.Inventory?.Session;
        if (session == null) return false;
        var yields = new List<(ResourceId ItemId, int Count)>();
        var registry = session.Catalog.Results.Get(BuiltInFlows.Items);
        var recipes = session.Catalog.Results.Get(BuiltInFlows.FirearmDisassemblyRecipes);
        FirearmDisassemblyRecipe match = null;
        if (!recipes.TryGet(RecipeIdFor(gun.Definition.Id), out match))
        {
            foreach (var entry in recipes)
                if (entry.FirearmId.Equals(gun.Definition.Id)) { match = entry; break; }
        }
        match?.ResolveYields.Value(gun, lossless, yields);

        var batch = new List<IGameItem>();
        using (ItemPossession.BeginTransfer())
        {
            try
            {
                for (int i = 0; i < yields.Count; i++)
                {
                    var (itemId, count) = yields[i];
                    if (count <= 0 || (registry != null && !registry.TryGet(itemId, out _))) continue;
                    for (int n = 0; n < count; n++)
                        batch.Add(factory.Create(itemId));
                }
            }
            catch
            {
                foreach (var created in batch) created.Destroy();
                throw;
            }

            if (gun.TryGet<IItemSockets>(out var sockets))
            {
                foreach (var socket in sockets.Sockets)
                    if (socket.Installed != null && socket.TryRemove(out var attachment) && attachment != null)
                        batch.Add(attachment);
            }
            gun.Destroy();
            if (session != null) session.RestoreItems(batch);
            else foreach (var item in batch) grid.RestoreDetached(item);
        }
        ItemSound.Play(tool, GameAudio.Ratchet);
        return true;
    }

    /// <summary>Returns the highest positive <see cref="IFirearmRefurbishBonus.RefurbishBonusPercent"/> owned in the active scene (never stacks).</summary>
    public static int GetSceneRefurbishBonus(IGameItem referenceItem)
    {
        if (referenceItem?.Components.Possession?.Owner is not Player player) return 0;
        var session = player.Inventory?.Session;
        int best = 0;
        if (session == null) return 0;
        if (session.IsOutside)
        {
            foreach (var item in EnumerateCarried(session))
                if (item.Lifecycle == ItemLifecycle.Alive && item.TryGet<IFirearmRefurbishBonus>(out var tool))
                    best = Math.Max(best, Math.Max(0, tool.RefurbishBonusPercent));
            return best;
        }
        foreach (var item in session.OwnedItems())
            if (item.Lifecycle == ItemLifecycle.Alive && item.TryGet<IFirearmRefurbishBonus>(out var tool))
                best = Math.Max(best, Math.Max(0, tool.RefurbishBonusPercent));
        return best;
    }

    private static IEnumerable<IGameItem> EnumerateCarried(ShopSession session)
    {
        foreach (var item in session.OutingItems())
            if (ReferenceEquals(item.Components.Possession?.Owner, session.Player))
                yield return item;
    }
}
