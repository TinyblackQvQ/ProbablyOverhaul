using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Reloading;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>Opt a registered faction into gun orders and supply its visitor identity, including a speaker and portrait.</summary>
public class GunOrderFactionDefinition : FunctionDefinition
{
    public HandlerSlot<Action<ShopSession, ShopVisit>> ApplyIdentity { get; }

    public GunOrderFactionDefinition(ResourceId faction, Action<ShopSession, ShopVisit> applyIdentity) : base(faction)
    {
        if (faction.Kind != "faction") throw new ArgumentException("Expected a faction ID.", nameof(faction));
        ApplyIdentity = DefineFunction(applyIdentity ?? throw new ArgumentNullException(nameof(applyIdentity)), nameof(ApplyIdentity));
    }
}

/// <summary>Registers an auxiliary cartridge family provided by an installed firearm attachment (e.g., <c>gl</c> → 25mm launcher).</summary>
public class GunModCaliberDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId ModItemId { get; }
    public ResourceId CartridgeFamilyId { get; }

    public GunModCaliberDefinition(ResourceId id, ResourceId modItemId, ResourceId cartridgeFamilyId)
    {
        Id = id;
        ModItemId = modItemId;
        CartridgeFamilyId = cartridgeFamilyId;
    }
}

/// <summary>Registers a printer chip eligible to appear on item-reward gun order stock.</summary>
public class GunOrderRewardChipDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId ChipItemId { get; }
    public bool RequiresAmmoReloading { get; }

    public GunOrderRewardChipDefinition(ResourceId id, ResourceId chipItemId, bool requiresAmmoReloading = false)
    {
        Id = id;
        ChipItemId = chipItemId;
        RequiresAmmoReloading = requiresAmmoReloading;
    }
}

/// <summary>Registers a weighted bulk material offered as part of item-reward gun order stock.</summary>
public class GunOrderBulkGoodDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId ItemId { get; }
    public int Weight { get; }
    public bool RequiresAmmoReloading { get; }

    public GunOrderBulkGoodDefinition(ResourceId id, ResourceId itemId, int weight, bool requiresAmmoReloading = false)
    {
        if (weight <= 0) throw new ArgumentOutOfRangeException(nameof(weight));
        Id = id;
        ItemId = itemId;
        Weight = weight;
        RequiresAmmoReloading = requiresAmmoReloading;
    }
}

/// <summary>Registers a firearm into a gun-order tier (for ownership checks and optional weighted service-order selection).</summary>
public class GunOrderRegisteredGunDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId GunItemId { get; }
    public int Tier { get; }
    public int ServiceWeight { get; }

    public GunOrderRegisteredGunDefinition(ResourceId id, ResourceId gunItemId, int tier, int serviceWeight = 0)
    {
        Id = id;
        GunItemId = gunItemId;
        Tier = Math.Clamp(tier, 1, 3);
        ServiceWeight = Math.Max(0, serviceWeight);
    }
}

/// <summary>Flow-driven item-reward stock generation, unowned chip rolling, allowance conversion, and mod-caliber helpers for gun orders.</summary>
public static class GunOrderItemReward
{
    public static int ItemRewardChance { get; } = 15;
    public static int ItemRewardPercent { get; } = 115;
    public static int ItemRewardStockPercent { get; } = 150;
    public static int FactionOrderChance { get; } = 15;
    public static int FactionDiscountPercent { get; } = 25;
    public static int PrecisionToolChance { get; } = 10;
    public static int PrecisionToolAdvChance { get; } = 4;
    public static int PrinterChipChance { get; } = 15;
    public static int MaxItemsPerFill { get; } = 150;
    public static int MaxPlacementFailures { get; } = 5;

    private static readonly int[] TierGunValues = { 0, 100, 220, 450 };

    public static IReadOnlyList<ResourceId> OrderFactions { get; } = Array.AsReadOnly(new[]
    {
        FactionRanks.Market,
        FactionRanks.Revolution,
        FactionRanks.Security
    });

    public static IReadOnlyList<string> DefaultGunsmithChipIds { get; } = Array.AsReadOnly(new[]
    {
        "printer_chip_pistol", "printer_chip_pistol_double", "printer_chip_22_mag", "printer_chip_22_mag_ext",
        "printer_chip_22_mag_high", "printer_chip_10_mag", "printer_chip_10_mag_ext", "printer_chip_10_mag_high",
        "printer_chip_handmade_pistol_frame", "printer_chip_heavy_handmade_pistol_frame", "printer_chip_gun_part",
        "printer_chip_rds", "printer_chip_laser_sight", "printer_chip_silencer", "printer_chip_double_barrel_stock",
        "printer_chip_double_barrel_pistol_grip", "printer_chip_grip_express", "printer_chip_scope_compact",
        "printer_chip_scope_variable", "printer_chip_sight_ar_reflex", "printer_chip_double_barrel_shotgun",
        "printer_chip_stinger_smg_frame", "printer_chip_decker_smg_frame", "printer_chip_barrel"
    });

    public static int TierGunValue(int tier) => TierGunValues[Math.Clamp(tier, 1, 3)];

    public static long ToItemReward(long credits) =>
        credits <= 0 ? 0 : (long)Math.Clamp(Math.Round(credits * (double)ItemRewardPercent / 100.0, MidpointRounding.ToEven), 0, long.MaxValue);

    public static long ApplyFactionDiscount(long amount, bool accepted) =>
        !accepted || amount <= 0 ? Math.Max(0, amount) :
        (long)Math.Clamp(Math.Round(amount * (double)(100 - FactionDiscountPercent) / 100.0, MidpointRounding.ToEven), 0, long.MaxValue);

    public static int ComputeFactionReputation(long fullRewardLines, bool accepted) =>
        !accepted ? 0 : Math.Max(1, (int)Math.Round(fullRewardLines / 100.0, MidpointRounding.ToEven));

    /// <summary>Base unit value including contained items, without retail markup or active market events.</summary>
    public static long GetGoodsValue(IGameItem item)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return 0;
        decimal total = Math.Max(0, item.UnitValue);
        if (item.TryGet<ITradeContents>(out var contents))
            foreach (var child in contents.ContainedItems)
                total += GetGoodsValue(child);
        return (long)Math.Clamp(total, 0, long.MaxValue);
    }

    public static bool HasFaction(ShopSession shop, ResourceId factionId)
    {
        var factions = shop?.Catalog?.Factions;
        if (factions == null) return false;
        for (int i = 0; i < factions.Count; i++)
            if (factions[i].Id.Equals(factionId)) return true;
        return false;
    }

    public static ResourceId? RollOrderFaction(ShopSession shop) => RollOrderFaction(shop, GameplayRandom.Current);

    public static ResourceId? RollOrderFaction(ShopSession shop, Random random)
    {
        if (random == null) throw new ArgumentNullException(nameof(random));
        if (shop == null || random.Next(100) >= FactionOrderChance) return null;
        var valid = new List<ResourceId>();
        foreach (var entry in shop.Catalog.Results.Get(BuiltInFlows.GunOrderFactions))
            if (HasFaction(shop, entry.Id)) valid.Add(entry.Id);
        return valid.Count == 0 ? null : valid[random.Next(valid.Count)];
    }

    public static List<GunOrderBulkGoodDefinition> ActiveBulkGoods(ShopSession shop)
    {
        var result = new List<GunOrderBulkGoodDefinition>();
        if (shop == null) return result;
        bool reloadUnlocked = ReloadNetworkContent.IsUnlocked(shop);
        var entries = shop.Catalog.Results.Get(BuiltInFlows.GunOrderBulkGoods);
        foreach (var entry in entries)
            if (entry.Weight > 0 && (!entry.RequiresAmmoReloading || reloadUnlocked))
                result.Add(entry);
        return result;
    }

    public static ResourceId? PickUnownedChip(ShopSession shop)
    {
        if (shop == null) return null;
        bool reloadUnlocked = ReloadNetworkContent.IsUnlocked(shop);
        var items = shop.Catalog.Results.Get(BuiltInFlows.Items);
        var candidates = new List<ResourceId>();
        var seen = new HashSet<ResourceId>();
        foreach (var entry in shop.Catalog.Results.Get(BuiltInFlows.GunOrderRewardChips))
        {
            if (entry.RequiresAmmoReloading && !reloadUnlocked) continue;
            if (seen.Add(entry.ChipItemId) && items.TryGet(entry.ChipItemId, out _))
                candidates.Add(entry.ChipItemId);
        }
        var owned = new HashSet<ResourceId>();
        foreach (var ownedItem in shop.OwnedItems())
        {
            owned.Add(ownedItem.Definition.Id);
            if (ownedItem.TryGet<IProgrammablePrintChip>(out var programmable))
            {
                var memory = programmable.Memory;
                for (int i = 0; i < memory.Count; i++)
                    owned.Add(memory[i]);
            }
        }
        candidates.RemoveAll(id => owned.Contains(id));
        if (candidates.Count == 0) return null;
        return candidates[GameplayRandom.Current.Next(candidates.Count)];
    }

    public static long PlaceRewardItem(ShopSession shop, ResourceId itemId)
    {
        if (shop == null || !shop.Catalog.Results.Get(BuiltInFlows.Items).TryGet(itemId, out _)) return 0;
        var item = shop.ItemFactory.Create(itemId);
        long value = GetGoodsValue(item);
        if (!shop.TryPlacePagedCustomerProperty(item))
        {
            item.Destroy();
            return 0;
        }
        OrderRewardStock.For(shop.CurrentVisit).Track(item);
        return value;
    }

    public static void AddBulk(ShopSession shop, long targetValue)
    {
        if (shop == null || targetValue <= 0) return;
        var pool = ActiveBulkGoods(shop);
        if (pool.Count == 0) return;
        long totalWeight = 0;
        for (int i = 0; i < pool.Count; i++) totalWeight += pool[i].Weight;
        if (totalWeight <= 0) return;
        var rng = GameplayRandom.Current;
        long placedValue = 0;
        int failures = 0;
        for (int i = 0; i < MaxItemsPerFill && placedValue < targetValue && failures < MaxPlacementFailures; i++)
        {
            long roll = totalWeight <= int.MaxValue ? rng.Next((int)totalWeight) : (long)(rng.NextDouble() * totalWeight);
            long cumulative = 0;
            ResourceId chosen = pool[pool.Count - 1].ItemId;
            for (int j = 0; j < pool.Count; j++)
            {
                cumulative += pool[j].Weight;
                if (roll < cumulative) { chosen = pool[j].ItemId; break; }
            }
            long value = PlaceRewardItem(shop, chosen);
            if (value > 0) placedValue += value;
            else failures++;
        }
    }

    public static long GetBulkStockValue(ShopSession shop)
    {
        if (shop?.CurrentVisit == null || !shop.CurrentVisit.TryGet<OrderRewardStock>(out var rewards)) return 0;
        var bulkIds = new HashSet<ResourceId>();
        var pool = ActiveBulkGoods(shop);
        for (int i = 0; i < pool.Count; i++) bulkIds.Add(pool[i].ItemId);
        long total = 0;
        foreach (var item in rewards.Offered)
        {
            if (item == null || item.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(item, shop.CommissionWorkpiece)) continue;
            if (shop.IsCustomerStock(item) && bulkIds.Contains(item.Definition.Id))
                total += GetGoodsValue(item);
        }
        return total;
    }

    public static void LayOutStock(ShopSession shop, int tier, bool isBestOrder, long baseReward)
    {
        if (shop == null) return;
        var rng = GameplayRandom.Current;
        if (rng.Next(100) < PrecisionToolAdvChance)
            PlaceRewardItem(shop, StockItem.Item("precision_tool_adv"));
        else if (rng.Next(100) < PrecisionToolChance)
            PlaceRewardItem(shop, StockItem.Item("precision_tool"));
        if (rng.Next(100) < PrinterChipChance && PickUnownedChip(shop) is { } chipId)
            PlaceRewardItem(shop, chipId);
        long anchor = isBestOrder ? TierGunValue(tier) * 150L / 100L : Math.Max(0, baseReward);
        AddBulk(shop, anchor * ItemRewardStockPercent / 100L);
    }

    public static void TopUpBulkForPick(ShopSession shop, long allowance)
    {
        if (shop == null || allowance <= 0) return;
        long desired = (long)Math.Round(allowance * (double)ItemRewardStockPercent / ItemRewardPercent, MidpointRounding.ToEven);
        AddBulk(shop, desired - GetBulkStockValue(shop));
    }

    public static List<ResourceId> GetModCalibers(ShopSession shop, IGameItem gun)
    {
        var result = new List<ResourceId>();
        if (shop == null || gun == null) return result;
        ResourceId? primary = gun.TryGet<ICartridgeFamily>(out var chamber) ? chamber.Family : null;
        var defs = shop.Catalog.Results.Get(BuiltInFlows.GunModCalibers);
        var map = new Dictionary<ResourceId, ResourceId>();
        foreach (var def in defs) map[def.ModItemId] = def.CartridgeFamilyId;
        if (map.Count == 0) return result;
        void Scan(IGameItem current)
        {
            if (current.Components.Contents?.PhysicalChildren is not { } children) return;
            foreach (var child in children)
            {
                if (child == null || child.Lifecycle != ItemLifecycle.Alive) continue;
                if (map.TryGetValue(child.Definition.Id, out var family) &&
                    (!primary.HasValue || !primary.Value.Equals(family)) &&
                    !result.Contains(family))
                    result.Add(family);
                Scan(child);
            }
        }
        Scan(gun);
        return result;
    }

    internal static void RegisterVanillaDefaults(RegistrationPlan plan)
    {
        EquipmentCommission.RegisterOrderFactions(plan);
        plan.OnRegister(BuiltInFlows.GunModCalibers, static w =>
            w.Register(new GunModCaliberDefinition(
                new ResourceId(ResourceId.VanillaSource, "gun_mod_caliber", "gl"),
                StockItem.Item("gl"),
                new ResourceId(ResourceId.VanillaSource, "cartridge_family", "launcher"))));

        plan.OnRegister(BuiltInFlows.GunOrderRewardChips, static w =>
        {
            void Add(IReadOnlyList<string> keys, bool requiresReloading)
            {
                foreach (var key in keys)
                    w.Register(new GunOrderRewardChipDefinition(
                        new ResourceId(ResourceId.VanillaSource, "gun_order_reward_chip", key),
                        StockItem.Item(key), requiresReloading));
            }
            Add(DefaultGunsmithChipIds, false);
            Add(ReloadNetworkContent.ChipIds22, true);
            Add(ReloadNetworkContent.ChipIds10, true);
            Add(ReloadNetworkContent.ChipIds12, true);
            Add(ReloadNetworkContent.ChipIds25, true);
        });

        plan.OnRegister(BuiltInFlows.GunOrderBulkGoods, static w =>
        {
            void Add(string key, int weight, bool reload = false) =>
                w.Register(new GunOrderBulkGoodDefinition(
                    new ResourceId(ResourceId.VanillaSource, "gun_order_bulk_good", key),
                    StockItem.Item(key), weight, reload));
            Add("scrap_metal", 24);
            Add("gun_part", 20);
            Add("used_casing_22", 16);
            Add("used_casing_10", 16);
            Add("printer_plastic", 14);
            Add("primer", 10, reload: true);
            Add("gun_powder", 20, reload: true);
        });

        plan.OnRegister(BuiltInFlows.GunOrderRegisteredGuns, static w =>
        {
            void Add(string key, int tier, int serviceWeight = 0) =>
                w.Register(new GunOrderRegisteredGunDefinition(
                    new ResourceId(ResourceId.VanillaSource, "gun_order_gun", key),
                    StockItem.Item(key), tier, serviceWeight));
            Add("handmade_pistol", 1, 70);
            Add("printed_gun", 1, 30);
            Add("heavy_handmade_pistol", 2, 60);
            Add("glock_receiver", 2, 40);
            Add("revolver", 2, 0);
            Add("double_barrel_shotgun", 2, 0);
            Add("stinger_smg", 2, 0);
            Add("smg", 3, 60);
            Add("shotgun", 3, 40);
            Add("decker_smg", 3, 0);
        });
    }
}
