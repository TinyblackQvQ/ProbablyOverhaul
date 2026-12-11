using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal static class BusinessPermit
{
    internal static readonly string BoughtDay = new ResourceId("ps","story_flag","business_permit_purchase").FullId;
    private static readonly string visits = new ResourceId("ps","story_flag","business_permit_visits").FullId,
        bribe = new ResourceId("ps","story_flag","business_permit_bribe").FullId;
    private static readonly ResourceId clerk = new("ps","customer","business_permit_official");
    private static readonly ResourceId crime = new("ps","crime","operating_without_license");
    internal static void Configure(RegistrationPlan plan, ResourceId permit)
    {
        plan.OnRegister(BuiltInFlows.Items,w=>StockItem.Define(w,permit.Id,"Business Permit",0,StockItem.Art(permit.Id),2,2,null,"document","protected_property","dossier_item"));
        plan.OnRegister(BuiltInFlows.Customers,w=>
        {
            var text = new Dictionary<string,TextRef>();
            void Bind(string field) => text.Add(field,w.Texts.Bind(clerk,field));
            int[] lengths = {7,8,6};
            for (int state=0;state<3;state++)
                for (int line=1;line<=lengths[state];line++) Bind($"visit_{state}_{line}");
            foreach (var field in new[]{"name","first_choice","repeat_choice","later","pay","decline","paid_1","paid_2","later_1","fine_1","fine_2","fine_3","fine_4","progress","satisfied_1","satisfied_2"}) Bind(field);
            var customer=CustomerDefinition.Invited(clerk,"Trade board official",_=>{});
            customer.LocalizedName=text["name"];
            customer.Trade=new CustomerTrade((v,item)=> (bool?)v.Data["accepting"]==true && TradeValue.Of(item)>0 ? 0 : null)
                {AllowsBargaining=false};
            CustomerReception.Configure(customer);
            var accounts = new CustomerBusinessStatistics(countSales: false);
            customer.Extend(visit => visit.Set<ICustomerBusinessStatistics>(accounts));
            customer.Extend(CustomerPortraits.Fixed("admin"));
            customer.Extend((shop,visit)=>
            {
                var flags=shop.Player.Get<StoryFlags>();
                var data=visit.Data;
                int stage=(int)(data["stage"] ??= Math.Min(2,flags.Get<int>(visits)));
                var security=visit.Get<ICounterSecuritySubject>().Profile;
                security.NonShootable=true;
                int price=shop.Difficulty?.BusinessPermitFee ?? 1500;
                var speaker=text["name"];
                DialogueLine Line(string key)
                {
                    if (int.TryParse(key,out int step))
                    {
                        int debt=flags.Get<int>(bribe);
                        return new DialogueLine(speaker,text[$"visit_{stage}_{step}"].Format(stage==0 && step==4 || stage==1 && step==3 ? price : debt),
                            step<lengths[stage]?(step+1).ToString():"choose");
                    }
                    if (key=="choose")
                    {
                        var result=new DialogueLine(speaker,text[stage==0?"first_choice":"repeat_choice"],choices:new[]
                        {
                            new DialogueChoice(text["pay"].Format(price),"paid_1",()=>
                            {
                                var document=shop.ItemFactory.Create(permit);
                                shop.RestoreItem(document,ShopArea.FrontCounter);
                                shop.Player.AddCredits(-price); flags.Set(BoughtDay,shop.Day); shop.RecordBusiness(BusinessStatEvent.PermitPurchase, price); data["accepting"]=false;
                            },()=>flags.Get<int>(BoughtDay)==0 && shop.Player.Credits>=price),
                            new DialogueChoice(text[stage==0?"later":"decline"],stage==0?"later_1":"fine_1",()=>data["accepting"]=false)
                        });
                        result.Enter=()=>{ flags.Set(visits,Math.Min(2,stage+1)); data["accepting"]=stage>0; };
                        result.AllowsTrade=stage>0;
                        return result;
                    }
                    if (key=="progress") return new DialogueLine(speaker,text[key].Format(flags.Get<int>(bribe)),"choose");
                    string next=key switch {"paid_1"=>"paid_2","fine_1"=>"fine_2","fine_2"=>"fine_3","fine_3"=>"fine_4","satisfied_1"=>"satisfied_2",_=>null};
                    var line=new DialogueLine(speaker,text[key],next);
                    if (key=="fine_3") line.Enter=()=>shop.Get<ShopInvestigation>().Record(shop.Player,crime,shop.Day/7*20+50);
                    return line;
                }
                visit.Set<IConversation>(new Conversation("1",Line,false));
            });
            w.Register(customer);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents,w=>w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","business_permit"),ShopSession.StoreScene,scope=>
        {
            var shop=scope.Scene<ShopSession>();
            var flags=shop.Player.Get<StoryFlags>();
            scope.On(shop.GeneratingCustomers,queue=>
            {
                if (queue.Day<38 || queue.Day%7!=3 || flags.Get<int>(BoughtDay)>0) return;
                if (queue.Day>=45)
                {
                    int increment = 25 + queue.Day / 7 * 10;
                    decimal permitMult = shop.Difficulty?.PermitBribeMultiplier ?? 1m;
                    if (permitMult != 1m) increment = Math.Max(1, (int)decimal.Round(increment * permitMult, MidpointRounding.ToEven));
                    flags.Set(bribe, Math.Max(10, flags.Get<int>(bribe) + increment));
                }
                queue.Enqueue(new ShopVisit(clerk));
            });
            void Activate()
            {
                if (shop.CurrentVisit is not { } visit || !visit.Customer.Equals(clerk)) return;
                var model=visit.Get<IConversation>();
                if (!model.Finished && !shop.Conversation.IsActive) shop.Conversation.Open(model,()=>shop.TryDismissCustomer());
            }
            scope.On(shop.CustomerArrived,_=>Activate());
            Activate();
            scope.On(shop.TradeCompleted,trade=>
            {
                if (!trade.Visit.Customer.Equals(clerk) || trade.Direction!=TradeDirection.PlayerSells ||
                    (bool?)trade.Visit.Data["accepting"]!=true) return;
                long value = shop.CurrentStockValue(trade.Item);
                shop.RecordBusiness(BusinessStatEvent.PermitBribe, value);
                int left=(int)Math.Max(0,flags.Get<int>(bribe)-value);
                flags.Set(bribe,left);
                if (left==0) trade.Visit.Data["accepting"]=false;
                shop.Conversation.TryContinueAt(trade.Visit.Get<IConversation>(),left==0?"satisfied_1":"progress");
            });
        },initiallyActive:true)));
    }
}
