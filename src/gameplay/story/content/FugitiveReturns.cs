using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static partial class OccasionalVisitors
{
    private static readonly ResourceId Butcher = new("ps","wanted_notice","wanted2"), JohnSmith = new("ps","wanted_notice","wanted8");

    private static bool QueueFugitiveReturns(ShopSession shop, GenerateShopCustomers queue)
    {
        var flags = shop.Player.Get<StoryFlags>();
        int day = queue.Day;
        bool warrantQueued = false;
        bool Arrested(ResourceId id) => flags.Get<bool>("arrested/" + id.FullId);
        bool Anniversary(string flag, int days)
        {
            int met = flags.Get(flag,-1);
            return met >= 0 && day > met && (day-met)%days == 0;
        }
        void Invite(string key) => warrantQueued |= queue.TryEnqueue(new ShopVisit(OpeningSchedule.Customer(key)));
        if (Anniversary(BaileyMet,14) && !Arrested(Bailey)) queue.TryEnqueue(new ShopVisit(BaileyReturn));
        if (Anniversary("butcher.metDay",7) && !Arrested(Butcher)) Invite("wanted2_return");
        int arrest = flags.Get("butcher.arrestDay",-1);
        if (arrest >= 0 && day >= arrest + 10 && !flags.Get<bool>("butcher.cleaverDelivered"))
        {
            flags.Set("butcher.cleaverDelivered",true);
            flags.Set("butcher.cleaverDay",day);
            shop.RestoreItem(shop.ItemFactory.Create(StockItem.Item("kitchen_cleaver")),ShopArea.FrontCounter);
            string body = string.Join("\n", Enumerable.Range(1,3).Select(n=>shop.Texts.Bind(Butcher,"note_"+n).Value));
            shop.IssueDocument(IssuedDocuments.GeneralSlip,null,body,it=>it.Get<ISlipText>().Body=body);
        }
        int cleaver = flags.Get("butcher.cleaverDay",-1);
        if (cleaver >= 0 && day > cleaver && !flags.Get<bool>("butcher.sawyerOffered") && !shop.ButcherHuntCompleted)
            queue.TryEnqueue(new ShopVisit(OpeningSchedule.Customer("sawyerButcherOffer")));
        int reported = flags.Get("johnSmith.reportedDay",-1);
        if (Anniversary("johnSmith.metDay",7) && reported < 0 && !Arrested(JohnSmith)) Invite("wanted8_weekly");
        if (reported >= 0 && day >= reported+2 && !flags.Get<bool>("johnSmith.returnQueued") &&
            queue.TryEnqueue(new ShopVisit(OpeningSchedule.Customer("wanted8_return"))))
        { flags.Set("johnSmith.returnQueued",true); warrantQueued = true; }
        int again = flags.Get("johnSmith.returnReportedDay",-1);
        if (again >= 0 && day >= again+2 && !flags.Get<bool>("johnSmith.vandalQueued") &&
            queue.TryEnqueue(new ShopVisit(OpeningSchedule.Customer("wanted8_vandal"))))
        { flags.Set("johnSmith.vandalQueued",true); warrantQueued = true; }
        return warrantQueued;
    }

    private static void RegisterFugitiveReturns(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Customers,(w,results) =>
        {
            var text = w.Texts.ForSource(w.Source);
            void ShotText(string key, int n, string english, string chinese)
            {
                var word = text.Bind(OpeningSchedule.Customer(key), "shot_" + n);
                text.Register("en", new[] { new System.Collections.Generic.KeyValuePair<string,string>(word.LocalKey,english) });
                text.Register("zh", new[] { new System.Collections.Generic.KeyValuePair<string,string>(word.LocalKey,chinese) });
            }
            foreach (var butcher in new[] { "wanted2","wanted2_return" })
                ShotText(butcher,1,"ARGH! You'll pay for that","呃啊！你会付出代价的！");
            ShotText("wanted6",1,"No augs on this one... hold on. Li Bei Wen? The chemist?","这个人身上没改造体……等等。李北文？那个化学家？");
            ShotText("wanted6",2,"Oh, you did good, Citizen. That man was dangerous. Very, VERY dangerous.","干得好，市民。这人很危险。非常、非常危险。");
            ShotText("wanted6",3,"Hehe, I'll probably get a bonus from the corporate rep for closing this case.","嘿嘿，破了这个案子，公司代表大概会给我发笔奖金。");
            ShotText("wanted6",4,"The bounty's yours. We'll take the body.","赏金是你的，尸体我们带走。");
            var noPurchases = new CustomerInterests(null);
            var interests = new CustomerInterests(new[] { results.Get(BuiltInFlows.Categories).Get(StockItem.Category("food")) });
            void Add(string key, string portrait, int lines, ResourceId? notice = null, int baseBudget = 0)
            {
                var id = OpeningSchedule.Customer(key);
                var name = w.Texts.Bind(id,"name");
                var spoken = Enumerable.Range(1,lines).Select(n=>w.Texts.Bind(id,"line_"+n)).ToArray();
                var def = CustomerDefinition.Invited(id,key,_=>{ });
                if (baseBudget>0)
                    def.Trade = new CustomerTrade((_,item)=>interests.Accepts(item) ? TradeValue.Of(item) : (long?)null,
                        s=>baseBudget+GameplayRandom.Current.Next(51)+(key=="wanted8_weekly" ? 4L*s.Day : 0),acceptsRetailMarkup:true);
                if (key=="wanted2_return") def.Trade=new CustomerTrade();
                CustomerReception.Configure(def);
                def.LocalizedName=name;
                def.RequiresVisitBeforeClosing=key=="sawyerButcherOffer";
                def.Extend(CustomerPortraits.Fixed(portrait));
                def.Extend((shop,visit)=>
                {
                    if (def.Trade != null)
                    {
                        visit.Set<ICustomerInterests>(baseBudget > 0 ? interests : noPurchases);
                        visit.Set<ITradeConversation>(new TradeReplies(visit, name, key == "wanted2_return", baseBudget > 0));
                    }
                    if (notice.HasValue)
                    {
                        visit.Set(new WantedNoticeReference(notice.Value));
                        visit.Set<IWantedCustomer>(new WantedCustomer(visit,notice.Value.Equals(Butcher)?450:125));
                        ConfigureFugitive(shop,visit,key);
                    }
                    if (key=="wanted2_return") visit.Set<IWholesaleOffer>(new WholesaleOffer(20));
                    visit.Set<IConversation>(new Conversation("1",cursor=>
                    {
                        int n=int.Parse(cursor);
                        object arg = key=="sawyerButcherOffer" ? n==1 ? (object)shop.Texts.Bind(Butcher,"name").Value : 500 : visit.Budget;
                        return new DialogueLine(name,spoken[n-1].Format(arg),n<lines ? (n+1).ToString() : null,n<lines ? null : () =>
                        {
                            if (key=="wanted2_return" && !visit.Data.Value<bool>("stockDelivered"))
                            {
                                visit.Data["stockDelivered"]=true;
                                int chance=Math.Min(100,(shop.Day*5+1)/2);
                                Sell("raw_meat",0,3); Sell("small_raw_meat",1,3); Sell("fat_meat",0,2);
                                void Sell(string item,int min,int max)
                                {
                                    for(int i=0;i<max;i++) if (i<min || GameplayRandom.Current.Next(100)<chance)
                                        shop.OfferCounterItem(StockItem.Item(item),it=> { if(it.TryGet<IStolenGoods>(out var goods)) goods.SetStolen(true); });
                                }
                            }
                            if (key=="sawyerButcherOffer")
                            {
                                shop.Player.Get<StoryFlags>().Set("butcher.sawyerOffered",true);
                                shop.OfferButcherHunt();
                            }
                            if (key is "sawyerButcherOffer" or "wanted8_vandal")
                            {
                                shop.Conversation.Close();
                                shop.TryDismissCustomer();
                            }
                        });
                    },key!="sawyerButcherOffer"));
                });
                w.Register(def);
            }
            Add("wanted2_return","wanted2",1,Butcher);
            Add("wanted8_weekly","wanted8",2,JohnSmith,125);
            Add("wanted8_return","wanted8",5,JohnSmith,100);
            Add("wanted8_vandal","wanted8",3,JohnSmith);
            Add("sawyerButcherOffer","sawyer",4);
        });
    }

    private static void ConfigureFugitive(ShopSession shop,ShopVisit visit,string key)
    {
        var flags=shop.Player.Get<StoryFlags>();
        var id=visit.Customer;
        if (key=="wanted9")
        {
            bool tell=shop.Difficulty?.ImpostorTell!=false && shop.Player.Properties.GetOrDefault(ShopReputationProperties.InspectionExemption);
            visit.Set<IConversation>(new Conversation(tell ? "tell1" : "1",cursor=>
            {
                if (cursor.StartsWith("tell",StringComparison.Ordinal))
                {
                    int line=int.Parse(cursor.Substring(4));
                    return new DialogueLine(shop.CurrentCustomer.LocalizedName,shop.Texts.Bind(id,"line_"+line),line==3?"choose":"tell"+(line+1));
                }
                return RoutineInspection.InspectionLine(shop,cursor,tell ? shop.Texts.Bind(id,"tell_prompt") : null,impersonating: true);
            },true));
        }
        if (!visit.TryGet<ICounterSecuritySubject>(out var security) || security is not CounterSecuritySubject subject) return;
        if (key is "wanted2" or "wanted2_return")
        {
            subject.SurvivesShot = true;
            visit.Set<IShotConversation>(new StoryShot(1, customerSpeaks: true));
        }
        if (key is "wanted6" or "wanted6_supply" or "wanted6_finale")
        {
            subject.ShotCountsAsCapture = true;
            visit.Set<IShotConversation>(new StoryShot(4, textOwner: OpeningSchedule.Customer("wanted6")));
        }
        if (key is "wanted1" or "wanted2" or "wanted6" or "wanted7")
            subject.InterceptReport = _ =>
            {
                if (key=="wanted7" ? flags.Get<bool>("juan.pleaded") : key=="wanted2" ? flags.Get<bool>("butcher.warned") : visit.Data.Value<bool>("warned")) return false;
                visit.Data["warned"]=true;
                if (key=="wanted2") flags.Set("butcher.warned",true);
                if (key=="wanted7") flags.Set("juan.pleaded",true);
                int count=key is "wanted6" or "wanted7" ? 2 : 3;
                shop.Conversation.Close();
                shop.Conversation.Open(new Conversation("1",cursor =>
                {
                    int n=int.Parse(cursor);
                    return new DialogueLine(shop.CurrentCustomer.LocalizedName,shop.Texts.Bind(id,"warning_"+n),n<count?(n+1).ToString():null);
                },true));
                return true;
            };
        subject.Respond=c=>
        {
            if(c.Action!=CounterAction.Report || c.Outcome!=SecurityOutcome.WantedCapture) return;
            switch(key)
            {
                case "wanted2": case "wanted2_return":
                    flags.Set("butcher.arrestDay",shop.Day);
                    shop.ScheduleVandalism(Butcher,shop.Day+6);
                    break;
                case "wanted8": case "wanted8_weekly":
                    flags.Set("johnSmith.reportedDay",shop.Day);
                    break;
                case "wanted8_return":
                    flags.Set("johnSmith.returnReportedDay",shop.Day);
                    shop.ScheduleVandalism(JohnSmith,shop.Day+1);
                    break;
            }
        };
        if (key == "wanted6")
        {
            var farewell = new LiFarewell(visit, visit.Get<ITradeConversation>(), introductory: true);
            visit.Set<ICounterDismissal>(farewell);
            visit.Set<ITradeConversation>(farewell);
        }
        if (key == "wanted7")
        {
            visit.Set<ICounterDismissal>(new JuanDismissal());
            return;
        }
        visit.Set<IArrestConversation>(new StoryArrest(key is "wanted1" or "wanted1_return" or "wanted9" ?
            new[] { "arrest_client","arrest_sec_1","arrest_sec_2" } : new[] { "arrest_client","arrest_sec" }));
    }

    private static string JuanAccepted(ShopVisit visit)
    {
        if (!visit.Data.Value<bool>("warned") || visit.Data.Value<bool>("thanked")) return null;
        visit.Data["thanked"] = true;
        return "thanks";
    }

    private sealed class JuanDismissal : ICounterDismissal
    {
        public bool Intercept(ShopSession shop, ShopVisit visit)
        {
            if (!visit.Data.Value<bool>("warned") || visit.Data.Value<bool>("thanked")) return false;
            visit.Data["thanked"] = true;
            shop.Conversation.Close();
            shop.Conversation.Open(new Conversation("thanks", _ => new DialogueLine(shop.CurrentCustomer.LocalizedName,
                shop.Texts.Bind(visit.Customer, "thanks"))), () => { if (shop.CurrentVisit == visit) shop.TryDismissCustomer(); });
            return true;
        }
    }

    private static void PrepareFugitiveStock(ShopSession shop,string key,IGameItem item)
    {
        if ((key is "wanted1" or "OldScav1") && item.TryGet<IEquipmentGrade>(out var grade)) grade.Grade=EquipmentGrade.Fair;
        if (key!="wanted2" || !item.Definition.Id.Equals(StockItem.Item("satchel"))) return;
        var storage=item.Storage;
        foreach(string id in new[] { "postit","processed_meat","common_electronic","scav_token","energy_drink" })
        {
            var content=shop.ItemFactory.Create(StockItem.Item(id));
            if (id=="postit")
            {
                content.CustomName=shop.Texts.Bind(Butcher,"journal_title").Value;
                content.CustomDescription=shop.Texts.Bind(Butcher,"journal_text").Value;
            }
            int slot=storage.FindInput(content);
            for (int turns=1;slot<0 && turns<4;turns++)
            {
                content.Shape.Rotation=(content.Shape.Rotation+1)%4;
                slot=storage.FindInput(content);
            }
            if (slot<0 || !storage.TryPutItem(content,slot)) content.Destroy();
        }
    }
}

