using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

public interface IArmorCondition : IItemComponent
{
    int Remaining { get; }
    int Capacity { get; }
    int Efficiency { get; }
    int Mitigation { get; }
    int Protection { get; }
    int Resilience { get; }
    int AccuracyModifier { get; }
    int DodgeModifier { get; }
    void SetCondition(int remaining, int capacity);
    void SetArmorValue(int remaining);
}

public class ArmorCondition : ItemComponent, IArmorCondition, IItemUnitValue, IItemStateComponent, IItemInfoProvider, IItemCommandData
{
    private static readonly ResourceId BackpackCategory = StockItem.Category("backpack");
    public static int MaxCombinedPercent { get; } = 100;
    public static int DurabilityBarCells { get; } = 10;

    private readonly int original;
    private readonly TextRef[] legacyLabels;
    private readonly ArmorTooltipTexts texts;
    public int Remaining { get; private set; }
    public int Capacity { get; private set; }
    public int Efficiency { get; }
    public int Mitigation { get; }
    public int Protection { get; }
    public int Resilience { get; }
    public int AccuracyModifier { get; }
    public int DodgeModifier { get; }
    public bool ShowInTooltip { get; set; }

    private IArmorCondition InstalledPlateArmor =>
        Owner != null && Owner.TryGet<IArmorCarrier>(out var carrier) ? carrier.InstalledArmor : null;

    public int EffectiveRemaining => checked(Remaining + (InstalledPlateArmor?.Remaining ?? 0));
    public int EffectiveCapacity => checked(Capacity + (InstalledPlateArmor?.Capacity ?? 0));
    public int EffectiveEfficiency => Math.Min(MaxCombinedPercent, checked(Efficiency + (InstalledPlateArmor?.Efficiency ?? 0)));
    public int EffectiveMitigation => Math.Min(MaxCombinedPercent, checked(Mitigation + (InstalledPlateArmor?.Mitigation ?? 0)));
    public int EffectiveProtection => checked(Protection + (InstalledPlateArmor?.Protection ?? 0));
    public int EffectiveResilience => checked(Resilience + (InstalledPlateArmor?.Resilience ?? 0));
    public int EffectiveAccuracyModifier => checked(AccuracyModifier + (InstalledPlateArmor?.AccuracyModifier ?? 0));
    public int EffectiveDodgeModifier => checked(DodgeModifier + (InstalledPlateArmor?.DodgeModifier ?? 0));

    public long UnitValue => Owner.Definition.DefaultUnitValue + (Remaining + (long)Capacity) * Efficiency / 100;

    public ArmorCondition(TextRef[] labels, int capacity, int efficiency, int mitigation, int accuracy, int dodge,
        bool showInTooltip = true, int protection = 0, int resilience = 0, ArmorTooltipTexts tooltipTexts = null)
    {
        legacyLabels = labels;
        texts = tooltipTexts;
        Remaining = Capacity = original = capacity;
        Efficiency = efficiency;
        Mitigation = mitigation;
        Protection = protection;
        Resilience = resilience;
        AccuracyModifier = accuracy;
        DodgeModifier = dodge;
        ShowInTooltip = showInTooltip;
    }

    public ArmorCondition(ArmorTooltipTexts tooltipTexts, int capacity, int efficiency, int mitigation,
        int protection, int resilience, int accuracy, int dodge, bool showInTooltip = true)
        : this(null, capacity, efficiency, mitigation, accuracy, dodge, showInTooltip, protection, resilience,
            tooltipTexts ?? throw new ArgumentNullException(nameof(tooltipTexts)))
    {
    }

    public static string FormatModifier(int value) =>
        value > 0 ? "+" + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);

    public static string BuildDurabilityBar(int current, int max)
    {
        int cells = Math.Max(1, DurabilityBarCells);
        int filled = max <= 0 ? 0 : (int)Math.Clamp(Math.Round(Math.Max(0L, current) * (double)cells / max), 0, cells);
        return string.Create(cells, filled, static (span, count) =>
        {
            for (int i = 0; i < span.Length; i++)
                span[i] = i < count ? '█' : '░';
        });
    }

    public void SetCondition(int remaining, int capacity)
    {
        Owner?.Runtime?.RequireMainThread();
        if (remaining < 0 || remaining > capacity || capacity > original) throw new ArgumentOutOfRangeException();
        if (Remaining == remaining && Capacity == capacity) return;
        Remaining = remaining; Capacity = capacity;
        MarkDataChanged();
        Owner?.Components.NotifyInformationChanged();
    }

    public void SetArmorValue(int remaining) => SetCondition(Math.Clamp(remaining, 0, Math.Max(0, Capacity)), Capacity);

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter writer)
    {
        int maxArmor = EffectiveCapacity;
        if (maxArmor <= 0 || !ShowInTooltip || Owner.Categories.Contains(BackpackCategory)) return;
        int currentArmor = EffectiveRemaining;
        int efficiency = EffectiveEfficiency;
        int mitigation = EffectiveMitigation;
        int protection = EffectiveProtection;
        int resilience = EffectiveResilience;
        int accuracy = EffectiveAccuracyModifier;
        int dodge = EffectiveDodgeModifier;

        if (texts != null)
        {
            writer.Add(new ItemInfoEntry(texts.Efficiency.Format(efficiency), null, Presentation.ItemHintStyle.Progress));
            if (mitigation != 0)
                writer.Add(new ItemInfoEntry(texts.Mitigation.Format(mitigation), null, Presentation.ItemHintStyle.Progress));
            if (protection != 0)
                writer.Add(new ItemInfoEntry(texts.Protection.Format(protection), null, Presentation.ItemHintStyle.Progress));
            if (resilience != 0)
                writer.Add(new ItemInfoEntry(texts.Resilience.Format(resilience), null, Presentation.ItemHintStyle.Progress));
            if (accuracy != 0)
                writer.Add(new ItemInfoEntry(texts.Accuracy.Format(FormatModifier(accuracy)), null, Presentation.ItemHintStyle.Caution));
            if (dodge != 0)
                writer.Add(new ItemInfoEntry(texts.Dodge.Format(FormatModifier(dodge)), null, Presentation.ItemHintStyle.Caution));
            string bar = BuildDurabilityBar(currentArmor, maxArmor);
            writer.Add(new ItemInfoEntry(
                string.Concat(texts.Label.Value, " ", bar, " (", currentArmor.ToString(CultureInfo.InvariantCulture), "/", maxArmor.ToString(CultureInfo.InvariantCulture), ")"),
                null, Presentation.ItemHintStyle.Durability));
            if (Owner.TryGet<IArmorCarrier>(out var carrier))
            {
                if (carrier.InstalledPlate is { } plate)
                    writer.Add(new ItemInfoEntry(texts.Plate.Format(plate.DisplayName), null, Presentation.ItemHintStyle.Complete));
                else
                    writer.Add(new ItemInfoEntry(texts.PlateNone.Value, null, Presentation.ItemHintStyle.Caution));
            }
            return;
        }

        string Label(int index, string fallback) => legacyLabels != null && (uint)index < (uint)legacyLabels.Length ? legacyLabels[index].Value : fallback;
        writer.Add(new ItemInfoEntry(efficiency.ToString(CultureInfo.InvariantCulture) + "%", Label(1, "Efficiency")));
        if (mitigation != 0) writer.Add(new ItemInfoEntry(mitigation.ToString(CultureInfo.InvariantCulture) + "%", Label(2, "Mitigation")));
        if (protection != 0) writer.Add(new ItemInfoEntry(protection.ToString(CultureInfo.InvariantCulture), "Protection"));
        if (resilience != 0) writer.Add(new ItemInfoEntry(resilience.ToString(CultureInfo.InvariantCulture), "Resilience"));
        if (accuracy != 0) writer.Add(new ItemInfoEntry(FormatModifier(accuracy), Label(3, "Accuracy")));
        if (dodge != 0) writer.Add(new ItemInfoEntry(FormatModifier(dodge), Label(4, "Dodge")));
        writer.Add(new ItemInfoEntry(string.Concat(currentArmor.ToString(CultureInfo.InvariantCulture), "/", maxArmor.ToString(CultureInfo.InvariantCulture)), Label(0, "Armor")));
    }

    public object GetCommandData()
    {
        int percent = Capacity > 0 ? (int)Math.Round(Remaining * 100.0 / Capacity) : 0;
        return new System.Collections.Generic.Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["remaining"] = Remaining,
            ["capacity"] = Capacity,
            ["armor_percent"] = percent,
            ["percent"] = percent
        };
    }

    public void ApplyCommandData(object data)
    {
        if (data is not System.Collections.Generic.IDictionary<string, object> map)
            throw new FormatException("Expected an object for armor condition command data.");
        int nextCapacity = map.TryGetValue("capacity", out var capObj) ? Convert.ToInt32(capObj, CultureInfo.InvariantCulture) : Capacity;
        int nextRemaining = map.TryGetValue("remaining", out var remObj) ? Convert.ToInt32(remObj, CultureInfo.InvariantCulture) : Remaining;
        int currentPercent = Capacity > 0 ? (int)Math.Round(Remaining * 100.0 / Capacity) : 0;
        int? requestedPercent = null;
        if (map.TryGetValue("armor_percent", out var armorPctObj))
        {
            int parsed = Convert.ToInt32(armorPctObj, CultureInfo.InvariantCulture);
            if (parsed != currentPercent) requestedPercent = parsed;
        }
        if (map.TryGetValue("percent", out var pctObj))
        {
            int parsed = Convert.ToInt32(pctObj, CultureInfo.InvariantCulture);
            if (parsed != currentPercent) requestedPercent = parsed;
        }
        if (requestedPercent is { } percent)
        {
            if (percent < 0 || percent > 100)
                throw new ArgumentOutOfRangeException(nameof(data), "Armor percent must be between 0 and 100.");
            SetCondition(nextCapacity > 0 ? (int)Math.Round(percent * (double)nextCapacity / 100.0) : 0, nextCapacity);
            return;
        }
        SetCondition(nextRemaining, nextCapacity);
    }

    public string StateKey => "probablystolen::component/armor_condition";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["remaining"] = Remaining, ["capacity"] = Capacity };
    public void ReadData(JObject state, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid armor state.");
        SetCondition((int)state["remaining"], (int)state["capacity"]);
    }
}

internal static class ArmorStock
{
    private static readonly ResourceId surplus = new("ps", "customer", "weapon_armor_surplus");
    private static readonly ResourceId weapons = StockItem.Category("weapon"), armor = StockItem.Category("armor");
    private static readonly ResourceId lining = StockItem.Item("armor_lining"), kitchenKnife = StockItem.Item("kitchen_knife");
    private static readonly ResourceId[] tools = Array.ConvertAll(new[] { "combat_knife", "box_cutter", "hatchet" }, StockItem.Item);
    private static int Rate(ShopSession shop) => shop.GetMarketPrices() is { } market
        ? Math.Min(market.CategoryPricePercent(weapons), market.CategoryPricePercent(armor)) : 0;

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, w => StockItem.Define(w, lining.Id, "Armor lining", 60, StockItem.Art(lining.Id), 3, 3, null, "armor"));
        plan.OnPostRegister(BuiltInFlows.Items, w =>
        {
            var tooltipTexts = new ArmorTooltipTexts(w.Texts);
            var liningSpriteId = StockItem.Art(lining.Id).Id.Id;
            int slash = liningSpriteId.LastIndexOf('/');
            string liningAtlas = slash > 0 ? liningSpriteId.Substring(0, slash) : "Items/items_armor";
            var liningSprites = new ArmorDamageSprites(liningAtlas, "armor_lining", "armor_lining_l", "armor_lining_d");
            void Apply(ResourceId item, int capacity, int efficiency, int mitigation, int accuracy, int dodge, bool showInTooltip = true, ArmorDamageSprites sprites = null)
            {
                w.Items.Get(item).Extend(b =>
                {
                    var condition = new ArmorCondition(tooltipTexts, capacity, efficiency, mitigation, 0, 0, accuracy, dodge, showInTooltip);
                    b.Add<IArmorCondition>(condition);
                    b.Add<IItemInfoProvider>(condition);
                    b.Add<IItemUnitValue>(condition);
                    if (sprites != null)
                        b.Add<IItemSpriteVariant>(new FarmArtwork(it => it.TryGet<IArmorCondition>(out var a) ? sprites.Resolve(a.Remaining, a.Capacity) : sprites.Normal));
                });
            }
            Apply(lining, 100, 4, 0, 0, 0, sprites: liningSprites);
            Apply(StockItem.Item("backpack_medium_military"), 200, 5, 50, -3, -2, showInTooltip: false);
            Apply(StockItem.Item("backpack_large_military"), 200, 10, 50, -4, -3, showInTooltip: false);
        });
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            var name = w.Texts.Bind(surplus, "name");
            var normal = w.Texts.Bind(surplus, "normal");
            var oversupply = w.Texts.Bind(surplus, "oversupply");
            var visitor = CustomerDefinition.Invited(surplus, "Surplus trader", _ => { });
            visitor.LocalizedName = name; visitor.Trade = new CustomerTrade();
            visitor.Extend(CustomerPortraits.Citizen);
            visitor.Extend((shop, visit) =>
            {
                visit.Data["oversupply"] ??= Rate(shop) < -75;
                bool abundant = (bool)visit.Data["oversupply"];
                visit.Set<IWholesaleOffer>(new WholesaleOffer(abundant ? 20 : 15));
                visit.Set<IConversation>(new Conversation("offer", _ => new DialogueLine(name, abundant ? oversupply : normal,
                    leave: () =>
                    {
                        var rng = GameplayRandom.Current;
                        foreach (var tool in tools)
                        {
                            if (rng.Next(100) < 50) shop.OfferCounterItem(tool);
                            if (rng.Next(100) < (abundant ? 50 : 25)) shop.OfferCounterItem(tool);
                        }
                        for (int i = 0; i < (abundant ? 3 : 2); i++)
                            if (rng.Next(100) < 50) shop.OfferCounterItem(lining);
                        shop.OfferCounterItem(kitchenKnife);
                    }), true));
            });
            w.Register(visitor);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "armor_surplus"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.GeneratingCustomers, morning =>
                {
                    if ((long?)scope.State["next"] > morning.Day || shop.GetMarketPrices() == null || Rate(shop) > -30) return;
                    if (morning.TryEnqueue(new ShopVisit(surplus))) scope.State["next"] = (long)morning.Day + 3;
                });
            }, initiallyActive: true)));
    }
}
