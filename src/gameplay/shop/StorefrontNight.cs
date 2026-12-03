using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    private readonly Dictionary<ResourceId, int> scheduledVandalism = new();
    private int shopperDay, supplierDay, criminalDay;
    private bool butcherOffered;
    public bool ButcherHuntCompleted { get; private set; }
    internal bool HasShopperReferral(int day) => shopperDay == day;
    public void OfferButcherHunt() { RequireSessionThread(); butcherOffered = true; InvalidateNightServiceQuotes(); }
    public void ScheduleVandalism(ResourceId cause, int day)
    {
        RequireSessionThread();
        if (day < Day || string.IsNullOrEmpty(cause.Id)) throw new ArgumentOutOfRangeException(nameof(day));
        scheduledVandalism[cause] = day;
    }
    private void WriteStorefront(JObject data)
    {
        var schedule = new JObject();
        foreach (var pair in scheduledVandalism) schedule[pair.Key.FullId] = pair.Value;
        data["storefront"] = new JObject
        {
            ["schedule"] = schedule,
            ["shopper"] = shopperDay,
            ["supplier"] = supplierDay,
            ["criminal"] = criminalDay,
            ["huntOffered"] = butcherOffered,
            ["huntDone"] = ButcherHuntCompleted
        };
    }
    private void ReadStorefront(JObject data)
    {
        scheduledVandalism.Clear();
        if (data["storefront"] is not JObject state) return;
        foreach (var entry in ((JObject)state["schedule"]).Properties()) scheduledVandalism.Add(ResourceId.Parse(entry.Name), (int)entry.Value);
        shopperDay = state.Value<int>("shopper"); supplierDay = state.Value<int>("supplier"); criminalDay = state.Value<int>("criminal");
        butcherOffered = state.Value<bool>("huntOffered"); ButcherHuntCompleted = state.Value<bool>("huntDone");
    }
    private static void RegisterOptionalServices(DefinitionWriter<NightServiceDefinition> w)
    {
        void Add(string key, Func<ShopSession, long> cost, Action<ShopSession> consume, Func<ShopSession, bool> available, bool mandatory = false)
        {
            var id = Service(key);
            w.Register(new NightServiceDefinition(id, w.Texts.Bind(id, "name"), cost, (s, paid) => { if (paid) consume(s); }, available, mandatory)
            { Mandatory = mandatory, EarnsNetworkFavor = key is "buyer_referral" or "seller_referral" or "criminal_network" or "wild_fixer" });
        }
        bool Unlocked(ShopSession s, string key) => s.IsServiceUnlocked(Service(key));
        Add("security_informant", s => 10, s =>
        {
            var warning = s.Investigation.InspectionDaysRemaining switch { 3 => "two_days", 2 => "tomorrow", 1 => "imminent", _ => null };
            if (warning != null) s.AddNightReportLine(w.Texts.Bind(Service("security_informant"), warning));
        }, s => Unlocked(s, "security_informant"));
        Add("buyer_referral", s => 10, s => s.shopperDay = s.Day + 1, s => Unlocked(s, "buyer_referral"));
        Add("seller_referral", s => 10, s => s.supplierDay = s.Day + 1, s => Unlocked(s, "seller_referral"));
        Add("criminal_network", s => 45, s => { s.criminalDay = s.Day + 1; s.criminalNextNight = s.Day + 4; },
            s => Unlocked(s, "criminal_network") && s.Day >= s.criminalNextNight);
        var fixer2 = new ResourceId("ps", "network_upgrade", "wild_fixer2");
        var fixer3 = new ResourceId("ps", "network_upgrade", "wild_fixer3");
        int Tier(ShopSession s) => s.Get<NetworkAccount>().HasNetworkUpgrade(fixer3) ? 3 : s.Get<NetworkAccount>().HasNetworkUpgrade(fixer2) ? 2 : 1;
        Add("wild_fixer", s => Tier(s) switch { 3 => 70, 2 => 45, _ => 25 }, s =>
        {
            int tier = Tier(s);
            s.Investigation.ReduceCrime(tier == 3 ? 25 : tier == 2 ? 20 : 15, tier == 3 ? 400 : tier == 2 ? 150 : 50);
            s.AddNightReportLine(w.Texts.Bind(Service("wild_fixer"), "used"));
        }, s => Unlocked(s, "wild_fixer"));
        var protection = w.Texts.Bind(Service("cartel_protection"), "protected");
        Add("cartel_protection", s => 0, s => s.AddNightReportLine(protection), s => s.UnderCartelProtection, true);
        Add("debris_removal", s => 50, s => s.hiredCrew = true, s => s.Storage.Placed.Any(p => p.Item.TryGet<NightDebris>(out var pile) && pile.RequiresCrew));
        Add("butcher_hunt", s => 500, s =>
        {
            s.ButcherHuntCompleted = true;
            s.AddNightReportLine(w.Texts.Bind(Service("butcher_hunt"), "completed"), w.Texts.Bind(new ResourceId("ps", "wanted_notice", "wanted2"), "name"));
        }, s => s.butcherOffered && !s.ButcherHuntCompleted);
    }
    internal static void RegisterReferrals(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.StoryEvents, (w, results) =>
        {
            var shoppers = new ShowcaseVisitors(results.Get(BuiltInFlows.Categories));
            w.Register(StoryEventDefinition.Listen(new ResourceId("ps", "story", "shop/referrals"), StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.GeneratingCustomers, day =>
                {
                    if (shop.shopperDay == day.Day) shoppers.AddShopperReferral(shop, day);
                    if (shop.supplierDay == day.Day)
                    {
                        var options = OpeningSuppliers.Pool;
                        day.Enqueue(new ShopVisit(OpeningSchedule.Customer(options[GameplayRandom.Current.Next(options.Length)])));
                    }
                    if (shop.criminalDay == day.Day)
                    {
                        shop.Player.Reputation.ForFaction(FactionRanks.Market).Change(2);
                        day.Enqueue(new ShopVisit(OpeningSchedule.Customer(GameplayRandom.Current.Next(2) == 0 ? "criminalBuyerThief" : "criminalBuyerMerc")));
                    }
                });
            }, initiallyActive: true));
        });
    }
    private void ResolveStorefrontNight()
    {
        ResolveInsurance(insuredTonight);
        if (lastOutingDay != Day || hiredCrew)
        {
            var piles = new List<NightDebris>();
            foreach (var placement in Storage.Placed)
                if (placement.Item.TryGet<NightDebris>(out var pile) && (pile.RequiresCrew ? hiredCrew : lastOutingDay != Day))
                {
                    piles.Add(pile);
                    if (pile.RequiresCrew) hiredCrew = false;
                }
            foreach (var pile in piles) pile.ClearNight(this);
        }
        var janitor = Service("janitorial");
        if (scheduledVandalism.Count != 0)
            foreach (var action in scheduledVandalism.Where(p => p.Value <= Day).ToArray())
            {
                scheduledVandalism.Remove(action.Key);
                Vandalized = true; lastVandalism = Day;
                AddNightReportLine(Texts.Bind(action.Key, "vandalism"));
            }
        if (!Vandalized && Day - lastVandalism >= 2)
            foreach (var faction in Player.Reputation.Standings)
            {
                if (faction.Amount > -20 || GameplayRandom.Current.Next(100) >= Math.Abs(faction.Amount) / 5) continue;
                Vandalized = true; lastVandalism = Day;
                AddNightReportLine(Texts.Bind(janitor, faction.Faction.Source == ResourceId.VanillaSource && faction.Faction.Id is "lower_level" or "security" or "upper_level" or "revolution" or "cartel" ? faction.Faction.Id : "generic"));
                break;
            }
        if (Vandalized) AddNightReportLine(Texts.Bind(janitor, "graffiti"));
    }
}
