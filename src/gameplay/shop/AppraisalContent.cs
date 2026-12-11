using ProbablyOverhaul.NewGame;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

internal sealed class ProstheticHand : ItemComponent,IInspectionLayers,IAppraisalValue,IAppraisalBreakdown,IItemSpriteVariant,IItemStateComponent
{
    // Material, interface and condition use the same indices as their authored image sets.
    private int material, connector, wear, estimate = 100;
    private bool symbol, armor, blade;
    private static readonly ShopSpriteReference[] sprites = new[] {"hand_steel","hand_carbon","hand_gold"}.Select(s=>new ShopSpriteReference("Items/items_inspectable",s)).ToArray();
    public ShopSpriteReference Art => sprites[material];
    public int Estimate { get => estimate; set { if (estimate == value) return; estimate = value; MarkDataChanged(); } }
    public int TrueValue => Math.Max(50,100 + (material == 2 ? 200 : material == 1 ? 50 : 0)
        + (connector == 2 ? 120 : connector == 1 ? 45 : connector < 0 ? -60 : 0)
        - (wear == 1 ? 35 : wear == 2 ? 85 : 0) + (armor ? 50 : 0) + (blade ? 80 : 0)
        + (material == 1 && connector >= 1 && wear == 0 && armor && blade ? 100 : 0)
        + (material == 2 && connector == 2 && wear == 0 ? 200 : 0));
    public void WriteBreakdown(ICollection<AppraisalBreakdownEntry> entries)
    {
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        int total = 0;
        void Add(string key, int amount) { if (amount == 0) return; entries.Add(new AppraisalBreakdownEntry(key, amount)); total += amount; }
        Add("base", 100);
        if (material == 2) Add("gold", 200);
        else if (material == 1) Add("carbon", 50);
        if (connector == 2) Add("neural", 120);
        else if (connector == 1) Add("emg_plus", 45);
        else if (connector < 0) Add("unspecified", -60);
        if (wear == 1) Add("wear", -35);
        else if (wear == 2) Add("damage", -85);
        if (armor) Add("armor", 50);
        if (blade) Add("blade", 80);
        if (material == 1 && connector >= 1 && wear == 0 && armor && blade) Add("tactical", 100);
        if (material == 2 && connector == 2 && wear == 0) Add("deluxe_set", 200);
        if (total < 50) entries.Add(new AppraisalBreakdownEntry("minimum", 50, AppraisalBreakdownKind.Minimum));
    }
    internal void Generate(Random rng)
    {
        bool Chance(int p) => rng.Next(100)<p;
        if (Chance(10)) { material=2; connector=Chance(50)?2:1; }
        else if (Chance(20))
        {
            material=1; connector=1; wear=Chance(60)?0:1;
            armor=wear==0 && Chance(60); blade=wear==0 && Chance(50);
        }
        else if (Chance(25)) { material=Chance(50)?0:1; connector=Chance(50)?0:-1; wear=Chance(50)?1:2; }
        else
        {
            int set=rng.Next(100);
            if (set<3) { material=2; connector=2; armor=Chance(30); blade=Chance(20); }
            else if (set<6) { material=1; connector=Chance(50)?2:1; armor=blade=true; }
            else
            {
                int alloy=rng.Next(100), port=rng.Next(100), condition=rng.Next(100);
                material=alloy<15?2:alloy<55?1:0; connector=port<20?2:port<45?1:port<85?0:-1;
                wear=condition<50?0:condition<75?1:2; armor=wear==0 && Chance(33); blade=wear==0 && Chance(33);
            }
        }
        symbol=Chance(50);
        MarkDataChanged();
    }
    public void Compose(IInspectionLayerWriter layers)
    {
        void Part(int order, string part, int index) =>
            layers.Add(order,new ResourceId("ps","inspection_layer","hand/"+material+"/"+part+"/"+index));
        Part(0,"body",wear);
        if (armor) Part(10,"addon",0);
        if (blade) Part(20,"addon",1);
        if (connector >= 0) Part(30,symbol ? "symbol" : "full",connector);
    }
    public string StateKey => "ps::component/prosthetic_hand";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() {["material"]=material,["connector"]=connector,["condition"]=wear,["symbol"]=symbol,["armor"]=armor,["blade"]=blade,["estimate"]=Estimate};
    public void ReadData(JObject d,int version)
    {
        material=Math.Clamp(d.Value<int>("material"),0,2); connector=Math.Clamp(d.Value<int>("connector"),-1,2); wear=Math.Clamp(d.Value<int>("condition"),0,2);
        symbol=d.Value<bool>("symbol"); armor=d.Value<bool>("armor"); blade=d.Value<bool>("blade"); Estimate=d.Value<int?>("estimate")??100;
    }
}

internal static class AppraisalContent
{
    internal static readonly ResourceId HandType = new("ps","appraisal_type","prosthetic_hand");
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.AppraisalPolicies, writer =>
            writer.Register(new AppraisalPolicyDefinition(AppraisalPolicyDefinition.DefaultId)));
        plan.OnRegister(BuiltInFlows.Customers, writer => writer.OnShopCreated(shop =>
            shop.ResumingTradeDialogue += static current =>
            {
                if (current.CurrentVisit?.TryGet<IAppraisalClient>(out var client) == true)
                    client.ResumeReply(current);
            }));
        plan.OnRegister(BuiltInFlows.Items,w => {
            StockItem.Define(w,"hand","Prosthetic Hand",100,"Items/items_inspectable","hand_steel",2,3,b => {
                var hand=new ProstheticHand(); b.Add<ProstheticHand>(hand); b.Add<IInspectionLayers>(hand); b.Add<IAppraisalValue>(hand); b.Add<IAppraisalBreakdown>(hand); b.Add<IItemSpriteVariant>(hand);
            });
        });
        plan.OnRegister(BuiltInFlows.AppraisalTypes,w => w.Register(new AppraisalTypeDefinition(HandType,0,ctx => {
            var item=ctx.Factory.Create(StockItem.Item("hand"));
            try { if (item.TryGet<ProstheticHand>(out var hand)) hand.Generate(ctx.Random); return item; }
            catch { item.Destroy(); throw; }
        }) { Name = new DialogueText("Item","item_hand"), Guide = StockItem.Item("hand_guide") }));
        AppraisalGuild.Register(plan);
        UpperRankCommissions.Register(plan);
        plan.OnRegister(BuiltInFlows.StoryEvents,w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/appraisal/resume"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                if (shop.CurrentVisit?.TryGet<IAppraisalClient>(out var client) == true)
                    client.ResumeReply(shop);
            }, initiallyActive:true)));
        RegisterClient("scavAppraisal",false);
        RegisterClient("scavAppraisalRandom",true);
        void RegisterClient(string id,bool random)
        {
            new StoryVisit("appraisal/"+id,id,"Scavenger",null,(shop,_,key) => {
                var visit=shop.CurrentVisit;
                int line=key=="1"?1:2;
                var field="appraisal.intro"+line;
                visit.Data[field] ??= random ? GameplayRandom.Current.Next(1,6) : 1;
                return new DialogueLine(StoryVisit.Name("name_scavenger"),StoryVisit.Text((line==1?"dialog_appraisal_request_":"dialog_appraisal_additional_")+(int)visit.Data[field]),
                    line==1?"2":null);
            },onEnd:(shop,_) => {
                var pool=AppraisalGuild.Pool(shop);
                if (pool.Length==0) return;
                var ctx=new ItemLootContext(shop.ItemFactory,GameplayRandom.Current,shop.Day,shop.Get<RunOpening>().SkipIntro);
                var type=random?pool[ctx.Random.Next(pool.Length)]:shop.Catalog.Results.Get(BuiltInFlows.AppraisalTypes)[HandType];
                int count=random?ctx.Random.Next(2,5):2;
                for(int i=0;i<count;i++)
                {
                    var item=type.Create.Value(ctx);
                    if(item!=null && !shop.Get<ShopCounterTrade>().PlaceCustomerProperty(item)) item.Destroy();
                }
            }, trade:new CustomerTrade {AllowsBargaining=false},recurring:true,
                assemble:v=>v.Set<IAppraisalClient>(new AppraisalClient(v))).Register(plan,CustomerPortraits.Scavenger);
        }
    }
}
