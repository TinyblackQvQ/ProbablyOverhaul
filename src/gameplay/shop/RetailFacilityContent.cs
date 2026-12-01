using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

public sealed class VendingGoodsRule : IContentDefinition
{
    public ResourceId Id { get; }
    public int Priority { get; }
    public Predicate<IGameItem> Matches { get; }
    public Func<long,double> ChanceFactor { get; }
    public bool Consumable { get; }
    public bool Luxury { get; }
    public bool Accepted { get; }
    public VendingGoodsRule(ResourceId id,int priority,Predicate<IGameItem> matches,Func<long,double> chanceFactor,
        bool consumable=false,bool luxury=false,bool accepted=true)
    {
        if (id.Kind!="vending_rule") throw new ArgumentException("Expected a vending rule.");
        Id=id; Priority=priority; Matches=matches ?? throw new ArgumentNullException(nameof(matches));
        ChanceFactor=chanceFactor ?? throw new ArgumentNullException(nameof(chanceFactor));
        Consumable=consumable; Luxury=luxury; Accepted=accepted;
    }
}

public sealed class FountainSale : IContentDefinition
{
    public ResourceId Id { get; }
    public int MinimumAppeal { get; }
    public int MaximumAppeal { get; }
    public int Port { get; }
    public int DeclaredPurity { get; }
    public ResourceId Vessel { get; }
    public FountainSale(ResourceId id,int min,int max,int port,int purity,ResourceId vessel)
    {
        if (id.Kind!="fountain_sale" || vessel.Kind!="item" || (uint)port>2 || min>max || (uint)purity>10000) throw new ArgumentException("Invalid fountain sale.");
        Id=id; MinimumAppeal=min; MaximumAppeal=max; Port=port; DeclaredPurity=purity; Vessel=vessel;
    }
}

public sealed partial class ShopCatalog
{
    private readonly Dictionary<ResourceId,VendingGoodsRule> vendingRules=new();
    private readonly Dictionary<ResourceId,FountainSale> fountainSales=new();
    public IReadOnlyList<VendingGoodsRule> VendingGoods { get; private set; }=Array.Empty<VendingGoodsRule>();
    public IReadOnlyList<FountainSale> FountainSales { get; private set; }=Array.Empty<FountainSale>();
    internal void Register(VendingGoodsRule rule)=>vendingRules[rule.Id]=rule;
    internal void Register(FountainSale sale)=>fountainSales[sale.Id]=sale;
    internal IReadOnlyList<VendingGoodsRule> CloseVendingRules()=>VendingGoods=Array.AsReadOnly(vendingRules.Values.OrderByDescending(r=>r.Priority).ToArray());
    internal IReadOnlyList<FountainSale> CloseFountainSales()=>FountainSales=Array.AsReadOnly(fountainSales.Values.ToArray());
}

/// <summary>Water appliance outlets expose their installed reservoir to a fountain.</summary>
public interface IFountainWaterSource : IItemComponent { IGameItem Reservoir { get; } }

internal static class RetailFacilityContent
{
    internal static readonly ResourceId Vending=StockItem.Item("vending_machine"), Fountain=StockItem.Item("vending_fountain");
    internal static readonly ResourceId VendorAccess=new("ps","network_upgrade","vending_machine"), FountainAccess=new("ps","network_upgrade","vending_fountain");
    internal static readonly ResourceId Electronics=StockItem.Item("common_electronic");
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.VendingGoods,w=>
        {
            void Rule(string id,int rank,string[] types,double rate,bool food=false,bool luxury=false)
            {
                var groups=types.Select(t=>w.Categories.TryGet(StockItem.Category(t),out var cat)?cat:null).Where(c=>c!=null).ToArray();
                w.Register(new VendingGoodsRule(new ResourceId("ps","vending_rule",id),rank,
                    item=>Array.Exists(groups,item.Categories.Contains),_=>rate,food,luxury));
            }
            var blocked=new[] {"machine","container"}.Select(id=>w.Categories.Get(StockItem.Category(id))).ToArray();
            w.Register(new VendingGoodsRule(new ResourceId("ps","vending_rule","ineligible"),100,
                i=>Array.Exists(blocked,i.Categories.Contains) || i.HeldRestriction()>0 ||
                    i.TryGet<ILiquidContainer>(out _) && !i.TryGet<IWineBottle>(out _),_=>0,accepted:false));
            Rule("equipment",60,new[]{"module","node","gun_mod","chemical_supplies"},.15);
            Rule("luxury",50,new[]{"luxury_item"},.165,luxury:true); Rule("materials",40,new[]{"material"},.33);
            Rule("tools",30,new[]{"energy_cell","tool"},.5); Rule("consumables",20,new[]{"food","water_ration","brevage","processed_food","treat"},1.5,food:true);
            w.Register(new VendingGoodsRule(new ResourceId("ps","vending_rule","general"),0,_=>true,p=>p>200?.25:p>=100?.5:1));
        });
        plan.OnRegister(BuiltInFlows.FountainSales,w=>
        {
            void Sale(string id,int port,int min,int max,string size)
                =>w.Register(new FountainSale(new ResourceId("ps","fountain_sale",id),min,max,port,port==0?9800:port==1?9900:9990,StockItem.Item(size)));
            void Scale(string id,int port,int mini,int small,int regular,int large)
            {
                Sale(id+"/mini",port,mini,small-1,"mini_bottle"); Sale(id+"/small",port,small,regular-1,"small_bottled_water");
                Sale(id+"/regular",port,regular,large-1,"bottled_water"); Sale(id+"/large",port,large,100,"large_bottled_water");
            }
            Sale("base",0,0,100,"bottled_water"); Sale("high/small",1,0,84,"small_bottled_water"); Sale("high/regular",1,85,100,"bottled_water");
            Scale("pure",2,20,50,75,100); Scale("base_second",0,20,30,35,40); Scale("base_third",0,65,70,75,80);
            Scale("high_second",1,25,45,55,60);
        });
        plan.OnRegister(BuiltInFlows.Items,w=>
        {
            foreach (bool fountain in new[]{false,true})
            {
                var id=fountain?Fountain:Vending;
                var core=StockItem.Item(id.Id+"_core");
                StockItem.Define(w,core.Id,core.Id.Replace('_',' '),0,StockItem.Art(core.Id),2,2,
                    b=>
                    {
                        var control = new RetailCore(fountain);
                        b.Add<IItemDropTarget>(control);
                        b.Add<Upgrades.IMaterialUpgradeTarget>(control);
                    });
                var machine=new RetailMachineDefinition(w,id,core,fountain);
                w.Register(machine);
            }
        });
        plan.OnPostRegister(BuiltInFlows.Items,w=>
        {
            w.Items.Get(StockItem.Item("water_purifier")).Extend(b=>b.Add<IFountainWaterSource>(new PurifierOutlet()));
        });
        plan.OnRegister(BuiltInFlows.NetworkUpgrades,w=>
        {
            var receipt=w.Texts.Bind(Vending,"mislabels");
            w.OnShopCreated(s=>
            {
                s.Set<ShopFacilities>(new ShopFacilities(s));
                s.Set<RetailSalesLedger>(new RetailSalesLedger(s,receipt));
            });
            foreach (bool fountain in new[]{false,true})
            {
                var id=fountain?FountainAccess:VendorAccess;
                w.Register(new NetworkUpgradeDefinition(id,w.Texts.Bind(id,"title"),1200)
                    {ApplyToShop=s=>Install(s,fountain)});
            }
        });
        RegisterLandlord(plan);
    }
    internal static void Install(ShopSession shop,bool fountain,int charge=0)
    {
        var id=fountain?Fountain:Vending;
        shop.Get<ShopFacilities>().TryInstall(id,it=>it.Get<IRetailFacility>().Install(charge));
    }
    private sealed class PurifierOutlet : ItemComponent,IFountainWaterSource
    { public IGameItem Reservoir=>Owner.Storage.GetSlot(PurifierDefinition.ContainerIndex)?.Item; }
    private static void RegisterLandlord(RegistrationPlan plan)
    {
        ResourceId landlord=new("ps","customer","landlord_vending");
        TextRef speaker=null; TextRef[] lines=null;
        plan.OnRegister(BuiltInFlows.Customers,w=>
        {
            speaker=w.Texts.Bind(landlord,"name");
            lines=new[]{"intro_1","intro_2","intro_3","offer","water","machine","decline","yes_1","yes_2","no_1","no_2"}.Select(k=>w.Texts.Bind(landlord,k)).ToArray();
        });
        new StoryVisit("shop/landlord_facilities",landlord.Id,"Landlord",(shop,_)=>
            shop.Day>=43 && shop.Day<=85 && (shop.Day-43)%14==0 && shop.Lease is { Purchased:false } &&
            (!shop.HasNetworkUpgrade(VendorAccess)||!shop.HasNetworkUpgrade(FountainAccess)),
            (s,_,key)=>
            {
                if (int.TryParse(key,out int n) && n<=3) return new DialogueLine(speaker,lines[n-1],n==3?"offer":(n+1).ToString());
                if (key=="offer")
                {
                    var choices=new List<DialogueChoice>();
                    if (!s.HasNetworkUpgrade(FountainAccess)) choices.Add(new DialogueChoice(lines[4],"water"));
                    if (!s.HasNetworkUpgrade(VendorAccess)) choices.Add(new DialogueChoice(lines[5],"machine"));
                    choices.Add(new DialogueChoice(lines[6],"decline")); return new DialogueLine(speaker,lines[3],choices:choices.ToArray());
                }
                bool fountain=key.StartsWith("water",StringComparison.Ordinal);
                if(key=="decline") return new DialogueLine("PLAYER",lines[6],"no_1");
                if(key=="no_1") return new DialogueLine(speaker,lines[9],"no_2");
                if(key=="no_2") return new DialogueLine(speaker,lines[10]);
                if(key=="machine" || key=="water") return new DialogueLine("PLAYER",lines[fountain?4:5],key+"_1");
                if(key.EndsWith("_1",StringComparison.Ordinal)) return new DialogueLine(speaker,lines[7],fountain?"water_2":"machine_2");
                return new DialogueLine(speaker,lines[8],leave:()=>
                {
                    var access=fountain?FountainAccess:VendorAccess;
                    if (s.HasNetworkUpgrade(access)) return;
                    Install(s,fountain); s.GrantNetworkAccess(access); s.Lease.AdjustWeeklyRent(150);
                });
            },recurring:true).Register(plan,CustomerPortraits.Fixed("landlord"));
    }
}
