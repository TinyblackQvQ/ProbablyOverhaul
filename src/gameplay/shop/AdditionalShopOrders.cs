using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Shop;

internal static class AdditionalShopOrders
{
    private static ResourceId Order(string id) => new("ps","shop_order",id);
    private static readonly string[] rare = { "black_injector","blue_blood_bag","stun_gun","box_tampon","bottled_water_premium","skincare_cream" };
    private static readonly string[] charity = { "processed_meat","toothpaste","toilet_paper" };
    private static readonly string[] workers = { "caffeine_pill","energy_drink","zerochew" };
    private static readonly (int Day,ResourceId Order)[] milestones =
    {
        (4,Order("unique_mother_galaxy_blend")),(6,Order("unique_butcher_cleaver")),(8,Order("unique_lun_snackbar")),
        (10,Order("unique_landlord_special")),(14,Order("unique_sawyer_beer")),(18,Order("unique_jackson_energy")),
        (22,Order("unique_landlord_special2")),(26,Order("unique_sawyer_crowbar")),(31,Order("unique_lun_retirement")),
        (36,Order("unique_landlord_special3")),(42,Order("unique_upper_petmeat"))
    };
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.ShopOrders,w =>
        {
            void Add(string id,string faction,string item,int count,int duration,int credits,int reputation,
                string series=null,double minimum=0,double maximum=0)
            {
                var target=StockItem.Item(item);
                var key=Order(id);
                var type=series==null ? key : Order(series);
                var name=w.Texts.Bind(target,"name");
                var definition=new ShopOrderDefinition(key,new ResourceId("ps","faction",faction),
                    series is "upper_rare" or "upper_charity" ? name : w.Texts.Bind(type,"title"),
                    w.Texts.Bind(type,"description"),count,duration,credits,reputation,i=>i.Definition.Id.Equals(target),
                    available: s => s.Get<ShopOrderBoard>().AcceptingRequests.Value, quoteCredits: series == null ? null : Quote)
                {
                    Requester=w.Texts.Bind(type,"requester"),RequestedGoods=name
                };
                long Quote(ShopSession s)
                {
                    var sample=s.ItemFactory.Create(target);
                    try { return (long)(sample.UnitValue*count*(minimum+(maximum-minimum)*GameplayRandom.Current.NextDouble())); }
                    finally { sample.Destroy(); }
                }
                w.Register(definition);
            }
            Add("meteor_ll","lower_level","eng_box",1,3,350,10);
            Add("meteor_ul","upper_level","eng_box",1,3,500,5);
            Add("sec_evidence","security","evidence_box",1,3,400,10);
            Add("bm_evidence","black_market","evidence_box",1,3,700,5);
            Add("unique_georgio_tp","lower_level","toilet_paper",4,7,200,1);
            Add("unique_butcher_cleaver","lower_level","kitchen_cleaver",1,7,162,0);
            Add("unique_sawyer_beer","black_market","red_beer",6,5,162,2);
            Add("unique_lun_snackbar","lower_level","li_eat_snackbar",4,14,136,1);
            Add("unique_sawyer_crowbar","black_market","crowbar",1,14,150,1);
            Add("unique_jackson_energy","lower_level","energy_drink",4,14,144,1);
            Add("unique_landlord_special","upper_level","scrap_metal",5,7,70,0);
            Add("unique_landlord_special2","upper_level","common_electronic",3,12,148,0);
            Add("unique_landlord_special3","upper_level","kotton_fabric",2,12,195,0);
            Add("unique_lun_retirement","security","raw_meat",1,14,278,2);
            Add("unique_upper_petmeat","upper_level","raw_meat",2,14,636,2);
            Add("unique_mother_galaxy_blend","lower_level","galaxy_blend",3,14,112,2);
            foreach (var id in rare) Add("upper_rare/"+id,"upper_level",id,1,7,0,2,"upper_rare",1.5,2);
            foreach (var id in charity) Add("upper_charity/"+id,"upper_level",id,3,6,0,5,"upper_charity",1.2,1.3);
            foreach (var id in workers) Add("lower_worker/"+id,"lower_level",id,3,9,0,1,"lower_worker",1.5,1.5);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents,w=>w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","market/local_requests"),
            ShopSession.StoreScene,scope=>
            {
                var shop=scope.Scene<ShopSession>();
                var upper=Array.ConvertAll(rare,i=>Order("upper_rare/"+i));
                var relief=Array.ConvertAll(charity,i=>Order("upper_charity/"+i));
                var workersOrders=Array.ConvertAll(workers,i=>Order("lower_worker/"+i));
                void Offer(ResourceId[] pool)
                {
                    if (shop.Get<ShopOrderBoard>().Orders.Any(o=>!o.Delivered && o.LastDay>=shop.Day && Array.IndexOf(pool,o.Definition.Id)>=0)) return;
                    shop.Get<ShopOrderBoard>().TryIssueOrder(pool[GameplayRandom.Current.Next(pool.Length)]);
                }
                void Routine(bool forceWorker)
                {
                    var random=GameplayRandom.Current;
                    var r=shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Upper).Amount;
                    if (random.Next(100)<(r>=25?12:r < -25?4:8)) Offer(random.Next(100)<75 ? upper : relief);
                    r=shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Lower).Amount;
                    if (forceWorker || random.Next(100)<(r>=25?6:r < -25?2:4)) Offer(workersOrders);
                }
                scope.On(shop.Get<NetworkAccount>().NetworkUpgradePurchased,p=>
                {
                    if (!p.Upgrade.Equals(MarketOrders.Access)) return;
                    shop.Get<ShopOrderBoard>().TryIssueOrder(Order("unique_georgio_tp")); Routine(true);
                });
                scope.On(shop.Get<ShopOrderBoard>().OrderDayStarted,morning=>
                {
                    var purchased=shop.Get<NetworkAccount>().PurchasedOn(MarketOrders.Access);
                    if (!purchased.HasValue || !shop.Get<RunOpening>().SkipIntro && morning.Day<=8) return;
                    Routine(false);
                    if (!shop.Get<RunOpening>().Endless)
                        foreach (var entry in milestones)
                            if ((long)morning.Day+purchased.Value==entry.Day) shop.Get<ShopOrderBoard>().TryIssueOrder(entry.Order);
                });
            },initiallyActive:true)));
    }
}
