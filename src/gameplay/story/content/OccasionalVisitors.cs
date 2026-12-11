using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static partial class OccasionalVisitors
{
    internal static void Register(RegistrationPlan plan)
    {
        RegisterCustomers(plan);
        RegisterFugitiveReturns(plan);
        RegisterLiAndBailey(plan);
        StationInformant.Register(plan);
        plan.OnRegister(BuiltInFlows.StoryEvents,(w,results) =>
        {
            var guests = results.Get(BuiltInFlows.Customers);
            var minors = guests.Where(def => def.IsMinorVisitor).ToArray();
            var wanted = guests.Where(def => def.RandomWarrant.HasValue).ToArray();
            var scripted = new ResourceId("ps","customer","wanted4");
            w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","customers/occasional"),ShopSession.StoreScene,scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Events.GetEvent<GenerateShopCustomers>(),queue =>
                {
                    var state = scope.State;
                    var rng = GameplayRandom.Current;
                    int age = queue.Day - (shop.Get<RunOpening>().SkipIntro ? 0 : 8);
                    int minorChance = age <= 2 ? 0 : age <= 7 ? 100 : age <= 15 ? 50 : age <= 25 ? 25 : 10;
                    if (!shop.Get<RunOpening>().Endless && minorChance > 0 && (minorChance == 100 || rng.Next(100) < minorChance))
                    {
                        if (state["met"] is not JObject met) state["met"] = met = new JObject();
                        var pool = minors.Where(def => met[def.Id.FullId] == null && def.Available.Value(shop)).ToArray();
                        if (pool.Length > 0)
                        {
                            var guest = pool[rng.Next(pool.Length)];
                            if (queue.TryEnqueue(new ShopVisit(guest.Id))) met[guest.Id.FullId] = true;
                        }
                    }
                    bool hasFollowup = QueueFugitiveReturns(shop,queue);
                    if (queue.Day < (shop.Get<RunOpening>().SkipIntro ? 5 : 14) || hasFollowup || queue.Contains(scripted) || wanted.Any(def => queue.Contains(def.Id)))
                    { state["lastWanted"] = queue.Day; return; }
                    if (!shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.PostedFugitivesVisit)) return;
                    int elapsed = queue.Day - (int?)state["lastWanted"] ?? queue.Day;
                    int chance = elapsed >= 16 ? 100 : 4 + 2 * Math.Max(0,elapsed - 1);
                    if (rng.Next(100) >= chance) return;
                    var flags = shop.Player.Get<StoryFlags>();
                    var fugitives = wanted.Where(def => !flags.Get<bool>("arrested/" + def.RandomWarrant.Value.FullId) && def.Available.Value(shop)).ToArray();
                    if (fugitives.Length != 0 && queue.TryEnqueue(new ShopVisit(fugitives[rng.Next(fugitives.Length)].Id)))
                        state["lastWanted"] = queue.Day;
                });
            },initiallyActive:true));
        });
    }

    private static void RegisterCustomers(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Customers,(writer,results) =>
        {
            var categories = results.Get(BuiltInFlows.Categories);
            void Guest(string key, Action<ShopVisit> portrait, int lines, int low = 0, int high = 0, string buys = "", string sells = "", int discountPercent = 0, int bounty = 0)
            {
                var id = OpeningSchedule.Customer(key);
                var name = writer.Texts.Bind(id,"name");
                var excludes = key is "upperLevelVisitorMinor" or "minorMerc" ? new[] { categories.Get(StockItem.Category("luxury_item")) } : Array.Empty<ItemCategoryDefinition>();
                var interests = new CustomerInterests(buys.Split(new[] { ' ' },StringSplitOptions.RemoveEmptyEntries).Select(s => categories.Get(StockItem.Category(s))), excludes,
                    key == "patrolOfficer" ? new[] { results.Get(BuiltInFlows.Items).Get(StockItem.Item("caffeine_pill")) } : null);
                var stock = sells.Split(new[] { ' ' },StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Split('*')).Select(s => (Id:StockItem.Item(s[0]), Count:s.Length == 1 ? 1 : int.Parse(s[1]))).ToArray();
                var spoken = Enumerable.Range(1,lines).Select(n => writer.Texts.Bind(id,"line_" + n)).ToArray();
                var def = CustomerDefinition.Invited(id,key,shop =>
                {
                    string met=key switch { "wanted1"=>BaileyMet, "wanted2"=>"butcher.metDay", "wanted8"=>"johnSmith.metDay", _=>null };
                    if (key == "wanted7")
                    {
                        var flags = shop.Player.Get<StoryFlags>();
                        shop.CurrentVisit.Data["returning"] = flags.Get<bool>("juan.met");
                        flags.Set("juan.met", true);
                    }
                    if (met!=null && shop.Player.Get<StoryFlags>().Get(met,-1)<0)
                        shop.Player.Get<StoryFlags>().Set(met,shop.Day);
                }, depart: key == "wanted6" ? shop => ScheduleLi(shop, LiSupply, 3) : null);
                def.IsMinorVisitor = bounty == 0;
                if (bounty != 0) def.RandomWarrant = new ResourceId("ps","wanted_notice",key);
                bool cleanWater = key is "scavWaterMinor" or "annoyedEngineer" or "OldScav1";
                bool Accepts(IGameItem item)
                {
                    if (key == "annoyedEngineer" && item.Categories.Contains(StockItem.Category("food"))) return true;
                    if (key == "OldScav1" && (item.Categories.Contains(StockItem.Category("food")) || item.Categories.Contains(StockItem.Category("brevage")) || item.Categories.Contains(StockItem.Category("household_good")))) return true;
                    if (!cleanWater) return buys.Length > 0 && interests.Accepts(item);
                    if (key != "scavWaterMinor" && item.Categories.Contains(StockItem.Category("water_ration"))) return true;
                    return WaterQualityLabel.TryGetDisplayPurity(item,out int purity) && (key == "scavWaterMinor" ? WaterTestStrip.Band(purity) == 1 : WaterTestStrip.Band(purity) <= 2);
                }
                if (key is not ("radioactiveWasteCustomer" or "wanted9"))
                    def.Trade = new CustomerTrade((_,item) => Accepts(item) ? TradeValue.Of(item) : (long?)null,_ => high == 0 && key != "OldScav1" ? null : GameplayRandom.Current.Next(low,high+1),acceptsRetailMarkup:true);
                CustomerReception.Configure(def);
                def.LocalizedName = name;
                def.Extend(portrait);
                def.Extend((shop,visit) =>
                {
                    visit.Set<ICustomerInterests>(interests);
                    if (def.Trade != null)
                        visit.Set<ITradeConversation>(new TradeReplies(visit, name, stock.Length > 0, buys.Length > 0,
                            key == "wanted7" ? () => JuanAccepted(visit) : key == "wanted6" ? () => LiThanks(visit) : null));
                    if (def.RandomWarrant is { } poster)
                    {
                        visit.Set<IWantedCustomer>(new WantedCustomer(visit,bounty));
                        visit.Set(new WantedNoticeReference(poster));
                    }
                    if (discountPercent != 0) visit.Set<IWholesaleOffer>(new WholesaleOffer(discountPercent));
                    visit.Set<IConversation>(new Conversation("1",cursor =>
                    {
                        if (key == "radioactiveWasteCustomer" && cursor == "offer")
                        {
                            DialogueChoice Take(int barrels) => new(writer.Texts.Bind(id,"choice_"+barrels),"done"+barrels,() =>
                            {
                                if ((bool?)visit.Data["wasteTaken"] == true) return;
                                visit.Data["wasteTaken"] = true;
                                VisitTradeStock.Find(shop.CurrentVisit)?.WithdrawAll();
                                for (int i=0;i<barrels;i++) shop.RestoreItem(shop.ItemFactory.Create(StockItem.Item("nuclear_waste")),ShopArea.FrontCounter);
                                shop.Player.Get<IPlayerWallet>().Add(barrels*100);
                            });
                            return new DialogueLine(name,writer.Texts.Bind(id,"offer"),choices:new[] { Take(1),Take(3),Take(5) });
                        }
                        if (cursor.StartsWith("done",StringComparison.Ordinal)) return new DialogueLine("PLAYER",writer.Texts.Bind(id,"choice_"+cursor.Substring(4)));
                        if (cursor == "old_reply") return new DialogueLine("PLAYER",writer.Texts.Bind(id,"reply"),"7");
                        int line = int.Parse(cursor);
                        string next = line != spoken.Length ? (line+1).ToString() : key == "radioactiveWasteCustomer" ? "offer" : null;
                        if (key == "OldScav1" && line == 6) next = "old_reply";
                        var text = key == "wanted7" && line == 2 && visit.Data.Value<bool>("returning") ? writer.Texts.Bind(id,"return_2") : spoken[line-1];
                        return new DialogueLine(name,text.Format(visit.Get<VisitTrading>().Budget),next,line == spoken.Length ? Supply : null);
                    },true));
                    void Supply()
                    {
                        if ((bool?)visit.Data["stockDelivered"] == true) return;
                        visit.Data["stockDelivered"] = true;
                        foreach (var entry in stock)
                            for (int i=0;i<entry.Count;i++)
                            {
                                if (key == "wanted7" && i > 0 && GameplayRandom.Current.Next(100) >= 25L + shop.Day*2L) continue;
                                ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(entry.Id,it =>
                                {
                                    PrepareFugitiveStock(shop,key,it);
                                    if ((key == "wanted7" || key == "nurseMinor" && shop.Player.Get<StoryFlags>().Get<bool>("tutorial.stolenIntroduced")) &&
                                        it.TryGet<IStolenGoods>(out var goods)) goods.SetStolen(true);
                                });
                            }
                    }
                });
                if (bounty != 0) def.Extend((shop,visit) => ConfigureFugitive(shop,visit,key));
                writer.Register(def);
            }
            AddVisitors(Guest);
        });
    }
}

