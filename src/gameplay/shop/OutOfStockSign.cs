using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

public enum OutOfStockSection
{
    Buyers,
    Sellers,
    Special
}

/// <summary>Scheduled merchant entry exposed in the Out of Stock Sign UI. External mods can register entries in <see cref="OutOfStockSign.Merchants"/>.</summary>
public sealed class OutOfStockMerchantDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public string EntryId { get; }
    public int Weekday { get; }
    public Func<ShopSession, string> ResolveName { get; }
    public Predicate<ShopSession> IsUnlocked { get; }

    public OutOfStockMerchantDefinition(ResourceId id, string entryId, int weekday,
        Func<ShopSession, string> resolveName, Predicate<ShopSession> isUnlocked)
    {
        if (string.IsNullOrWhiteSpace(entryId)) throw new ArgumentException("Entry id is required.", nameof(entryId));
        Id = id;
        EntryId = entryId;
        Weekday = ((weekday % 7) + 7) % 7;
        ResolveName = resolveName ?? throw new ArgumentNullException(nameof(resolveName));
        IsUnlocked = isUnlocked ?? throw new ArgumentNullException(nameof(isUnlocked));
    }
}

/// <summary>Random visitor group exposed in the Out of Stock Sign UI. External mods can register entries in <see cref="OutOfStockSign.RandomGroups"/>.</summary>
public sealed class OutOfStockRandomGroupDefinition : IContentDefinition
{
    private readonly HashSet<string> customers;
    public ResourceId Id { get; }
    public string EntryId { get; }
    public OutOfStockSection Section { get; }
    public Func<ShopSession, string> ResolveName { get; }
    public IReadOnlyCollection<string> CustomerIds => customers;

    public OutOfStockRandomGroupDefinition(ResourceId id, string entryId, OutOfStockSection section,
        Func<ShopSession, string> resolveName, params string[] customerIds)
    {
        if (string.IsNullOrWhiteSpace(entryId)) throw new ArgumentException("Entry id is required.", nameof(entryId));
        Id = id;
        EntryId = entryId;
        Section = section;
        ResolveName = resolveName ?? throw new ArgumentNullException(nameof(resolveName));
        customers = new HashSet<string>(customerIds ?? Array.Empty<string>(), StringComparer.Ordinal);
    }

    public bool Matches(string customerId) => !string.IsNullOrEmpty(customerId) && customers.Contains(customerId);
}

/// <summary>Inspectable item kind toggled across random sellers by the Out of Stock Sign.</summary>
public sealed class OutOfStockInspectableDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public string EntryId { get; }
    public Func<ShopSession, string> ResolveName { get; }
    public Predicate<ShopSession> IsUnlocked { get; }

    public OutOfStockInspectableDefinition(ResourceId id, string entryId,
        Func<ShopSession, string> resolveName, Predicate<ShopSession> isUnlocked)
    {
        if (string.IsNullOrWhiteSpace(entryId)) throw new ArgumentException("Entry id is required.", nameof(entryId));
        Id = id;
        EntryId = entryId;
        ResolveName = resolveName ?? throw new ArgumentNullException(nameof(resolveName));
        IsUnlocked = isUnlocked ?? throw new ArgumentNullException(nameof(isUnlocked));
    }
}

/// <summary>Per-item toggle list stored on an Out of Stock Sign.</summary>
public interface IOutOfStockSign : IItemComponent
{
    IReadOnlyCollection<string> TurnedAwayIds { get; }
    bool IsOff(string entryId);
    void SetOff(string entryId, bool off);
}

/// <summary>Open registration flows and display-case queries for the Out of Stock Sign (100-rev16).</summary>
public static class OutOfStockSign
{
    public static readonly ResourceId ItemId = StockItem.Item("sign_out_of_stock");

    public const string Aquafarmer = "retired_aquafarmer";
    public const string Chemist = "retired_chemist";
    public const string Junker = "retired_junker";
    public const string WaterMerchant = "retired_water_merchant";
    public const string Gunsmith = "retired_gunsmith";
    public const string Farmer = "retired_farmer";
    public const string Winemaker = "retired_winemaker";
    public const string Rancher = "retired_rancher";

    public const string InspectableSeller = "scavInspectable";
    public const string StampSeller = "scavStamp";
    public const string InfoDealer = "shadyCustomerInformation";

    public const string InspectableStamp = "inspectable_stamp";
    public const string InspectableCigarette = "inspectable_cigarette";
    public const string InspectableInjector = "inspectable_injector";

    public static ContentFlow<DefinitionWriter<OutOfStockMerchantDefinition>, PublishedDefinitions<OutOfStockMerchantDefinition>> Merchants { get; } =
        new(new ResourceId("ps", "flow", "out_of_stock_merchants"));

    public static ContentFlow<DefinitionWriter<OutOfStockRandomGroupDefinition>, PublishedDefinitions<OutOfStockRandomGroupDefinition>> RandomGroups { get; } =
        new(new ResourceId("ps", "flow", "out_of_stock_random_groups"));

    public static ContentFlow<DefinitionWriter<OutOfStockInspectableDefinition>, PublishedDefinitions<OutOfStockInspectableDefinition>> Inspectables { get; } =
        new(new ResourceId("ps", "flow", "out_of_stock_inspectables"));

    internal static void Configure(RegistrationPlan plan)
    {
        plan.DefineDefinitions(Merchants).After(BuiltInFlows.Customers);
        plan.DefineDefinitions(RandomGroups).After(BuiltInFlows.Customers);
        plan.DefineDefinitions(Inspectables).After(BuiltInFlows.Items);

        plan.OnRegister(Merchants, w =>
        {
            void Add(string id, int weekday, string fallbackName, Predicate<ShopSession> unlocked)
            {
                var customerId = new ResourceId("ps", "customer", id);
                var label = w.Texts.ForSource("ps").Bind(customerId, "name", fallbackName);
                w.Register(new OutOfStockMerchantDefinition(new ResourceId("ps", "out_of_stock_merchant", id),
                    id, weekday, _ => label.Value, unlocked));
            }
            Add(Aquafarmer, 2, "Retired Aquafarmer", s => s.Offers(static a => a.Fish.Value));
            Add(Chemist, 2, "Retired Chemist", s => s.Offers(static a => a.Reagents.Value));
            Add(Junker, 1, "Retired Junker", Salvage.RuinedMachineNetworkContent.IsRuinedMachineUnlocked);
            Add(WaterMerchant, 3, "Retired Water Merchant", s => s.Offers(static a => a.Water.Value));
            Add(Gunsmith, 4, "Retired Gunsmith", s => s.TryGet<EquipmentSupplierAccess>(out var access) && access.Workshop.Value);
            Add(Farmer, 5, "Retired Farmer", s => s.Offers(static a => a.Crops.Value));
            Add(Winemaker, 5, "Retired Winemaker", s => s.Offers(static a => a.Wine.Value));
            Add(Rancher, 5, "Retired Rancher", s => s.Offers(static a => a.Livestock.Value));
        });

        plan.OnRegister(RandomGroups, w =>
        {
            void Add(string id, OutOfStockSection section, string field, string fallback, params string[] customers)
            {
                var label = w.Texts.ForSource("ps").Bind(ItemId, field, fallback);
                w.Register(new OutOfStockRandomGroupDefinition(new ResourceId("ps", "out_of_stock_group", id),
                    id, section, _ => label.Value, customers));
            }
            Add("scavGeneral", OutOfStockSection.Sellers, "group_scav_general", "General scavenger", "scavGeneral");
            Add("random_bulk_food_seller", OutOfStockSection.Sellers, "group_bulk_food_seller", "Bulk food scavenger", "scavCrate");
            Add("random_water_seller", OutOfStockSection.Sellers, "group_water_sellers", "Water sellers", "waterSeller");
            Add("random_material_seller", OutOfStockSection.Sellers, "group_material_sellers", "Material sellers", "junker", "miner");
            Add("random_medical_seller", OutOfStockSection.Sellers, "group_medical_sellers", "Medical sellers", "shadyPharma", "lowerLevelChemist");
            Add("random_barter", OutOfStockSection.Special, "group_barter", "Barter customers", "addictGeneralBarter", "normalFoodBarter");
            Add("random_food_buyer", OutOfStockSection.Buyers, "group_food_buyers", "Food buyers", "spacerFood", "spacerFoodVariety", "foodBankBuyer");
            Add("random_weapon_buyer", OutOfStockSection.Buyers, "group_weapon_buyers", "Weapon buyers", "mercenaryBuyer");
            Add("random_household_buyer", OutOfStockSection.Buyers, "group_household_buyers", "Household goods buyers", "spacerAmenityVariety");
        });

        plan.OnRegister(Inspectables, w =>
        {
            void Add(string id, string itemId, string fallback, Predicate<ShopSession> unlocked)
            {
                var label = w.Texts.ForSource("ps").Bind(StockItem.Item(itemId), "name", fallback);
                w.Register(new OutOfStockInspectableDefinition(new ResourceId("ps", "out_of_stock_inspectable", id),
                    id, _ => label.Value, unlocked));
            }
            Add(InspectableStamp, "food_stamp", "Food Stamp",
                s => s.Player.Get<StoryFlags>().Get<bool>(ShopStoryContent.StampsIntroduced) &&
                     s.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess));
            Add(InspectableCigarette, "packet_red_cigarette", "Red Cigarettes",
                s => s.Player.Get<StoryFlags>().Get<bool>("tutorial.visualInspectionIntroduced"));
            Add(InspectableInjector, "large_purple_injector", "Immunivax",
                s => s.Player.Get<StoryFlags>().Get<bool>(InspectionSupplies.InjectorsIntroduced));
        });

        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var texts = new Dictionary<string, TextRef>(StringComparer.Ordinal);
            void Bind(string field, string fallback) =>
                texts[field] = w.Texts.ForSource("ps").Bind(ItemId, field, fallback);
            Bind("section_merchants", "Retired Merchants:");
            Bind("section_buyers", "Buyers:");
            Bind("section_sellers", "Sellers:");
            Bind("section_special", "Special:");
            Bind("section_items", "Inspectable Items:");
            Bind("section_items_tooltip", "An item that is not allowed is no longer brought by any random seller. A seller who only sells that item stops visiting.");
            Bind("none", "No retired merchant visits your store yet.");
            Bind("visits", "Visits: {0}");
            Bind("visits_random", "Visits: at random");
            Bind("allowed", "Allowed");
            Bind("inspectable_seller", "Inspectable item seller");
            Bind("info_dealer", "Info Dealer");
            string[] days = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
            for (int i = 0; i < 7; i++) Bind("day_" + i, days[i]);

            var def = StockItem.Define(w, "sign_out_of_stock", "Out of Stock Neon Sign", 400,
                StockItem.Art("sign_out_of_stock"), 2, 2,
                b => { ShabbyItemCondition.AttachTo(b); b.Add<IOutOfStockSign>(new OutOfStockSignComponent()); },
                "protected_property", "dossier_item");
            w.SetWindowBuilder(def.Id, Unity.OutOfStockSignWindow.Bind(texts));
        });
    }

    public static HashSet<string> GetTurnedAwayIds(ShopSession shop)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (shop == null) return result;
        var display = shop.GetGrid(ShopArea.DisplayCase);
        if (display == null || !display.HasPlacedItems) return result;
        foreach (var placement in display.Placed)
        {
            if (shop.Player.HeldItems.Contains(placement.Item) &&
                placement.Item.TryGet<IOutOfStockSign>(out var sign))
                result.UnionWith(sign.TurnedAwayIds);
        }
        return result;
    }

    public static bool IsTurnedAway(ShopSession shop, string entryId)
    {
        if (shop == null || string.IsNullOrEmpty(entryId)) return false;
        var display = shop.GetGrid(ShopArea.DisplayCase);
        if (display == null || !display.HasPlacedItems) return false;
        foreach (var placement in display.Placed)
        {
            if (shop.Player.HeldItems.Contains(placement.Item) &&
                placement.Item.TryGet<IOutOfStockSign>(out var sign) &&
                sign.IsOff(entryId))
                return true;
        }
        return false;
    }

    public static bool IsInspectionLocked(ShopSession shop) =>
        shop != null && !Perks.SpecialistRules.CanInspectVisually(shop);

    public static bool IsInspectableKindTurnedAway(ShopSession shop, string kindId) =>
        IsInspectionLocked(shop) || IsTurnedAway(shop, kindId);

    public static IReadOnlyList<OutOfStockInspectableDefinition> GetUnlockedInspectables(ShopSession shop)
    {
        if (shop == null) return Array.Empty<OutOfStockInspectableDefinition>();
        var all = shop.Catalog.Results.Get(Inspectables);
        var list = new List<OutOfStockInspectableDefinition>(all.Count);
        foreach (var kind in all)
            if (kind.IsUnlocked(shop)) list.Add(kind);
        return list;
    }

    public static bool IsInspectableSellerTurnedAway(ShopSession shop)
    {
        if (shop == null) return false;
        if (IsInspectionLocked(shop)) return true;
        if (IsTurnedAway(shop, InspectableSeller)) return true;
        var unlocked = GetUnlockedInspectables(shop);
        if (unlocked.Count == 0) return false;
        var off = GetTurnedAwayIds(shop);
        return off.Count > 0 && unlocked.All(k => off.Contains(k.EntryId));
    }

    public static bool IsRandomCustomerTurnedAway(ShopSession shop, string customerId)
    {
        if (shop == null || string.IsNullOrEmpty(customerId)) return false;
        if (customerId == InspectableSeller) return IsInspectableSellerTurnedAway(shop);
        if (customerId == StampSeller) return IsInspectableKindTurnedAway(shop, InspectableStamp);
        var groups = shop.Catalog.Results.Get(RandomGroups);
        foreach (var group in groups)
            if (group.Matches(customerId))
                return IsTurnedAway(shop, group.EntryId);
        return false;
    }
}

public class OutOfStockSignComponent : ItemComponent, IOutOfStockSign, IItemStateComponent
{
    private readonly HashSet<string> turnedAway = new(StringComparer.Ordinal);
    public IReadOnlyCollection<string> TurnedAwayIds => turnedAway;
    public bool IsOff(string entryId) => !string.IsNullOrEmpty(entryId) && turnedAway.Contains(entryId);

    public void SetOff(string entryId, bool off)
    {
        Owner?.Runtime?.RequireMainThread();
        if (string.IsNullOrWhiteSpace(entryId)) return;
        bool changed = off ? turnedAway.Add(entryId) : turnedAway.Remove(entryId);
        if (changed) MarkDataChanged();
    }

    public string StateKey => "probablystolen::component/out_of_stock_sign";
    public int SchemaVersion => 1;

    public JObject SaveData()
    {
        var list = new JArray();
        foreach (string id in turnedAway.OrderBy(static s => s, StringComparer.Ordinal)) list.Add(id);
        return new JObject { ["off"] = list };
    }

    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["off"] is not JArray list)
            throw new ArgumentException("Invalid out-of-stock sign state.");
        var loaded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in list)
        {
            if (entry.Type != JTokenType.String) throw new ArgumentException("Invalid out-of-stock entry.");
            string id = (string)entry;
            if (!string.IsNullOrWhiteSpace(id)) loaded.Add(id);
        }
        turnedAway.Clear();
        turnedAway.UnionWith(loaded);
        MarkDataChanged();
    }
}
