using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

public sealed class RegularVisitorWeight : IContentDefinition
{
    public static ContentFlow<DefinitionWriter<RegularVisitorWeight>, PublishedDefinitions<RegularVisitorWeight>> Definitions { get; } =
        new(new ResourceId("ps", "flow", "regular_visitor_weights"));
    public ResourceId Id { get; }
    public int Early { get; }
    public int Middle { get; }
    public int Late { get; }
    public RegularVisitorWeight(ResourceId customer, int early, int middle, int late)
    {
        if (customer.Kind != "customer") throw new ArgumentException("Expected a customer ID.", nameof(customer));
        if (early < 0 || middle < 0 || late < 0) throw new ArgumentOutOfRangeException(nameof(early), "Weights must be nonnegative.");
        Id = customer;
        Early = early;
        Middle = middle;
        Late = late;
    }

    internal static void ValidateTotals(IReadOnlyDictionary<ResourceId, RegularVisitorWeight> weights)
    {
        long early = 0, middle = 0, late = 0;
        foreach (var entry in weights.Values) { early += entry.Early; middle += entry.Middle; late += entry.Late; }
        if (Math.Max(early, Math.Max(middle, late)) > int.MaxValue)
            throw new ArgumentException("Regular visitor weights exceed the random draw range.");
    }
}

internal sealed class RegularVisitors : IComponent
{
    private readonly ShopSession shop;
    private readonly IReadOnlyList<RegularVisitorWeight> entries;
    private RegularVisitors(ShopSession shop)
    {
        this.shop = shop;
        entries = shop.Catalog.Results.Get(RegularVisitorWeight.Definitions);
    }

    internal static void Register(RegistrationPlan plan)
    {
        plan.DefineDefinitions(RegularVisitorWeight.Definitions, validateAll: RegularVisitorWeight.ValidateTotals)
            .After(BuiltInFlows.Customers).Before(BuiltInFlows.StoryEvents);
        plan.OnRegister(RegularVisitorWeight.Definitions, writer =>
        {
            void Add(string id, int early, int middle, int late) =>
                writer.Register(new RegularVisitorWeight(OpeningSchedule.Customer(id), early, middle, late));
            Add("merchant", 100, 100, 100);
            Add("addictGeneralBarter", 75, 30, 1);
            Add("normalFoodBarter", 75, 30, 1);
            Add("miner", 100, 100, 100);
            Add("shadyPharma", 50, 50, 50);
            Add("lowerLevelChemist", 150, 150, 150);
            Add("spacerFood", 100, 100, 100);
            Add("spacerFoodVariety", 100, 100, 100);
            Add("spacerAmenityVariety", 100, 100, 100);
            Add("junker", 100, 80, 60);
            Add("scavGeneral", 200, 200, 200);
            Add("scavCrate", 150, 150, 150);
            Add("waterSeller", 100, 100, 100);
            Add("scavBlood", 100, 66, 33);
            Add("scavStamp", 70, 70, 70);
            Add("mercenaryBuyer", 100, 100, 100);
            Add("foodBankBuyer", 50, 50, 50);
            Add("scavInspectable", 100, 100, 100);
            writer.OnShopCreated(shop => shop.Set(new RegularVisitors(shop)));
        });
    }

    private static string UpperGuest() => GameplayRandom.Current.Next(230) switch
    {
        < 100 => "upperLowerVisitor", < 150 => "upperLowerVisitorLuxury", < 200 => "cluelessTouristBuyer", _ => "brokeUpperLevel"
    };
    private string MarketGuest()
    {
        int thiefWeight = shop.Get<ShopAttraction>().Attractiveness < 400 ? 75 : shop.Get<ShopAttraction>().Attractiveness < 650 ? 50 : 25;
        int pick = GameplayRandom.Current.Next(100 + 2 * thiefWeight);
        return pick < 50 ? "thief" : pick < 100 ? "shadyMerchant" : pick < 100 + thiefWeight ? "pettyThief" : "foodThief";
    }

    internal bool TryDrawUpper(GenerateShopCustomers day) => TryDraw(day, UpperGuest);

    private bool TryDraw(GenerateShopCustomers day, Func<string> pick)
    {
        for (int i = 0; i < 50; i++)
        {
            var id = OpeningSchedule.Customer(pick());
            if (day.CanDrawRegular(id) && day.TryEnqueueRegular(new ShopVisit(id))) return true;
        }
        return false;
    }

    private int GenerateFactionGuests(GenerateShopCustomers day, int count)
    {
        var rep = shop.Player.Get<PlayerReputation>();
        double market = rep.ForFaction(FactionRanks.Market).Amount, upper = rep.ForFaction(FactionRanks.Upper).Amount;
        double revolution = rep.ForFaction(FactionRanks.Revolution).Amount;
        int marketChance = market switch { < 0 => 4, < 25 => 7, < 50 => 14, _ => 17 };
        long upperChance = (upper >= 50 ? 15L : upper >= 25 ? 12L : 8L) + shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.UpperVisitorChanceAdjustment);
        int revolutionChance = shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RevolutionBuyerBoycott) ? 0 :
            revolution switch { >= 50 => 9, >= 25 => 6, >= 0 => 3, _ => 2 };
        int remaining = count;
        var random = GameplayRandom.Current;
        for (int i = 0; i < count; i++)
        {
            bool admitted;
            if (random.Next(100) < marketChance) admitted = TryDraw(day, MarketGuest);
            else if (random.Next(100) < upperChance) admitted = TryDrawUpper(day);
            else if (random.Next(100) < revolutionChance)
                admitted = day.TryEnqueueRegular(new ShopVisit(OpeningSchedule.Customer("revolutionaryBuyer")));
            else continue;
            if (admitted) remaining--;
        }
        return remaining;
    }

    internal int Count()
    {
        int appeal = shop.Get<ShopNightServices>().Vandalized ? 0 : shop.Get<ShopAttraction>().Attractiveness;
        int count = (appeal >= 200 ? 1 : 0) + (appeal >= 250 ? 1 : 0) + (appeal >= 500 ? 1 : 0);
        var request = new RegularVisitorAttendance(shop.Player, count, shop.Get<ShopTravel>().WentOutLastNight ? 1 : 0);
        shop.Runtime?.Events.Publish(request);
        return (int)Math.Clamp((long)request.Count - request.OutingPenalty, 0, 6);
    }

    internal int TokenChance()
    {
        int count = 0;
        foreach (var placed in shop.GetGrid(ShopArea.DisplayCase).Placed)
            if (placed.Item.Definition.Id.Equals(ShopStoryContent.Token)) count++;
        return count * 20;
    }

    internal IEnumerable<(Items.IGameItem Item, IDisplayVisitor Rule, ResourceId Customer)> DisplayVisitors()
    {
        var seen = new HashSet<ResourceId>();
        foreach (var placement in shop.GetGrid(ShopArea.DisplayCase).Placed)
            if (placement.Item.TryGet<IDisplayVisitor>(out var rule) && seen.Add(rule.Customer))
                yield return (placement.Item, rule, rule.SelectCustomer(shop));
    }

    internal void Generate(GenerateShopCustomers day)
    {
        int count = Count();
        int chance = TokenChance();
        if (count > 0 && chance > 0 && GameplayRandom.Current.Next(100) < chance)
        {
            var visitor = OpeningSchedule.Customer("scavGeneral");
            if (shop.Catalog.TryGetCustomer(visitor, out _) && day.TryEnqueue(new ShopVisit(visitor))) count--;
        }
        if (count > 0 && WaterMerchants.Sign(shop) != null && GameplayRandom.Current.Next(100) < 75 &&
            day.TryEnqueue(new ShopVisit(OpeningSchedule.Customer(WaterMerchants.Supplier(shop))))) count--;
        foreach (var display in DisplayVisitors())
        {
            var rule = display.Rule;
            day.TrackDisplayVisit(display.Customer);
            bool arrived = count > 0 && !day.Contains(display.Customer) && GameplayRandom.Current.Next(100) < rule.Chance(shop) &&
                day.TryEnqueue(new ShopVisit(display.Customer) { Attraction = display.Item.Definition.Id });
            if (arrived) count--;
        }
        if (shop.Get<RunOpening>().SkipIntro ? day.Day == 1 : day.Day <= 13) return;
        if (count <= 0) return;
        count = GenerateFactionGuests(day, count);
        var eligible = new List<(ResourceId Id, int Weight)>();
        int total = 0;
        foreach (var entry in entries)
        {
            var id = entry.Id;
            if (!day.CanDrawRegular(id)) continue;
            int weight = shop.Get<ShopAttraction>().Attractiveness < 400 ? entry.Early : shop.Get<ShopAttraction>().Attractiveness < 650 ? entry.Middle : entry.Late;
            if (weight > 0) { eligible.Add((id, weight)); total += weight; }
        }
        while (count > 0 && total > 0)
        {
            int draw = GameplayRandom.Current.Next(total);
            for (int i = 0; i < eligible.Count; i++)
            {
                var selected = eligible[i];
                if ((draw -= selected.Weight) >= 0) continue;
                if (day.TryEnqueueRegular(new ShopVisit(selected.Id))) count--;
                eligible.RemoveAt(i);
                total -= selected.Weight;
                break;
            }
        }
    }
}
