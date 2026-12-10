using ProbablyOverhaul.Items;
using ProbablyOverhaul.Components;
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

public sealed class StorefrontSecurity : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "storefront_security");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    private readonly ShopSession ownerShop;
    internal StorefrontSecurity(ShopSession shop) => ownerShop = shop;
    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.NightServices, w =>
    {
        w.OnShopCreated(static shop => shop.Set(new StorefrontSecurity(shop)));
        w.OnShopCreated(shop => shop.NightItemsCompleted += s => s.Get<StorefrontSecurity>().ResolveStorefrontNight());
    });


    private readonly Dictionary<ResourceId, int> scheduledVandalism = new();
    private int shopperDay, supplierDay, criminalDay;
    private bool butcherOffered;
    public bool ButcherHuntCompleted { get; private set; }
    internal bool HasShopperReferral(int day) => shopperDay == day;
    public void OfferButcherHunt() { ownerShop.RequireSessionThread(); butcherOffered = true; ownerShop.Get<ShopNightServices>().InvalidateNightServiceQuotes(); }
    public void ScheduleVandalism(ResourceId cause, int day)
    {
        ownerShop.RequireSessionThread();
        if (day < ownerShop.Day || string.IsNullOrEmpty(cause.Id)) throw new ArgumentOutOfRangeException(nameof(day));
        scheduledVandalism[cause] = day;
    }
    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = new JObject();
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
        return data;
    }
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        scheduledVandalism.Clear();
        if (data["storefront"] is not JObject state) return;
        foreach (var entry in ((JObject)state["schedule"]).Properties()) scheduledVandalism.Add(ResourceId.Parse(entry.Name), (int)entry.Value);
        shopperDay = state.Value<int>("shopper"); supplierDay = state.Value<int>("supplier"); criminalDay = state.Value<int>("criminal");
        butcherOffered = state.Value<bool>("huntOffered"); ButcherHuntCompleted = state.Value<bool>("huntDone");
    }
    internal static void RegisterOptionalServices(DefinitionWriter<NightServiceDefinition> w)
    {
        void Add(string key, Func<ShopSession, long> cost, Action<ShopSession> consume, Func<ShopSession, bool> available, bool mandatory = false)
        {
            var id = ShopNightServices.Service(key);
            w.Register(new NightServiceDefinition(id, w.Texts.Bind(id, "name"), cost, (s, paid) => { if (paid) consume(s); }, available, mandatory)
            {
                Mandatory = mandatory,
                EarnsNetworkFavor = key is "buyer_referral" or "seller_referral" or "criminal_network" or "wild_fixer",
                ScalesWithDifficulty = key is "security_informant" or "buyer_referral" or "seller_referral" or "criminal_network" or "wild_fixer"
            });
        }
        bool Unlocked(ShopSession s, string key) => s.IsServiceUnlocked(ShopNightServices.Service(key));
        Add("security_informant", s => 10, s =>
        {
            var warning = s.Get<ShopInvestigation>().InspectionDaysRemaining switch { 3 => "two_days", 2 => "tomorrow", 1 => "imminent", _ => null };
            if (warning != null) s.Get<ShopNightServices>().AddNightReportLine(w.Texts.Bind(ShopNightServices.Service("security_informant"), warning));
        }, s => Unlocked(s, "security_informant"));
        Add("buyer_referral", s => 10, s => s.Get<StorefrontSecurity>().shopperDay = s.Day + 1, s => Unlocked(s, "buyer_referral"));
        Add("seller_referral", s => 10, s => s.Get<StorefrontSecurity>().supplierDay = s.Day + 1, s => Unlocked(s, "seller_referral"));
        Add("criminal_network", s => 45, s => { s.Get<StorefrontSecurity>().criminalDay = s.Day + 1; s.Get<ShopNightServices>().criminalNextNight = s.Day + 4; },
            s => Unlocked(s, "criminal_network") && s.Day >= s.Get<ShopNightServices>().criminalNextNight);
        int Tier(ShopSession s) => s.Get<ShopPromotion>().FixerLevel.Value;
        Add("wild_fixer", s => Tier(s) switch { 3 => 70, 2 => 45, _ => 25 }, s =>
        {
            int tier = Tier(s);
            s.Get<ShopInvestigation>().ReduceCrime(tier == 3 ? 25 : tier == 2 ? 20 : 15, tier == 3 ? 400 : tier == 2 ? 150 : 50);
            s.Get<ShopNightServices>().AddNightReportLine(w.Texts.Bind(ShopNightServices.Service("wild_fixer"), "used"));
        }, s => Unlocked(s, "wild_fixer"));
        var protection = w.Texts.Bind(ShopNightServices.Service("cartel_protection"), "protected");
        Add("cartel_protection", s => 0, s => s.Get<ShopNightServices>().AddNightReportLine(protection), s => s.Get<ShopNightServices>().UnderCartelProtection, true);
        Add("debris_removal", s => 50, s => s.Get<ShopNightServices>().hiredCrew = true, s => s.Storage.Placed.Any(p => p.Item.TryGet<NightDebris>(out var pile) && pile.RequiresCrew));
        Add("butcher_hunt", s => 500, s =>
        {
            s.Get<StorefrontSecurity>().ButcherHuntCompleted = true;
            s.Get<ShopNightServices>().AddNightReportLine(w.Texts.Bind(ShopNightServices.Service("butcher_hunt"), "completed"), w.Texts.Bind(new ResourceId("ps", "wanted_notice", "wanted2"), "name"));
        }, s => s.Get<StorefrontSecurity>().butcherOffered && !s.Get<StorefrontSecurity>().ButcherHuntCompleted);
    }
    internal static void RegisterReferrals(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.StoryEvents, (w, results) =>
        {
            var shoppers = new ShowcaseVisitors(results.Get(BuiltInFlows.Categories));
            w.Register(StoryEventDefinition.Listen(new ResourceId("ps", "story", "shop/referrals"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.GeneratingCustomers, day =>
                {
                    if (shop.Get<StorefrontSecurity>().shopperDay == day.Day) shoppers.AddShopperReferral(shop, day);
                    if (shop.Get<StorefrontSecurity>().supplierDay == day.Day)
                    {
                        var options = OpeningSuppliers.Pool;
                        day.Enqueue(new ShopVisit(OpeningSchedule.Customer(options[GameplayRandom.Current.Next(options.Length)])));
                    }
                    if (shop.Get<StorefrontSecurity>().criminalDay == day.Day)
                    {
                        shop.Player.Reputation.ForFaction(FactionRanks.Market).Change(2);
                        day.Enqueue(new ShopVisit(OpeningSchedule.Customer(GameplayRandom.Current.Next(2) == 0 ? "criminalBuyerThief" : "criminalBuyerMerc")));
                    }
                });
            }, initiallyActive: true));
        });
    }
    internal void ResolveStorefrontNight()
    {
        ownerShop.Get<ShopNightServices>().ResolveInsurance(ownerShop.Get<ShopNightServices>().insuredTonight);
        if (ownerShop.lastOutingDay != ownerShop.Day || ownerShop.Get<ShopNightServices>().hiredCrew)
        {
            var piles = new List<NightDebris>();
            foreach (var placement in ownerShop.Storage.Placed)
                if (placement.Item.TryGet<NightDebris>(out var pile) && (pile.RequiresCrew ? ownerShop.Get<ShopNightServices>().hiredCrew : ownerShop.lastOutingDay != ownerShop.Day))
                {
                    piles.Add(pile);
                    if (pile.RequiresCrew) ownerShop.Get<ShopNightServices>().hiredCrew = false;
                }
            foreach (var pile in piles) pile.ClearNight(ownerShop);
        }
        var janitor = ShopNightServices.Service("janitorial");
        if (scheduledVandalism.Count != 0)
            foreach (var action in scheduledVandalism.Where(p => p.Value <= ownerShop.Day).ToArray())
            {
                scheduledVandalism.Remove(action.Key);
                ownerShop.Get<ShopNightServices>().Vandalized = true; ownerShop.Get<ShopNightServices>().lastVandalism = ownerShop.Day;
                ownerShop.Get<ShopNightServices>().AddNightReportLine(ownerShop.Texts.Bind(action.Key, "vandalism"));
            }
        if (!ownerShop.Get<ShopNightServices>().Vandalized && ownerShop.Day - ownerShop.Get<ShopNightServices>().lastVandalism >= 2)
            foreach (var faction in ownerShop.Player.Reputation.Standings)
            {
                if (faction.Amount > -20 || GameplayRandom.Current.Next(100) >= Math.Abs(faction.Amount) / 5) continue;
                ownerShop.Get<ShopNightServices>().Vandalized = true; ownerShop.Get<ShopNightServices>().lastVandalism = ownerShop.Day;
                ownerShop.Get<ShopNightServices>().AddNightReportLine(ownerShop.Texts.Bind(janitor, faction.Faction.Source == ResourceId.VanillaSource && faction.Faction.Id is "lower_level" or "security" or "upper_level" or "revolution" or "cartel" ? faction.Faction.Id : "generic"));
                break;
            }
        if (ownerShop.Get<ShopNightServices>().Vandalized) ownerShop.Get<ShopNightServices>().AddNightReportLine(ownerShop.Texts.Bind(janitor, "graffiti"));
    }
}
