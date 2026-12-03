using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class RegularVisitors
{
    private static readonly (string Id, int Early, int Middle, int Late)[] entries = {
        ("merchant",100,100,100), ("addictGeneralBarter",75,30,1), ("normalFoodBarter",75,30,1), ("miner",100,100,100),
        ("shadyPharma",50,50,50), ("lowerLevelChemist",150,150,150), ("spacerFood",100,100,100), ("spacerFoodVariety",100,100,100),
        ("spacerAmenityVariety",100,100,100), ("junker",100,80,60), ("scavGeneral",200,200,200), ("scavCrate",150,150,150),
        ("waterSeller",100,100,100), ("scavBlood",100,66,33), ("scavStamp",70,70,70), ("mercenaryBuyer",100,100,100),
        ("foodBankBuyer",50,50,50), ("scavInspectable",100,100,100)
    };
    private static string UpperGuest() => GameplayRandom.Current.Next(230) switch
    {
        < 100 => "upperLowerVisitor", < 150 => "upperLowerVisitorLuxury", < 200 => "cluelessTouristBuyer", _ => "brokeUpperLevel"
    };
    private static string MarketGuest(ShopSession shop)
    {
        int thiefWeight = shop.Attractiveness < 400 ? 75 : shop.Attractiveness < 650 ? 50 : 25;
        int pick = GameplayRandom.Current.Next(100 + 2 * thiefWeight);
        return pick < 50 ? "thief" : pick < 100 ? "shadyMerchant" : pick < 100 + thiefWeight ? "pettyThief" : "foodThief";
    }

    internal static bool TryDrawUpper(GenerateShopCustomers day) => TryDraw(day, UpperGuest);

    private static bool TryDraw(GenerateShopCustomers day, Func<string> pick)
    {
        for (int i = 0; i < 50; i++)
        {
            var id = OpeningSchedule.Customer(pick());
            if (day.CanDrawRegular(id) && day.TryEnqueueRegular(new ShopVisit(id))) return true;
        }
        return false;
    }

    private static int GenerateFactionGuests(ShopSession shop, GenerateShopCustomers day, int count)
    {
        var rep = shop.Player.Reputation;
        double market = rep.ForFaction(FactionRanks.Market).Amount, upper = rep.ForFaction(FactionRanks.Upper).Amount;
        double revolution = rep.ForFaction(FactionRanks.Revolution).Amount;
        int marketChance = market switch { < 0 => 4, < 25 => 7, < 50 => 14, _ => 17 };
        long upperChance = (upper >= 50 ? 15L : upper >= 25 ? 12L : 8L) + shop.Player.Properties.GetOrDefault(ShopReputationProperties.UpperVisitorChanceAdjustment);
        int revolutionChance = shop.Player.Properties.GetOrDefault(ShopReputationProperties.RevolutionBuyerBoycott) ? 0 :
            revolution switch { >= 50 => 9, >= 25 => 6, >= 0 => 3, _ => 2 };
        int remaining = count;
        var random = GameplayRandom.Current;
        for (int i = 0; i < count; i++)
        {
            bool admitted;
            if (random.Next(100) < marketChance) admitted = TryDraw(day, () => MarketGuest(shop));
            else if (random.Next(100) < upperChance) admitted = TryDrawUpper(day);
            else if (random.Next(100) < revolutionChance)
                admitted = day.TryEnqueueRegular(new ShopVisit(OpeningSchedule.Customer("revolutionaryBuyer")));
            else continue;
            if (admitted) remaining--;
        }
        return remaining;
    }

    internal static int Count(ShopSession shop)
    {
        int appeal = shop.Get<ShopNightServices>().Vandalized ? 0 : shop.Attractiveness;
        int count = (appeal >= 200 ? 1 : 0) + (appeal >= 250 ? 1 : 0) + (appeal >= 500 ? 1 : 0);
        return shop.RegularVisitorCount(count);
    }

    internal static int TokenChance(ShopSession shop)
    {
        int count = 0;
        foreach (var placed in shop.GetGrid(ShopArea.DisplayCase).Placed)
            if (placed.Item.Definition.Id.Equals(ShopStoryContent.Token)) count++;
        return count * 20;
    }

    internal static IEnumerable<(Items.IGameItem Item, IDisplayVisitor Rule, ResourceId Customer)> DisplayVisitors(ShopSession shop)
    {
        var seen = new HashSet<ResourceId>();
        foreach (var placement in shop.GetGrid(ShopArea.DisplayCase).Placed)
            if (placement.Item.TryGet<IDisplayVisitor>(out var rule) && seen.Add(rule.Customer))
                yield return (placement.Item, rule, rule.SelectCustomer(shop));
    }

    internal static void Generate(ShopSession shop, GenerateShopCustomers day)
    {
        int count = Count(shop);
        int chance = TokenChance(shop);
        if (count > 0 && chance > 0 && GameplayRandom.Current.Next(100) < chance)
        {
            var visitor = OpeningSchedule.Customer("scavGeneral");
            if (shop.Catalog.TryGetCustomer(visitor, out _) && day.TryEnqueue(new ShopVisit(visitor))) count--;
        }
        if (count > 0 && WaterMerchants.Sign(shop) != null && GameplayRandom.Current.Next(100) < 75 &&
            day.TryEnqueue(new ShopVisit(OpeningSchedule.Customer(WaterMerchants.Supplier(shop))))) count--;
        foreach (var display in DisplayVisitors(shop))
        {
            var rule = display.Rule;
            day.TrackDisplayVisit(display.Customer);
            bool arrived = count > 0 && !day.Contains(display.Customer) && GameplayRandom.Current.Next(100) < rule.Chance(shop) &&
                day.TryEnqueue(new ShopVisit(display.Customer) { Attraction = display.Item.Definition.Id });
            if (arrived) count--;
        }
        if (shop.SkipIntro ? day.Day == 1 : day.Day <= 13) return;
        if (count <= 0) return;
        count = GenerateFactionGuests(shop, day, count);
        var eligible = new List<(ResourceId Id, int Weight)>();
        int total = 0;
        foreach (var entry in entries)
        {
            var id = OpeningSchedule.Customer(entry.Id);
            if (!day.CanDrawRegular(id)) continue;
            int weight = shop.Attractiveness < 400 ? entry.Early : shop.Attractiveness < 650 ? entry.Middle : entry.Late;
            eligible.Add((id, weight)); total += weight;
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
