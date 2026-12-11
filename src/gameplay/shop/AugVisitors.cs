using ProbablyOverhaul.NewGame;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public enum CustomerIdleMotion { Normal, Still, Shake }
public interface ICustomerIdle : IComponent { CustomerIdleMotion Motion { get; } }

internal static class AugVisitors
{
    private sealed class Idle : ICustomerIdle
    {
        public CustomerIdleMotion Motion { get; }
        internal Idle(CustomerIdleMotion motion) => Motion = motion;
    }
    private sealed class AugIdentity : ICustomerIdentity
    {
        public bool IsSecurityOfficer => false;
        public bool IsAug => true;
    }
    private static readonly ResourceId med = new("ps","customer","aug_med"), material = new("ps","customer","aug_material");
    private static readonly ResourceId officer = new("ps","customer","aug_all_clear");
    private static readonly ResourceId medical = StockItem.Category("medical"), materials = StockItem.Category("material"), guns = StockItem.Category("firearm");
    private static readonly ResourceId[] factions = { FactionRanks.Upper, FactionRanks.Market, FactionRanks.Lower };
    private static readonly string presence = Flag("aug_presence"), disguised = Flag("aug_disguise"), killed = Flag("aug_killed");
    internal static readonly string NextVisit = Flag("next_aug_visit");
    private static readonly string profile = Flag("aug_profile"), face = Flag("aug_portrait"), motion = Flag("aug_motion");
    private static readonly Idle[] idle = { new(CustomerIdleMotion.Normal), new(CustomerIdleMotion.Still), new(CustomerIdleMotion.Shake) };
    private static readonly AugIdentity identity = new();
    private static readonly CounterAimReaction overtReaction = CounterAimReaction.RandomLines(true);
    private static string Flag(string key) => new ResourceId("ps","story_flag",key).FullId;
    private static int Pick(int count) => GameplayRandom.Current.Next(count);
    private static readonly ResourceId permit = new("ps","item","business_permit");
    private static readonly string[] portraitGroups = { "upper", "black_market", "lower", "scavenger", "farmer", "chef", "medic", "engineer", "mercenary", "scientist" };
    private static readonly int[] male = {9,6,11,13,4,3,1,6,4,2}, female = {13,5,14,14,2,2,1,2,4,2};

    internal static void Configure(RegistrationPlan plan)
    {
        BusinessPermit.Configure(plan,permit);
        plan.OnRegister(BuiltInFlows.Customers,(w,r) =>
        {
            var categories = r.Get(BuiltInFlows.Categories);
            void Buyer(ResourceId id, params ResourceId[] wanted)
            {
                var interests = new CustomerInterests(wanted.Select(categories.Get));
                var customer = CustomerDefinition.Invited(id,"Customer",_ => {});
                var script = new AugBuyerDialogue(w, id);
                customer.LocalizedName = script.Civilian;
                customer.Trade = new CustomerTrade((_,item) => interests.Accepts(item) ? TradeValue.Of(item) : null,
                    _ => GameplayRandom.Current.Next(150,251), acceptsRetailMarkup:true);
                CustomerReception.Configure(customer);
                customer.Extend((shop,visit) =>
                {
                    var data = visit.Data;
                    int intro = shop.Player.Get<StoryFlags>().Get(ShopStoryContent.AugIntroducedDay,12);
                    int tier = (int)(data[profile] ??= Tier(shop.Day-intro));
                    int faction = (int)(data["faction"] ??= Pick(3));
                    if (data[face] == null)
                    {
                        bool mismatch = tier >= 2 && Pick(100)<20;
                        bool augmented = Pick(100)<Math.Clamp(45-tier*5,25,40) || tier<=2 && !mismatch && shop.Day-intro<=7;
                        int type = mismatch ? Other(faction,augmented?3:portraitGroups.Length) : faction;
                        data[face] = Portrait(type,augmented).FullId;
                        data[motion] = Pick(100)<25 ? 1 : Pick(100)<5 ? 2 : 0;
                    }
                    ApplyLook(visit);
                    if (tier == 4) visit.Set(overtReaction);
                    var standing = new FactionTradeReputation(factions[faction]);
                    visit.Set<ICustomerFaction>(standing);
                    visit.Set<ITradeReputation>(standing);
                    visit.Set<ITradeStandingForecast>(standing);
                    visit.Set<ICustomerInterests>(interests);
                    script.Attach(visit,tier,faction);
                });
                w.Register(customer);
            }
            Buyer(med,medical); Buyer(material,materials,StockItem.Category("energy_cell"));
            var clear = CounterMerchants.Visitor(w,officer,"Security officer",CustomerPortraits.Security,4,
                shop => { if (!shop.Player.Get<ITradePermits>().Has(guns,1)) shop.Player.Get<StoryFlags>().Set(ShopStoryContent.SidearmUnlocked,false); },
                dismissable:false,nextLine:(shop,i) => i==2 && shop.Player.Get<ITradePermits>().Has(guns,1) ? 4 : i==3 ? 5 : i+1);
            CustomerReception.Configure(clear);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents,w => w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","aug_visitors"),ShopSession.StoreScene,scope =>
        {
            var shop = scope.Scene<ShopSession>();
            var flags = shop.Player.Get<StoryFlags>();
            void RestoreLook()
            {
                if (shop.CurrentVisit is { } visit && (bool?)visit.Data[disguised] == true) ApplyLook(visit);
            }
            RestoreLook();
            scope.On(shop.CustomerArrived,_=>RestoreLook());
            scope.On(shop.Events.GetEvent<GenerateShopCustomers>(),queue => Generate(shop,flags,queue));
            scope.On(shop.Get<CounterSecuritySession>().CounterActions,action =>
            {
                if (action.Action != CounterAction.Shoot || action.Outcome != SecurityOutcome.Aug) return;
                action.Customer.Data[killed] = true;
                shop.RecordBusiness(BusinessStatEvent.AugShot);
                flags.Set(presence,Math.Max(0,flags.Get(presence,15)-(shop.Get<RunOpening>().Difficulty?.AugKillPresenceDrop ?? 25)));
            });
            scope.On(shop.CustomerDeparted,depart =>
            {
                var visit = depart.Visit;
                if (visit.TryGet<ICustomerIdentity>(out var subject) && subject.IsAug && (bool?)visit.Data[killed]!=true)
                    flags.Set(presence,(int)Math.Min(int.MaxValue,(long)flags.Get(presence,15)+(shop.Get<RunOpening>().Difficulty?.AugEscapePresenceRise ?? 10)));
            });
        },initiallyActive:true)));
    }
    private static int Tier(int sinceIntro)
    {
        double t = Math.Clamp((sinceIntro-7)/100d,0,1);
        int roll = Pick(100);
        if (roll<5+70*t) return 1;
        if (roll<20+80*t) return 2;
        return roll<60+40*t ? 3 : 4;
    }
    private static int Other(int own,int count) { int i = Pick(count-1); return i>=own ? i+1 : i; }
    private static ResourceId Portrait(int type,bool augmented)
    {
        bool isMale = Pick(2)==0;
        int variant = Pick(augmented ? 3 : (isMale ? male : female)[type]) + 1;
        string role = augmented ? "augmented" : "ordinary";
        string gender = isMale ? "male" : "female";
        return new ResourceId("ps", "sprite", $"shop_visitor/{portraitGroups[type]}/{role}/{gender}/{variant}");
    }
    private static void ApplyLook(ShopVisit visit)
    {
        visit.Set<ICustomerIdentity>(identity);
        visit.Set<ICustomerIdle>(idle[(int)visit.Data[motion]]);
        if (visit.Data[face] is { } id) visit.Set<ICustomerPortrait>(new CustomerPortrait(ResourceId.Parse((string)id)));
    }
    private static void Disguise(ShopVisit visit)
    {
        var data = visit.Data;
        int faction = visit.TryGet<ICustomerFaction>(out var group) ? Array.IndexOf(factions,group.Faction) : 2;
        if (faction<0) faction = 2;
        int roll = Pick(100);
        data[disguised] = true;
        data[motion] = roll<35 || roll>=75 && roll<85 ? 1 : roll<55 ? 0 : 2;
        if (roll<35 || roll>=85 && roll<95) data[face] = Portrait(Other(faction,portraitGroups.Length),false).FullId;
        else if (roll<55 || roll>=75) data[face] = Portrait(faction,true).FullId;
        ApplyLook(visit);
    }
    private static void Generate(ShopSession shop,StoryFlags flags,GenerateShopCustomers queue)
    {
        if (!flags.Get<bool>(ShopStoryContent.AugIntroduced) || flags.Get<bool>(AugmentationContent.Ended)) return;
        int intro = flags.Get(ShopStoryContent.AugIntroducedDay,12);
        bool menace = intro==1;
        int elapsed = queue.Day-intro;
        if (!menace && elapsed is 1 or 6) { queue.Enqueue(new ShopVisit(med)); return; }
        int permitDay = flags.Get<int>(BusinessPermit.BoughtDay);
        if (!menace && elapsed>=50 && permitDay>0 && queue.Day-permitDay>=25 && flags.Get(presence,15)==0)
        {
            if (queue.TryEnqueue(new ShopVisit(officer))) flags.Set(AugmentationContent.Ended,true);
            return;
        }
        int next = flags.Get<int>(NextVisit);
        if (next<=0) { next = intro+6+GameplayRandom.Current.Next(6,9); flags.Set(NextVisit,next); }
        if (queue.Day<next) return;
        flags.Set(NextVisit,queue.Day+GameplayRandom.Current.Next(6,9));
        if (Pick(100)<80)
        {
            // Generation runs once per opening. Sample among this day's eligible occurrences without copying the queue.
            ShopVisit market = null, display = null;
            int events = 0, showcases = 0;
            foreach (var visit in queue.PendingVisits)
            {
                if (visit.Attraction is not ResourceId origin || !visit.TryGet<ICustomerInterests>(out var interests) ||
                    !interests.WantedCategories.Any(c => c.Id.Equals(medical) || c.Id.Equals(materials)) ||
                    visit.TryGet<ICustomerIdentity>(out var person) && (person.IsAug || person.IsSecurityOfficer) ||
                    visit.TryGet<ICustomerFaction>(out var faction) && (faction.Faction.Equals(FactionRanks.Revolution) || faction.Faction.Equals(FactionRanks.Security)) ||
                    visit.TryGet<IConversation>(out var dialogue) && !dialogue.AllowsDismiss) continue;
                if (origin.Kind=="market_event" && Pick(++events)==0) market=visit;
                if (origin.Kind=="category" && (origin.Equals(medical)||origin.Equals(materials)) && Pick(++showcases)==0) display=visit;
            }
            if (market!=null) { Disguise(market); return; }
            if (display!=null)
            {
                var extra = new ShopVisit(display.Customer){Attraction=display.Attraction};
                if (queue.TryEnqueue(extra)) { Disguise(extra); return; }
            }
        }
        queue.Enqueue(new ShopVisit(Pick(2)==0?med:material));
    }
}
