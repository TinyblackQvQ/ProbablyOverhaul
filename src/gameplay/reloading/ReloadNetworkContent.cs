using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Reloading;

/// <summary>Registers the AMMO_RELOADING network upgrade and merchant reloading assortment helpers.</summary>
public static class ReloadNetworkContent
{
    public const long UnlockCost = 200;
    public const int StarterBatteryCharge = 25;

    public static readonly ResourceId AmmoReloading = ResourceId.Parse("ps::network_upgrade/ammo_reloading");
    private static readonly ResourceId Permit1 = ResourceId.Parse("ps::network_upgrade/gun_permit_i");
    private static readonly ResourceId Permit2 = ResourceId.Parse("ps::network_upgrade/gun_permit_ii");
    private static readonly ResourceId Permit3 = ResourceId.Parse("ps::network_upgrade/gun_permit_iii");

    public static readonly string[] ChipIds22 =
        { "printer_chip_casing_22", "printer_chip_projectile_22_nl", "printer_chip_projectile_22", "printer_chip_projectile_22_ap", "printer_chip_primer" };
    public static readonly string[] ChipIds10 =
        { "printer_chip_casing_10", "printer_chip_projectile_10_nl", "printer_chip_projectile_10", "printer_chip_projectile_10_ap" };
    public static readonly string[] ChipIds12 =
        { "printer_chip_casing_12", "printer_chip_projectile_12_nl", "printer_chip_projectile_12", "printer_chip_projectile_12_ap" };
    public static readonly string[] ChipIds25 =
        { "printer_chip_casing_25", "printer_chip_projectile_25_nl", "printer_chip_projectile_25", "printer_chip_projectile_25_ap", "printer_chip_projectile_25_ab" };

    public static readonly string[] ProjectileIds22 = { "projectile_22_nl", "projectile_22", "projectile_22_ap" };
    public static readonly string[] ProjectileIds10 = { "projectile_10_nl", "projectile_10", "projectile_10_ap" };
    public static readonly string[] ProjectileIds12 = { "projectile_12_nl", "projectile_12", "projectile_12_ap" };
    public static readonly string[] ProjectileIds25 = { "projectile_25_nl", "projectile_25", "projectile_25_ap", "projectile_25_ab" };

    private static readonly string[] StarterKitIds =
        { "gun_powder", "casing_box_22", "projectile_22_nl", "primer", "printer_chip_projectile_22_nl", "printer_chip_casing_22" };

    public static bool IsUnlocked(ShopSession shop) =>
        shop != null && shop.TryGet<NetworkAccount>(out var account) && account.HasNetworkUpgrade(AmmoReloading);

    public static int GetGunPermitLevel(ShopSession shop)
    {
        if (shop == null || !shop.TryGet<NetworkAccount>(out var account)) return 0;
        if (!account.HasNetworkUpgrade(Permit1)) return 0;
        if (!account.HasNetworkUpgrade(Permit2)) return 1;
        if (!account.HasNetworkUpgrade(Permit3)) return 2;
        return 3;
    }

    public static List<ResourceId> GetReloadingChipIds(ShopSession shop)
    {
        var result = new List<ResourceId>();
        if (!IsUnlocked(shop)) return result;
        void AddAll(string[] ids) { for (int i = 0; i < ids.Length; i++) result.Add(StockItem.Item(ids[i])); }
        int level = GetGunPermitLevel(shop);
        AddAll(ChipIds22);
        if (level >= 2)
        {
            AddAll(ChipIds10);
            AddAll(ChipIds12);
        }
        if (level >= 3) AddAll(ChipIds25);
        return result;
    }

    public static List<ResourceId> GetReloadingStockIds(ShopSession shop)
    {
        var result = new List<ResourceId>();
        if (!IsUnlocked(shop)) return result;
        int level = GetGunPermitLevel(shop);
        bool mid = level >= 2;
        result.Add(ReloadItemsContent.AmmoPressId);
        for (int i = 0; i < 4; i++) result.Add(StockItem.Item("printer_plastic"));
        result.AddRange(GetReloadingChipIds(shop));
        int primerCount = 1 + level / 2;
        for (int i = 0; i < primerCount * 2; i++) result.Add(StockItem.Item("gun_powder"));
        for (int i = 0; i < primerCount; i++) result.Add(StockItem.Item("primer"));
        int casing22Count = 2 + level / 2;
        for (int i = 0; i < casing22Count; i++) result.Add(StockItem.Item("casing_box_22"));
        int midCasingCount = mid ? level - 1 : 0;
        for (int i = 0; i < midCasingCount; i++) result.Add(StockItem.Item("casing_box_10"));
        for (int i = 0; i < midCasingCount; i++) result.Add(StockItem.Item("casing_box_12"));

        var pool = new List<string>(ProjectileIds22);
        if (mid)
        {
            pool.AddRange(ProjectileIds10);
            pool.AddRange(ProjectileIds12);
        }
        var rng = GameplayRandom.Current;
        int projCount = 3 + level + (mid ? 1 : 0);
        for (int i = 0; i < projCount; i++) result.Add(StockItem.Item(pool[rng.Next(pool.Count)]));
        if (level >= 3)
        {
            for (int i = 0; i < 6; i++) result.Add(StockItem.Item("casing_box_25"));
            for (int i = 0; i < 6; i++) result.Add(StockItem.Item(ProjectileIds25[rng.Next(ProjectileIds25.Length)]));
        }
        return result;
    }

    public static void OfferSellerSupplies(ShopSession shop, string usedCasingId)
    {
        if (shop == null) return;
        var rng = GameplayRandom.Current;
        var casing = StockItem.Item(usedCasingId);
        if (rng.Next(100) < 20) shop.OfferCounterItem(casing);
        if (rng.Next(100) < 20) shop.OfferCounterItem(casing);
        if (!IsUnlocked(shop)) return;
        if (rng.Next(100) < 15) shop.OfferCounterItem(StockItem.Item("primer"));
        for (int i = 0; i < 2; i++)
            if (rng.Next(100) < 15) shop.OfferCounterItem(StockItem.Item("gun_powder"));
    }

    public static void Register(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        plan.OnRegister(BuiltInFlows.NetworkUpgrades, static writer =>
        {
            var upgrade = new NetworkUpgradeDefinition(
                AmmoReloading,
                writer.Texts.ForSource(ResourceId.VanillaSource).Bind(AmmoReloading, "title", "Ammo Reloading"),
                UnlockCost,
                rewards: static batch =>
                {
                    batch.Add(ReloadItemsContent.AmmoPressId, press =>
                    {
                        if (press.TryGet<IItemCondition>(out var condition)) condition.SetShabby(true);
                        var cell = batch.Factory.Create(StockItem.Item("energy_credit"));
                        try
                        {
                            if (cell.TryGet<IStoredItemPower>(out var stored) && stored.Charge > StarterBatteryCharge)
                                stored.TrySupply(stored.Charge - StarterBatteryCharge);
                            var trays = press.Get<IWorkstationAccess>();
                            if (!InventorySurface.PutWithoutReplacement(trays, cell, AmmoPressSlots.Battery))
                                cell.Destroy();
                        }
                        catch
                        {
                            if (!cell.IsHeld()) cell.Destroy();
                            throw;
                        }
                    });
                    for (int i = 0; i < StarterKitIds.Length; i++)
                    {
                        batch.Add(StockItem.Item(StarterKitIds[i]), static item =>
                        {
                            if (item.TryGet<IItemCondition>(out var condition)) condition.SetShabby(true);
                        });
                    }
                },
                prerequisites: new[] { FirearmLicensing.Gunsmith })
            {
                Group = SpecialistRules.GunsmithGroup
            };
            writer.Register(upgrade);
        });
    }
}
