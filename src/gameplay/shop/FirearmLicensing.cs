using ProbablyOverhaul.Components;
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

public sealed class EquipmentSupplierAccess : IComponent
{
    public IWritableBaseProperty<bool> Workshop { get; } = new ModifiableProperty<bool>(false, static (a, b) => a || b);
    private readonly IWritableBaseProperty<bool>[] applications = Array.ConvertAll(new[] { 1, 2, 3 },
        _ => (IWritableBaseProperty<bool>)new ModifiableProperty<bool>(false, static (a, b) => a || b));
    public IWritableBaseProperty<bool> Application(int level) => level >= 1 && level <= applications.Length
        ? applications[level - 1] : throw new ArgumentOutOfRangeException(nameof(level));
}

public sealed class FirearmLicensing : Components.IComponent
{
    private readonly ShopSession shop;
    private FirearmLicensing(ShopSession shop) => this.shop = shop;
    internal static readonly ResourceId Gunsmith = new("ps", "network_upgrade", "retired_gunsmith");
    private static readonly ResourceId[] applications = Array.ConvertAll(new[] { "gun_permit_i", "gun_permit_ii", "gun_permit_iii" },
        key => new ResourceId("ps", "network_upgrade", key));
    internal static ResourceId FirstPermit => applications[0];
    internal static ResourceId HeavyPermit => applications[2];
    private static readonly ResourceId guns = StockItem.Category("firearm"), ammo = StockItem.Category("ammunition"), frames = StockItem.Category("firearm_frame");
    public static readonly ResourceId SecuritySupply = StockItem.Category("security_supply");

    /// <summary>Ensures every active ammunition permit tier (1..3) also authorizes security_supply items.</summary>
    public static void CoverSecuritySupply(ITradePermits permits)
    {
        if (permits == null) return;
        for (int level = 1; level <= 3; level++)
            if (permits.Has(ammo, level) && !permits.Has(SecuritySupply, level))
                permits.Set(SecuritySupply, level, true);
    }
    /// <summary>Built-in default chip IDs registered into <see cref="BuiltInFlows.PermitGuaranteedChips"/> per gun permit tier.</summary>
    public static readonly System.Collections.Generic.IReadOnlyList<ResourceId> PermitIChipIds = Array.AsReadOnly(Array.ConvertAll(new[]
    {
        "printer_chip_pistol", "printer_chip_22_mag", "printer_chip_22_mag_high",
        "printer_chip_handmade_pistol_frame", "printer_chip_box_cutter", "printer_chip_kitchen_knife"
    }, StockItem.Item));

    public static readonly System.Collections.Generic.IReadOnlyList<ResourceId> PermitIIChipIds = Array.AsReadOnly(Array.ConvertAll(new[]
    {
        "printer_chip_10_mag", "printer_chip_10_mag_high", "printer_chip_heavy_handmade_pistol_frame",
        "printer_chip_hatchet", "printer_chip_kitchen_cleaver"
    }, StockItem.Item));

    public static readonly System.Collections.Generic.IReadOnlyList<ResourceId> PermitIIIChipIds = Array.AsReadOnly(Array.ConvertAll(new[]
    {
        "printer_chip_combat_knife", "printer_chip_combat_machete"
    }, StockItem.Item));

    public static int GunsmithBayChanceWhenOwned { get; } = 50;

    /// <summary>Returns unowned printer chips registered in <see cref="BuiltInFlows.PermitGuaranteedChips"/> whose permit tier or required upgrade is unlocked.</summary>
    public static System.Collections.Generic.List<ResourceId> GetGuaranteedChipIds(ShopSession shop)
    {
        var result = new System.Collections.Generic.List<ResourceId>();
        if (shop == null || !shop.TryGet<NetworkAccount>(out var account))
            return result;
        var entries = shop.Catalog.Results.Get(BuiltInFlows.PermitGuaranteedChips);
        var items = shop.Catalog.Results.Get(BuiltInFlows.Items);
        var held = shop.Player.HeldItems;
        var seen = new System.Collections.Generic.HashSet<ResourceId>();
        bool hasBasePermit = account.HasNetworkUpgrade(applications[0]);
        bool Unlocked(PermitGuaranteedChipDefinition entry) => entry.RequiredUpgrade is { } upgrade
            ? account.HasNetworkUpgrade(upgrade)
            : hasBasePermit && entry.PermitLevel >= 1 && entry.PermitLevel <= applications.Length &&
              account.HasNetworkUpgrade(applications[entry.PermitLevel - 1]);
        void TryAdd(PermitGuaranteedChipDefinition entry)
        {
            if (Unlocked(entry) && seen.Add(entry.ChipId) && items.TryGet(entry.ChipId, out var def) && held.Count(def) == 0)
                result.Add(entry.ChipId);
        }
        for (int level = 1; level <= applications.Length; level++)
            foreach (var entry in entries)
                if (!entry.RequiredUpgrade.HasValue && entry.PermitLevel == level)
                    TryAdd(entry);
        foreach (var entry in entries)
            if (entry.RequiredUpgrade.HasValue)
                TryAdd(entry);
        return result;
    }

    private static readonly ResourceId seller = new("ps", "customer", "retired_gunsmith"), officer = new("ps", "customer", "permit_officer");
    private static readonly ResourceId[] documents = Array.ConvertAll(new[] { "permit_gun_1", "permit_gun_2", "permit_gun_3" }, StockItem.Item);
    private static readonly int[] issueAt = { 20, 50, 80 }, revokeBelow = { 0, 30, 60 };
    private static readonly ResourceId[] guaranteed = Array.ConvertAll(new[]
    {
        "screwdriver",
        "printer_plastic",
        "printer_plastic",
        "printer_plastic",
        "printer_plastic",
        "printer_chip_makeshift_rds",
        "printer_chip_makeshift_toy_laser",
        "printer_chip_small_bottle",
        "printer_chip_pistol",
        "printer_chip_internal_springs_improved",
        "printer_chip_box_cutter",
        "printer_chip_kitchen_knife"
    }, StockItem.Item);
    private static readonly (ResourceId Item, int Chance, int Bonus)[] rotating =
    {
        (StockItem.Item("printer_module_metal"), 33, 15),
        (StockItem.Item("printer_module_melee_batch"), 25, 15),
        (StockItem.Item("printer_module_cnc"), 25, 15),
        (StockItem.Item("printer_chip_combat_knife"), 20, 10),
        (StockItem.Item("printer_chip_combat_machete"), 15, 10),
        (StockItem.Item("printer_chip_handmade_pistol_frame"), 20, 10),
        (StockItem.Item("printer_chip_heavy_handmade_pistol_frame"), 15, 10),
        (StockItem.Item("printer_chip_stinger_smg_frame"), 12, 10),
        (StockItem.Item("printer_chip_decker_smg_frame"), 8, 10),
        (StockItem.Item("printer_chip_gun_part"), 25, 10),
        (StockItem.Item("printer_chip_scope_compact"), 20, 0),
        (StockItem.Item("printer_chip_double_barrel_shotgun"), 15, 10),
        (StockItem.Item("printer_chip_scope_variable"), 12, 10),
        (StockItem.Item("printer_chip_sight_ar_reflex"), 10, 10),
        (StockItem.Item("printer_chip_22_mag"), 33, 0),
        (StockItem.Item("printer_chip_22_mag_ext"), 25, 0),
        (StockItem.Item("printer_chip_22_mag_high"), 20, 0),
        (StockItem.Item("printer_chip_10_mag"), 25, 0),
        (StockItem.Item("printer_chip_10_mag_ext"), 20, 0),
        (StockItem.Item("printer_chip_10_mag_high"), 15, 0),
        (StockItem.Item("silencer2"), 25, 0),
        (StockItem.Item("laser2"), 25, 0),
        (StockItem.Item("compensator"), 25, 0),
        (StockItem.Item("scope_compact"), 25, 0),
        (StockItem.Item("scope_variable"), 15, 0),
        (StockItem.Item("sight_ar_reflex"), 12, 0),
        (StockItem.Item("mag_10mm"), 25, 0),
        (StockItem.Item("mag_22_high"), 25, 0),
        (StockItem.Item("mag_10mm_high"), 22, 0),
        (StockItem.Item("mag_10mm_ext"), 18, 0),
        (StockItem.Item("internal_springs"), 25, 0),
        (StockItem.Item("internal_springs_improved"), 50, 0),
        (StockItem.Item("trigger_group"), 25, 0),
        (StockItem.Item("match_barrel"), 25, 0),
        (StockItem.Item("pistol_switch"), 25, 0),
        (StockItem.Item("ammo_display"), 25, 0),
        (StockItem.Item("grip_gel"), 25, 0),
    };

    private static readonly ResourceId[] earlyChips = Array.ConvertAll(new[] { "printer_chip_rds", "printer_chip_laser_sight",
        "printer_chip_silencer", "printer_chip_barrel", "printer_chip_grip_express", "printer_chip_hatchet", "printer_chip_kitchen_cleaver" }, StockItem.Item);
    private static readonly ResourceId doubleBarrelStockChip = StockItem.Item("printer_chip_double_barrel_stock"),
        doubleBarrelPistolGripChip = StockItem.Item("printer_chip_double_barrel_pistol_grip");
    private static readonly ResourceId doubleChip = StockItem.Item("printer_chip_pistol_double");

    internal static void Register(RegistrationPlan plan)
    {
        EquipmentOrderContent.Register(plan);
        EquipmentSuppliers.Register(plan);
        plan.OnRegister(BuiltInFlows.PlayerProperties, w => w.OnPlayerCreated(player => player.Set<ITradePermits>(new TradePermits(player))));
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            foreach (var doc in documents)
                StockItem.Define(w, doc.Id, "Firearms permit", 0, StockItem.Art(doc.Id), 2, 2, null, "document", "protected_property", "dossier_item");
        });
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, w =>
        {
            w.OnShopCreated(shop => shop.Set(new EquipmentSupplierAccess()));
            w.Register(new NetworkUpgradeDefinition(Gunsmith, w.Texts.Bind(Gunsmith, "title"), 650, EquipmentSuppliers.WorkshopRewards,
                whileHeld: binding => binding.Contribute(binding.Shop.Get<EquipmentSupplierAccess>().Workshop, true)));
            for (int i = 0; i < applications.Length; i++)
            {
                int level = i + 1;
                var id = applications[i];
                Action<NetworkUpgradeRewards> reward = i == 0 ? batch => batch.Add(EquipmentSuppliers.Sign) :
                    i == 2 ? batch => batch.Add(EquipmentSuppliers.HeavySign) : null;
                var application = new NetworkUpgradeDefinition(id, w.Texts.Bind(id, "title"), (i + 1) * 300, reward,
                    i == 0 ? Array.Empty<ResourceId>() : new[] { applications[i - 1] }, i == 0 ? static shop => shop.Get<FirearmLicensing>().RestoreSidearm() : null,
                    binding => binding.Contribute(binding.Shop.Get<EquipmentSupplierAccess>().Application(level), true));
                w.Register(application);
            }
        });
        plan.OnRegister(BuiltInFlows.EquipmentSupplyPolicies, static w =>
            w.Register(new EquipmentSupplyPolicyDefinition(
                EquipmentSupplyPolicyDefinition.DefaultId,
                EquipmentSuppliers.DefaultExtraGunChance,
                SupplierContacts.DefaultDeliveryDelay,
                SupplierSign.GetMaterialTier)));
        plan.OnRegister(BuiltInFlows.PermitGuaranteedChips, static w =>
        {
            void RegisterPool(int level, System.Collections.Generic.IReadOnlyList<ResourceId> pool)
            {
                for (int i = 0; i < pool.Count; i++)
                    w.Register(new PermitGuaranteedChipDefinition(new ResourceId(ResourceId.VanillaSource, "permit_guaranteed_chip", pool[i].Id), level, pool[i]));
            }
            RegisterPool(1, PermitIChipIds);
            RegisterPool(2, PermitIIChipIds);
            RegisterPool(3, PermitIIIChipIds);
        });
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            w.OnShopCreated(shop => shop.Set(new FirearmLicensing(shop)));
            var shopkeeper = CounterMerchants.Visitor(w, new ResourceId("ps", "customer", "lower_level_gunsmith"), "Lower-level gunsmith",
                CustomerPortraits.Citizen, 2, static shop => shop.Get<FirearmLicensing>().LowerMarketStock(), new CustomerTrade());
            shopkeeper.Extend(v => v.Set<IWholesaleOffer>(new WholesaleOffer(20)));
            CounterMerchants.Visitor(w, seller, "Retired gunsmith", CustomerPortraits.Citizen, 1, static shop => shop.Get<FirearmLicensing>().Stock(), new CustomerTrade(supplierMarkupPercent: shop => shop.Difficulty?.RetiredSupplierMarkup ?? 15));
            var visit = CounterMerchants.Visitor(w, officer, "Security officer", CustomerPortraits.Security, 4, static shop => shop.Get<FirearmLicensing>().Revoke(), dismissable: false,
                nextLine: (shop, line) => line == 2 && !(shop.Get<CounterSecuritySession>().SidearmUnlocked && !shop.Get<FirearmLicensing>().AugThreatActive() && shop.Get<FirearmLicensing>().ShouldRevoke(1)) ? 4 : line + 1);
            visit.RequiresVisitBeforeClosing = true;
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "firearm_licensing"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                if (shop.Player.TryGet<ITradePermits>(out var permissions))
                {
                    CoverSecuritySupply(permissions);
                    scope.On(permissions.Changed, category =>
                    {
                        if (category.Equals(ammo)) CoverSecuritySupply(permissions);
                        foreach (var item in shop.OwnedItems())
                            if (item.Categories.Contains(category)) item.Components.NotifyInformationChanged();
                    });
                }
                var licensing = shop.Get<FirearmLicensing>();
                scope.On(shop.ShutterOpened, _ => licensing.Issue());
                scope.On(shop.GeneratingCustomers, queue =>
                {
                    for (int i = 1; i <= applications.Length; i++)
                        if (licensing.ShouldRevoke(i)) { queue.TryEnqueue(new ShopVisit(officer)); break; }
                    if (queue.Day == 2 && shop.SkipIntro && shop.StartingScenarioId?.Equals(EquipmentSuppliers.Opening) == true)
                        queue.TryEnqueue(new ShopVisit(EquipmentSuppliers.Lower));
                    if (shop.Get<NetworkAccount>().PurchasedYesterday(Gunsmith) ||
                        queue.Day % 7 == 4 && shop.Get<EquipmentSupplierAccess>().Workshop.Value && !OutOfStockSign.IsTurnedAway(shop, OutOfStockSign.Gunsmith))
                        queue.TryEnqueue(new ShopVisit(seller));
                });
            }, initiallyActive: true)));
    }

    internal void GrantStartingPermit()
    {
        shop.Get<NetworkAccount>().GrantNetworkAccess(FirstPermit);
        shop.AddStartingItem(documents[0], ShopArea.DisplayCase);
        var permits = shop.Player.Get<ITradePermits>();
        permits.Set(guns, 1, true);
        permits.Set(ammo, 1, true);
        permits.Set(SecuritySupply, 1, true);
        permits.Set(frames, 1, true);
        RestoreSidearm();
    }
    private bool AugThreatActive()
    {
        var flags = shop.Player.Get<StoryFlags>();
        return flags.Get<bool>(ShopStoryContent.AugIntroduced) && !flags.Get<bool>(AugmentationContent.Ended);
    }
    private void RestoreSidearm()
    {
        var flags = shop.Player.Get<StoryFlags>();
        if (flags.Get<bool>(ShopStoryContent.AugIntroduced)) flags.Set(ShopStoryContent.SidearmUnlocked, true);
    }

    private void Issue()
    {
        var permits = shop.Player.Get<ITradePermits>();
        var standing = shop.Player.Reputation.ForFaction(FactionRanks.Security).Amount;
        for (int i = 0; i < applications.Length; i++)
        {
            int level = i + 1;
            if (standing < issueAt[i] || !shop.Get<EquipmentSupplierAccess>().Application(level).Value || permits.Has(guns, level)) continue;
            shop.RestoreItem(shop.ItemFactory.Create(documents[i]), ShopArea.FrontCounter);
            permits.Set(guns, level, true);
            permits.Set(ammo, level, true);
            permits.Set(SecuritySupply, level, true);
            permits.Set(frames, level, true);
        }
        if (permits.Has(guns, 1) || AugThreatActive()) RestoreSidearm();
    }

    private bool ShouldRevoke(int level) => shop.Player.Get<ITradePermits>().Has(guns, level)
        && shop.Player.Reputation.ForFaction(FactionRanks.Security).Amount < revokeBelow[level - 1];

    private void Revoke()
    {
        var permits = shop.Player.Get<ITradePermits>();
        for (int i = 0; i < applications.Length; i++)
        {
            int level = i + 1;
            if (!ShouldRevoke(level)) continue;
            permits.Set(guns, level, false);
            permits.Set(ammo, level, false);
            permits.Set(SecuritySupply, level, false);
            permits.Set(frames, level, false);
            foreach (var item in shop.OwnedItems())
                if (item.Definition.Id.Equals(documents[i])) { item.Destroy(); break; }
            if (level == 1 && !AugThreatActive()) shop.Player.Get<StoryFlags>().Set(ShopStoryContent.SidearmUnlocked, false);
        }
    }

    private static readonly (int Level, ResourceId Id, int Chance, EquipmentGrade? Grade)[] securityStock =
    {
        (3, StockItem.Item("smg"), 40, EquipmentGrade.Poor),
        (3, StockItem.Item("smg"), 40, EquipmentGrade.Fair),
        (3, StockItem.Item("shotgun"), 30, EquipmentGrade.Poor),
        (3, StockItem.Item("shotgun"), 30, EquipmentGrade.Fair),
        (3, StockItem.Item("shotgun_ammo"), 50, null),
        (3, StockItem.Item("shotgun_ammo"), 50, null),
        (3, StockItem.Item("shotgun_ammo_nl"), 50, null),
        (3, StockItem.Item("shotgun_ammo_nl"), 50, null),
        (3, StockItem.Item("shotgun_ammo_p"), 30, null),
        (3, StockItem.Item("shotgun_ammo_p"), 30, null),
        (3, StockItem.Item("grenade_ammo_nl"), 30, null),
        (3, StockItem.Item("grenade_ammo_nl"), 30, null),
        (3, StockItem.Item("grenade_ammo"), 20, null),
        (3, StockItem.Item("grenade_ammo"), 20, null),
        (3, StockItem.Item("grenade_ammo_p"), 10, null),
        (3, StockItem.Item("grenade_ammo_s"), 10, null),
        (3, StockItem.Item("stock"), 30, null),
        (3, StockItem.Item("short_stock"), 30, null),
        (3, StockItem.Item("gl"), 30, null),
        (3, StockItem.Item("bipod"), 30, null),
        (3, StockItem.Item("scope_variable"), 25, null),
        (3, StockItem.Item("sight_ar_reflex"), 20, null),
        (3, StockItem.Item("mag_10mm_smg"), 50, null),
        (3, StockItem.Item("mag_10mm_smg"), 40, null),
        (3, StockItem.Item("mag_10mm_smg_high"), 30, null),
        (3, StockItem.Item("mag_10mm_smg_box"), 15, null),
        (2, StockItem.Item("glock_receiver"), 50, EquipmentGrade.Poor),
        (2, StockItem.Item("glock_receiver"), 50, EquipmentGrade.Fair),
        (2, StockItem.Item("heavy_pistol_ammo"), 50, null),
        (2, StockItem.Item("heavy_pistol_ammo"), 50, null),
        (2, StockItem.Item("heavy_pistol_ammo_p"), 50, null),
        (2, StockItem.Item("heavy_pistol_ammo_p"), 50, null),
        (2, StockItem.Item("mag_10mm"), 66, null),
        (2, StockItem.Item("mag_10mm"), 50, null),
        (2, StockItem.Item("mag_10mm_high"), 33, null),
        (2, StockItem.Item("mag_10mm_ext"), 18, null),
        (2, StockItem.Item("grip"), 50, null),
        (2, StockItem.Item("grip_express"), 50, null),
        (2, StockItem.Item("scope_compact"), 40, null),
        (2, StockItem.Item("laser2"), 50, null),
        (2, StockItem.Item("silencer2"), 50, null),
        (1, StockItem.Item("heavy_pistol_ammo"), 50, null),
        (1, StockItem.Item("heavy_pistol_ammo"), 50, null),
        (1, StockItem.Item("heavy_pistol_ammo_nl"), 50, null),
        (1, StockItem.Item("heavy_pistol_ammo_nl"), 50, null),
        (1, StockItem.Item("rds"), 50, null),
        (1, StockItem.Item("laser"), 50, null),
        (1, StockItem.Item("compensator"), 50, null),
        (1, StockItem.Item("silencer"), 50, null),
        (1, StockItem.Item("barrel"), 50, null),
    };
    internal void OfferSecurityStock()
    {
        var permits = shop.Player.Get<ITradePermits>();
        foreach (var entry in securityStock)
            if (permits.Has(guns, entry.Level) && GameplayRandom.Current.Next(100) < entry.Chance)
                shop.OfferCounterItem(entry.Id, entry.Grade is EquipmentGrade grade ? item => item.Get<IEquipmentGrade>().Grade = grade : null);
    }

    private static readonly ResourceId handmade = StockItem.Item("handmade_pistol"), heavy = StockItem.Item("heavy_handmade_pistol"),
        revolver = StockItem.Item("revolver"), stinger = StockItem.Item("stinger_smg"), decker = StockItem.Item("decker_smg"),
        doubleBarrel = StockItem.Item("double_barrel_shotgun"), lightAmmo = StockItem.Item("small_pistol_ammo"), heavyAmmo = StockItem.Item("heavy_pistol_ammo");
    private void LowerMarketStock()
    {
        var random = GameplayRandom.Current;
        void Offer(ResourceId id, int chance, EquipmentGrade grade)
        {
            if (random.Next(100) < chance) shop.OfferCounterItem(id, item => item.Get<IEquipmentGrade>().Grade = grade);
        }
        shop.OfferCounterItem(handmade);
        Offer(heavy, 33, EquipmentGrade.Good); Offer(heavy, 33, EquipmentGrade.Poor);
        Offer(handmade, 33, EquipmentGrade.Good); Offer(handmade, 33, EquipmentGrade.Poor); Offer(revolver, 15, EquipmentGrade.Good);
        Offer(stinger, 25, EquipmentGrade.Good); Offer(decker, 10, EquipmentGrade.Good); Offer(doubleBarrel, 25, EquipmentGrade.Good);
        for (int i = 0; i < 4; i++)
        {
            if (random.Next(100) < 50) shop.OfferCounterItem(lightAmmo);
            if (random.Next(100) < 50) shop.OfferCounterItem(heavyAmmo);
        }
    }

    private void Stock()
    {
        var rng = GameplayRandom.Current;
        var items = shop.Catalog.Results.Get(BuiltInFlows.Items);
        var gunBayId = StockItem.Item("storage_bay_gun");
        shop.OfferCounterItem(StockItem.Item("printer"), item => Machines.MachineInstructions.Install(shop.ItemFactory,item));
        if (items.TryGet(gunBayId, out var gunBayDef) && (shop.Player.HeldItems.Count(gunBayDef) == 0 || rng.Next(100) < GunsmithBayChanceWhenOwned))
            shop.OfferCounterItem(gunBayId);
        var guaranteedChips = new System.Collections.Generic.HashSet<ResourceId>(GetGuaranteedChipIds(shop));
        foreach (var chip in guaranteedChips) shop.OfferCounterItem(chip);
        void OfferChip(ResourceId id, int chance)
        {
            if (!guaranteedChips.Contains(id) && (chance >= 100 || rng.Next(100) < chance))
                shop.OfferCounterItem(id);
        }
        foreach (var item in guaranteed) OfferChip(item, 100);
        foreach (var item in Reloading.ReloadNetworkContent.GetReloadingStockIds(shop)) shop.OfferCounterItem(item);
        int earlyChance = shop.Day >= 20 ? 40 : 15;
        foreach (var chip in earlyChips) OfferChip(chip, earlyChance);
        if (shop.Day >= 20 && rng.Next(100) < 25) shop.OfferCounterItem(doubleChip);
        var permissions = shop.Player.Get<ITradePermits>();
        int bonus = (permissions.Has(guns, 2) ? 1 : 0) + (permissions.Has(guns, 3) ? 1 : 0);
        if (permissions.Has(guns, 2))
        {
            OfferChip(doubleBarrelStockChip, 30);
            OfferChip(doubleBarrelPistolGripChip, 30);
        }
        foreach (var entry in rotating)
            OfferChip(entry.Item, entry.Chance + entry.Bonus * bonus);
    }
}
