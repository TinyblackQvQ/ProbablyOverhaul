using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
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
    int AccuracyModifier { get; }
    int DodgeModifier { get; }
    void SetCondition(int remaining, int capacity);
}

public class ArmorCondition : ItemComponent, IArmorCondition, IItemUnitValue, IItemStateComponent, IItemInfoProvider
{
    private static readonly ResourceId BackpackCategory = StockItem.Category("backpack");
    private readonly int original;
    private readonly TextRef[] labels;
    private readonly string[] readings;
    public int Remaining { get; private set; }
    public int Capacity { get; private set; }
    public int Efficiency { get; }
    public int Mitigation { get; }
    public int AccuracyModifier { get; }
    public int DodgeModifier { get; }
    public bool ShowInTooltip { get; set; }
    public long UnitValue => Owner.Definition.DefaultUnitValue + (Remaining + (long)Capacity) * Efficiency / 100;
    public ArmorCondition(TextRef[] labels, int capacity, int efficiency, int mitigation, int accuracy, int dodge, bool showInTooltip = true)
    {
        this.labels = labels;
        Remaining = Capacity = original = capacity;
        Efficiency = efficiency; Mitigation = mitigation; AccuracyModifier = accuracy; DodgeModifier = dodge;
        ShowInTooltip = showInTooltip;
        readings = new[] { capacity + "/" + capacity, efficiency + "%", mitigation + "%", FormatModifier(accuracy), FormatModifier(dodge) };
    }
    public static string FormatModifier(int value) =>
        value > 0 ? "+" + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);
    public void SetCondition(int remaining, int capacity)
    {
        Owner?.Runtime?.RequireMainThread();
        if (remaining < 0 || remaining > capacity || capacity > original) throw new ArgumentOutOfRangeException();
        if (Remaining == remaining && Capacity == capacity) return;
        Remaining = remaining; Capacity = capacity;
        readings[0] = remaining + "/" + capacity;
        MarkDataChanged();
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter writer)
    {
        if (Capacity == 0 || !ShowInTooltip || Owner.Categories.Contains(BackpackCategory)) return;
        for (int i = 0; i < (Mitigation == 0 ? 2 : readings.Length); i++)
            writer.Add(new ItemInfoEntry(readings[i], labels[i].Value));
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
            var text = w.Texts.ForSource(w.Source);
            var id = new ResourceId(w.Source, "component", "armor_condition");
            var labels = Array.ConvertAll(new[] { "armor", "efficiency", "mitigation", "accuracy", "dodge" },
                field => text.Bind(id, field, char.ToUpperInvariant(field[0]) + field.Substring(1)));
            void Apply(ResourceId item, int capacity, int efficiency, int mitigation, int accuracy, int dodge, bool showInTooltip = true)
            {
                w.Items.Get(item).Extend(b =>
                {
                    var condition = new ArmorCondition(labels, capacity, efficiency, mitigation, accuracy, dodge, showInTooltip);
                    b.Add<IArmorCondition>(condition); b.Add<IItemInfoProvider>(condition); b.Add<IItemUnitValue>(condition);
                });
            }
            Apply(lining, 100, 4, 0, 0, 0);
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
                            if (rng.Next(100) < 50) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(tool);
                            if (rng.Next(100) < (abundant ? 50 : 25)) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(tool);
                        }
                        for (int i = 0; i < (abundant ? 3 : 2); i++)
                            if (rng.Next(100) < 50) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(lining);
                        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(kitchenKnife);
                    }), true));
            });
            w.Register(visitor);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "armor_surplus"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), morning =>
                {
                    if ((long?)scope.State["next"] > morning.Day || shop.GetMarketPrices() == null || Rate(shop) > -30) return;
                    if (morning.TryEnqueue(new ShopVisit(surplus))) scope.State["next"] = (long)morning.Day + 3;
                });
            }, initiallyActive: true)));
    }
}
