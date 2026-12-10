using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

public static class EquipmentSuppliers
{
    public static int SecondGunBaseChance { get; } = 50;
    public static int ThirdGunBaseChance { get; } = 25;

    internal static int DefaultExtraGunChance(ShopSession shop, int baseChance)
    {
        int llRep = shop == null ? 0 : (int)shop.Player.Reputation.ForFaction(FactionRanks.Lower).Amount;
        return Math.Clamp(baseChance + llRep / 2, (baseChance + 1) / 2, 100);
    }

    /// <summary>Reputation-adjusted probability for lower-level and mercenary gun sellers to bring an additional firearm.</summary>
    public static int GetExtraGunChance(ShopSession shop, int baseChance) =>
        shop != null && shop.Catalog.Results.Get(BuiltInFlows.EquipmentSupplyPolicies).TryGet(EquipmentSupplyPolicyDefinition.DefaultId, out var policy)
            ? policy.ComputeExtraGunChance.Value(shop, baseChance)
            : DefaultExtraGunChance(shop, baseChance);

    internal static readonly ResourceId Sign = StockItem.Item("sign_firearm"), HeavySign = StockItem.Item("sign_firearm_heavy");
    internal static readonly ResourceId Opening = new("ps", "scenario", "gunsmith");
    internal static readonly ResourceId Lower = new("ps", "customer", "ll_gun_seller");
    private static readonly ResourceId middle = new("ps", "customer", "merc_gun_seller"), upper = new("ps", "customer", "ul_gun_seller");
    private static readonly ResourceId handmade = StockItem.Item("handmade_pistol"), heavy = StockItem.Item("heavy_handmade_pistol"),
        revolver = StockItem.Item("revolver"), service = StockItem.Item("glock_receiver"), automatic = StockItem.Item("smg"),
        stinger = StockItem.Item("stinger_smg"), decker = StockItem.Item("decker_smg"), doubleBarrel = StockItem.Item("double_barrel_shotgun");
    private static readonly ResourceId doubleBarrelStock = StockItem.Item("double_barrel_stock"),
        doubleBarrelPistolGrip = StockItem.Item("double_barrel_pistol_grip"),
        firearmCategory = StockItem.Category("firearm");
    private static readonly ResourceId[] workshopStock = Array.ConvertAll(new[] { "silencer", "rds", "mag_22", "mag_22", "mag_22_high",
        "laser_toy", "silencer_makeshift", "laser", "internal_springs_improved", "gun_part", "screwdriver" }, StockItem.Item);

    private sealed class SignInvitation : IDisplayVisitor, ISharableComponent
    {
        private readonly bool highTier;
        public ResourceId Customer => highTier ? upper : Lower;
        public int Chance(ShopSession shop) => highTier ? 25 : 40;
        internal SignInvitation(bool highTier) => this.highTier = highTier;
        public ResourceId SelectCustomer(ShopSession shop) => highTier ? upper :
            shop.Get<SupplierDisplay>().PickDailyDisplayCustomer(Sign, () => GameplayRandom.Current.Next(190) < 100 ? Lower : middle);
    }

    private readonly struct StockRule
    {
        internal readonly ResourceId Item;
        internal int Chance { get; }
        internal int Rolls { get; }
        internal StockRule(string item, int chance, int rolls = 1) { Item = StockItem.Item(item); Chance = chance; Rolls = rolls; }
    }
    private static readonly StockRule[][] supplies =
    {
        new StockRule[]
        {
            new("mag_22", 40),
            new("mag_22_high", 30),
            new("mag_22_ext", 20),
            new("laser", 20),
            new("laser_toy", 30),
            new("rds", 20),
            new("rds_makeshift", 30),
            new("silencer", 20),
            new("barrel", 20),
            new("silencer_makeshift", 30),
            new("pistol_switch", 12),
            new("internal_springs", 12),
            new("internal_springs_improved", 25),
            new("trigger_group", 12),
            new("small_pistol_ammo_nl", 15, 4),
            new("small_pistol_ammo", 12, 4),
            new("small_pistol_ammo_p", 10, 4),
        },
        new StockRule[]
        {
            new("mag_10mm", 40),
            new("mag_10mm_high", 30),
            new("mag_10mm_ext", 20),
            new("laser", 30),
            new("rds", 30),
            new("silencer", 30),
            new("barrel", 30),
            new("internal_springs", 15),
            new("internal_springs_improved", 30),
            new("trigger_group", 15),
            new("match_barrel", 15),
            new("pistol_switch", 15),
            new("ammo_display", 15),
            new("grip_gel", 15),
            new("scope_compact", 20),
            new("heavy_pistol_ammo_nl", 15, 4),
            new("heavy_pistol_ammo", 12, 4),
            new("heavy_pistol_ammo_p", 10, 4),
            new("shotgun_ammo_nl", 12, 2),
            new("shotgun_ammo", 10, 2),
            new("shotgun_ammo_p", 8, 2),
            new("grenade_ammo_nl", 8, 2),
            new("grenade_ammo", 8, 2),
            new("grenade_ammo_p", 5, 2),
            new("grenade_ammo_s", 5, 2),
        },
        new StockRule[]
        {
            new("mag_10mm", 40),
            new("mag_10mm_high", 30),
            new("mag_10mm_ext", 18),
            new("mag_10mm_smg", 40),
            new("mag_10mm_smg_high", 30),
            new("laser", 30),
            new("laser2", 15),
            new("rds", 30),
            new("silencer", 30),
            new("barrel", 30),
            new("silencer2", 15),
            new("compensator", 15),
            new("internal_springs", 15),
            new("internal_springs_improved", 30),
            new("trigger_group", 15),
            new("match_barrel", 15),
            new("pistol_switch", 15),
            new("ammo_display", 15),
            new("grip_gel", 15),
            new("scope_compact", 20),
            new("scope_variable", 12),
            new("sight_ar_reflex", 10),
            new("heavy_pistol_ammo", 15, 4),
            new("heavy_pistol_ammo_p", 13, 4),
            new("shotgun_ammo", 15, 2),
            new("shotgun_ammo_p", 13, 2),
            new("grenade_ammo", 10, 2),
            new("grenade_ammo_p", 8, 2),
            new("grenade_ammo_s", 8, 2),
        },
    };

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Customers, w => w.OnShopCreated(shop => shop.Set(new SupplierDisplay(shop))));
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var firearm = new ShopSign(w.Categories.Get(StockItem.Category("firearm")));
            AddSign(false); AddSign(true);
            void AddSign(bool highTier)
            {
                var invitation = new SignInvitation(highTier);
                var id = highTier ? HeavySign : Sign;
                var def = new ItemDefinition(id, ShapeGrid.Rectangle(highTier ? 4 : 2, 2), b =>
                {
                    b.Add<IShopSign>(firearm);
                    b.Add<IDisplayVisitor>(invitation);
                }) { DefaultName = highTier ? "Heavy Firearm Neon Sign" : "Firearm Neon Sign", DefaultUnitValue = highTier ? 200 : 100 };
                def.AddCategory(w.Categories.Get(StockItem.Category("protected_property")));
                HeavyEquipment.Sprite(highTier ? "heavy_firearm_sign" : "firearm_sign").Bind(def);
                w.Register(def);
            }
        });
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            AddSeller(Lower, "Lower-level citizen", CustomerPortraits.Scavenger, 0);
            AddSeller(middle, "Mercenary", CustomerPortraits.Mercenary, 1);
            AddSeller(upper, "Upper-level citizen", CustomerPortraits.Mercenary, 2);
            void AddSeller(ResourceId id, string label, Action<ShopVisit> portrait, int tier)
            {
                var speaker = w.Texts.Bind(id, "name");
                var greetings = new TextRef[6];
                for (int i = 0; i < greetings.Length; i++) greetings[i] = w.Texts.Bind(id, "greeting_" + (i + 1));
                var definition = CustomerDefinition.Invited(id, label, _ => { });
                definition.LocalizedName = speaker;
                definition.Trade = new CustomerTrade(supplierMarkupPercent: _ => -20);
                definition.Extend(portrait);
                definition.Extend((shop, visit) =>
                {
                    const string greeting = "greeting";
                    visit.Data[greeting] ??= GameplayRandom.Current.Next(greetings.Length);
                    var line = greetings[(int)visit.Data[greeting]];
                    visit.Set<IConversation>(new Conversation("offer", _ => new DialogueLine(speaker, line, null, () => Supply(shop, tier))));
                    var faction = tier == 2 ? FactionRanks.Upper : FactionRanks.Lower;
                    var standing = new FactionTradeReputation(faction, tier == 2 ? 1.2 : .66);
                    visit.Set<ICustomerFaction>(standing);
                    visit.Set<ITradeReputation>(standing);
                    visit.Set<ITradeStandingForecast>(standing);
                });
                w.Register(definition);
            }
        });
    }

    private static void Supply(ShopSession shop, int tier)
    {
        var random = GameplayRandom.Current;
        bool hasPermitII = shop.Player.TryGet<ITradePermits>(out var permits) && permits.Has(firearmCategory, 2);
        void OfferGun()
        {
            ResourceId id;
            if (tier == 0) id = handmade;
            else if (tier == 1)
            {
                int roll = random.Next(100);
                id = roll < 25 ? revolver : roll < 50 ? stinger : heavy;
            }
            else
            {
                id = random.Next(100) < 75 ? service : (random.Next(100) < 35 ? decker : automatic);
            }
            shop.OfferCounterItem(id, item =>
            {
                item.Get<IEquipmentGrade>().Grade = random.Next(2) == 0 ? EquipmentGrade.Poor : EquipmentGrade.Fair;
                if (!id.Equals(automatic) && !id.Equals(decker)) return;
                if (random.Next(100) < 30) Fit(shop.ItemFactory, item, StockItem.Item("bipod"));
                if (random.Next(100) < 20) Fit(shop.ItemFactory, item, StockItem.Item("mag_10mm_smg_box"));
            });
        }
        OfferGun();
        if (tier is 0 or 1)
        {
            if (random.Next(100) < GetExtraGunChance(shop, SecondGunBaseChance)) OfferGun();
            if (random.Next(100) < GetExtraGunChance(shop, ThirdGunBaseChance)) OfferGun();
            if (hasPermitII && random.Next(100) < 25)
                shop.OfferCounterItem(doubleBarrel, item =>
                    item.Get<IEquipmentGrade>().Grade = random.Next(2) == 0 ? EquipmentGrade.Poor : EquipmentGrade.Fair);
        }
        foreach (var rule in supplies[tier])
            for (int i = 0; i < rule.Rolls; i++)
                if (random.Next(100) < rule.Chance) shop.OfferCounterItem(rule.Item);
        if (tier is 0 or 1 && hasPermitII)
        {
            if (random.Next(100) < 30) shop.OfferCounterItem(doubleBarrelStock);
            if (random.Next(100) < 30) shop.OfferCounterItem(doubleBarrelPistolGrip);
        }
        Reloading.ReloadNetworkContent.OfferSellerSupplies(shop, tier == 0 ? "used_casing_22" : "used_casing_10");
    }
    private static void Fit(IItemFactory factory, IGameItem equipment, ResourceId id)
    {
        var part = factory.Create(id);
        try
        {
            foreach (var slot in equipment.Get<IItemSockets>().Sockets)
                if (slot.TryInstall(part)) return;
        }
        finally { if (!part.IsHeld()) part.Destroy(); }
    }
    internal static void WorkshopRewards(NetworkUpgradeRewards batch)
    {
        foreach (var id in workshopStock) batch.Add(id);
        batch.Add(StockItem.Item("printer"), printer =>
        {
            printer.Get<IItemCondition>().SetShabby(true);
            MachineInstructions.Install(batch.Factory, printer);
            StockItem.Fill(batch.Factory, printer.Get<IWorkstationAccess>(), "energy_credit", 1);
        });
        batch.Add(StockItem.Item("printer_chip_pistol"), chip => chip.Get<IItemCondition>().SetShabby(true));
        batch.Add(StockItem.Item("printer_plastic"), count: 2);
    }
}

public sealed class SupplierDisplay : ProbablyOverhaul.Components.IComponent
{
    private readonly ShopSession ownerShop;
    internal SupplierDisplay(ShopSession shop) => ownerShop = shop;

    private int displayPickDay;
    private readonly Dictionary<ResourceId, ResourceId> displayPicks = new();
    /// <summary>Hold a supplier's displayed prediction through the current shop day, including repeat inspections.</summary>
    public ResourceId PickDailyDisplayCustomer(ResourceId source, Func<ResourceId> select)
    {
        if (select == null) throw new ArgumentNullException(nameof(select));
        if (displayPickDay != ownerShop.Day) { displayPicks.Clear(); displayPickDay = ownerShop.Day; }
        if (displayPicks.TryGetValue(source, out var current)) return current;
        var chosen = select();
        if (chosen.Kind != "customer") throw new ArgumentException("Expected a customer resource.");
        return displayPicks[source] = chosen;
    }
}
