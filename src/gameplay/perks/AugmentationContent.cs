using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Gameplay;

internal static class AugmentationContent
{
    private static readonly ResourceId[] editable = Array.ConvertAll(new[] { "awful_negotiator", "alert", "diplomatic", "intimidating", "nicotine_addiction", "narcotic_addiction", "alcohol_addiction", "blabbermouth", "minimalist", "ascetic", "agoraphobia", "proficient_scavenger", "careful_scavenger", "gambling_addiction", "short_sleeper", "illiterate" },id => new ResourceId("ps","perk",id));
    internal static bool IsEditablePerk(ResourceId id) => Array.IndexOf(editable,id) >= 0;
    internal static readonly ResourceId Scanner = StockItem.Item("aug_scanner");
    internal static readonly string Ended = new ResourceId("ps","story_flag","aug_all_clear").FullId;
    private static readonly ResourceId smuggler = new("ps","customer","hypertech_smuggler");
    private static readonly ResourceId referral = new("ps","network_upgrade","hypertech_smuggler");
    private static readonly ResourceId service = new("ps","store_service","hypertech_smuggler");
    private static readonly string due = new ResourceId("ps","story_flag","hypertech_delivery").FullId;
    private static readonly string available = new ResourceId("ps","story_flag","hypertech_reorder").FullId;
    private static readonly ResourceId[] goods = Array.ConvertAll(new[] { "hypertech_electronic","energy_credit_hyp",
        "turbo_booster_hypertech","hypertech_bay","mind_reprogrammer","system_uncapped_neural_core" },StockItem.Item);
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items,(w,results) =>
        {
            Shop.AugScanner.Register(w); Shop.DealMaker.Register(w); MindReprogrammer.Register(w);
            HypertechEquipment.Register(w,results.Get(ModuleAffixes.Definitions));
        });
        plan.OnRegister(BuiltInFlows.NetworkUpgrades,w => w.Register(new NetworkUpgradeDefinition(referral,
            w.Texts.ForSource(w.Source).Bind(referral,"title","Hypertech smuggler referral"),2500)
            { ApplyToShop = shop =>
              {
                  shop.IntroduceService(service);
                  SetDelivery(shop);
              } }));
        plan.OnRegister(BuiltInFlows.NightServices,w => w.Register(new NightServiceDefinition(service,
            w.Texts.ForSource(w.Source).Bind(service,"name","Hypertech smuggler"),_=>500,(shop,paid) =>
            { if (paid) SetDelivery(shop); }, shop => shop.IsServiceUnlocked(service) &&
                shop.Day >= shop.Player.Get<StoryFlags>().Get<int>(available))));
        plan.OnRegister(BuiltInFlows.Customers,w =>
        {
            TextRef L(string field,string english) => w.Texts.ForSource(w.Source).Bind(smuggler,field,english);
            var name = L("name","Smuggler"); var greeting = L("greeting","I have a shipment for you.");
            var offer = L("offer","Take a look.");
            var visitor = CustomerDefinition.Invited(smuggler,"Smuggler",_ => {});
            visitor.LocalizedName = name; visitor.Trade = new CustomerTrade(){ AllowsBargaining=false };
            CustomerReception.Configure(visitor);
            visitor.Extend((shop,visit) =>
            {
                CustomerPortraits.BlackMarket(visit);
                visit.Set<IConversation>(new Conversation("greeting",key => key=="greeting"
                    ? new DialogueLine(name,greeting,"offer") : new DialogueLine(name,offer,leave:() => Stock(shop)),true));
                if (visit.Get<ICounterSecuritySubject>() is CounterSecuritySubject security)
                    security.InterceptReport = c => { if (shop.IsServiceUnlocked(service)) shop.SetServiceUnlocked(service,false); return false; };
            });
            w.Register(visitor);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents,w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps","story","hypertech_smuggler"),ShopSession.StoreScene,scope =>
        {
            var shop = scope.Scene<ShopSession>();
            scope.On(shop.GeneratingCustomers,day =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                int delivery = flags.Get<int>(due);
                if (delivery <= 0 || day.Day < delivery || !shop.IsServiceUnlocked(service)) return;
                if (day.TryEnqueue(new ShopVisit(smuggler))) flags.Set(due,0);
            });
        }, initiallyActive: true)));
        AugVisitors.Configure(plan);
    }
    private static void SetDelivery(ShopSession shop)
    {
        var flags = shop.Player.Get<StoryFlags>();
        flags.Set(due,shop.Day + 1); flags.Set(available,shop.Day + 6);
    }
    private static void Stock(ShopSession shop)
    {
        var remaining = new List<ResourceId>(goods);
        for (int i = 0; i < 5; i++)
        {
            int index = GameplayRandom.Current.Next(remaining.Count);
            var item = remaining[index];
            shop.OfferCounterItem(item);
            if (item.Equals(goods[3]) || item.Equals(goods[4]) || item.Equals(goods[5])) remaining.RemoveAt(index);
        }
    }
}
