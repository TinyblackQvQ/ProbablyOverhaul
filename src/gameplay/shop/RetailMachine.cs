using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Shop;

public interface IRetailFacility : IItemComponent
{
    long Cash { get; }
    int Appeal { get; }
    int Rows { get; }
    bool Collect();
    bool CanUpgrade(bool capacity);
    bool Upgrade(bool capacity,IGameItem material);
    void Install(int initialCharge);
}

internal sealed class RetailMachineDefinition : MachineDefinition
{
    internal readonly ResourceId Core;
    internal bool Fountain { get; }
    internal readonly ShopCatalog Catalog;
    internal readonly TextRef Cash,Collect,Power,Appeal,CoreTitle;
    internal readonly TextRef Markup,Popular,UpgradeHeader,CapacityUpgrade,AppealUpgrade,EnergyUpgrade,Draw,DailyDraw,BaseDraw,Insufficient,Electronics,Metal;
    internal readonly TextRef[] Ports;
    internal readonly ShopSpriteReference[] Frames;
    internal RetailMachineDefinition(ItemWriter w,ResourceId id,ResourceId core,bool fountain) : base(id,ShapeGrid.Rectangle(4,7))
    {
        Core=core; Fountain=fountain; Catalog=w.Shop;
        var texts=w.Texts.ForSource(id.Source);
        Cash=texts.Bind(id,"cash","Receipts: {0}"); Collect=texts.Bind(id,"collect","Collect");
        Power=texts.Bind(id,"power","Power"); Appeal=texts.Bind(id,"appeal","Attractiveness: {0}");
        CoreTitle=texts.Bind(id,"core","Core");
        Markup=texts.Bind(id,"markup","Goods sell at the store markup plus 10%.");
        Popular=texts.Bind(id,"popular","Popular goods are more likely to sell.");
        UpgradeHeader=texts.Bind(id,"upgrades","Upgrades"); CapacityUpgrade=texts.Bind(id,"capacity_upgrades","Storage ({0}): {1}/{2}");
        AppealUpgrade=texts.Bind(id,"appeal_upgrades","Attractiveness ({0}): {1}/{2}");
        EnergyUpgrade=texts.Bind(id,"upgrade_power",fountain?"Every {1} {0} upgrades increase nightly power by {2}.":"Each {0} upgrade increases nightly power by {1}.");
        Draw=texts.Bind(id,"energy_heading","Required Energy: "); DailyDraw=texts.Bind(id,"daily_draw","{0}/Day");
        BaseDraw=texts.Bind(id,"base_draw"," (Base {0}/Day)"); Insufficient=texts.Bind(id,"insufficient","INSUFFICIENT ENERGY");
        Electronics=texts.Bind(StockItem.Item("common_electronic"),"name");
        Metal=texts.Bind(StockItem.Item("metal_ingot"),"name");
        Ports=new[]{"base","high","pure"}.Select(k=>texts.Bind(id,k,k)).ToArray();
        Frames=new[]{0,10,25,50,75,90,100}.Select(p=>StockItem.Art(id.Id, "fill_" + p)).ToArray();
        Frames[0].Bind(this); AddCategory(w.Categories.Get(StockItem.Category("protected_property")));
    }
    internal VendingGoodsRule Rule(IGameItem item)
    {
        foreach (var rule in Catalog.Results.Get(BuiltInFlows.VendingGoods)) if (rule.Matches(item)) return rule;
        return null;
    }
    internal static IGameItem Water(IGameItem source)=>source?.TryGet<IFountainWaterSource>(out var outlet)==true ? outlet.Reservoir : source;
    internal bool Accepts(IGameItem item,int index)
    {
        if (index==0) return item.TryGet<IItemPower>(out _);
        if (index==1) return item.Definition.Id.Equals(Core);
        return Fountain ? item.TryGet<IFountainWaterSource>(out _) || item.TryGet<IWaterQualityLabel>(out _) && item.TryGet<ILiquidContainer>(out _)
            : Rule(item)?.Accepted==true;
    }
    protected override void AssembleComponents(ItemBuilder b)
    {
        var facility=new RetailMachine(this,b.Factory);
        b.Add<IItemShape>(new ItemShape(BodyShape)); b.Add<IShopFixture>(facility); b.Add<IRetailFacility>(facility);
        b.Add<IMachinePowerDraw>(facility); b.Add<IItemMachine>(facility); b.Add<IWorkstationAccess>(facility); b.Add<IItemContents>(facility); b.Add<ISocketStorage>(facility);
        if (Fountain) b.Add<ILateNightProcessor>(facility); else b.Add<IItemProcessor>(facility);
        b.Add<IItemSpriteVariant>(facility); b.Add<IItemWindow>(facility); b.Add<IItemInventoryPanel>(facility);
        b.Add<IItemInfoProvider>(facility);
    }
}

internal sealed class RetailCore : ItemComponent,IItemDropTarget,IMaterialUpgradeTarget,IItemInfoProvider
{
    private readonly bool fountain;
    internal RetailCore(bool fountain) { this.fountain=fountain; OnDropItem=new ItemDropHandlers(this,Use,CanUse); }
    public ItemDropHandlers OnDropItem { get; }
    public ItemDropResult UseMaterial(IGameItem material,ItemDropPhase phase) => OnDropItem.Invoke(material,phase);
    private IRetailFacility Parent => Owner?.ImmediateHolder() as IRetailFacility;
    private bool CanUse(IGameItem part)=>Parent is {} target &&
        (part.Definition.Id.Equals(RetailFacilityContent.Electronics) && target.CanUpgrade(false) ||
         !fountain && part.TryGet<Manufacturing.IMetalMaterial>(out _) && target.CanUpgrade(true));
    private bool Use(IGameItem part)=>CanUse(part) && Parent.Upgrade(!part.Definition.Id.Equals(RetailFacilityContent.Electronics),part);
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (Parent is RetailMachine facility) facility.WriteOperatingInfo(output);
    }
}

internal sealed class RetailMachine : Workstation, IMachinePowerDraw, IRetailFacility, IShopFixture, ISocketStorage, IItemProcessor, ILateNightProcessor,
    IItemInfoProvider, IItemInventoryPanel, IItemSpriteVariant,IItemWindow
{
    private static readonly SlotGrid products = new(2,8,12);
    private readonly RetailMachineDefinition def;
    private readonly IItemFactory factory;
    private int lastArtRevision=-1;
    private ShopSpriteReference art;
    internal RetailMachine(RetailMachineDefinition def,IItemFactory factory)
        : base(def,factory,def.Fountain?5:98,def.Accepts,null,def.Fountain?Array.Empty<SlotGrid>():new[]{products},true)
    { this.def=def; this.factory=factory; Locked=i=>i==1; }
    public int Rows { get; private set; }=2;
    public int Appeal { get; private set; }=15;
    public long Cash { get; private set; }
    private readonly List<(IGameItem Item,long Price,VendingGoodsRule Rule)> eligible=new();
    private readonly List<(IGameItem Item,long Price)> sold=new();
    private readonly Dictionary<ItemDefinition,int> duplicates=new();
    private readonly List<ItemInfoEntry> operatingHints=new(8);
    private int hintRows, hintAppeal;
    private long hintLocale;
    private QuantityTooltip cashHint;
    public bool CanRelocate=>false;
    protected override bool IsBatterySocket(int index) => index == 0;
    public int PowerDraw => PowerCost;
    private int PowerCost=>def.Fountain?2+(Appeal-15)/10:Rows;
    private ShopSession Shop=>SalvageContent.ShopHolder(Owner)?.Session;
    public bool IsSocketSlot(int index)=>def.Fountain || index<2;
    protected override bool IsSlotUsable(int index)=>index>=0 && index<(def.Fountain?5:2+8*Rows);
    protected override bool AcceptsStoredItem(IGameItem item,int index)=>def.Accepts(item,index);
    public void Install(int charge)
    {
        if (Storage.GetSlot(1).Item!=null) throw new InvalidOperationException("This facility already has a core.");
        using var transfer = ItemPossession.BeginTransfer();
        var core = factory.Create(def.Core);
        IGameItem cell = null;
        try
        {
            if (charge > 0)
            {
                cell = factory.Create(StockItem.Item("energy_credit"));
                var power = cell.Get<IItemPower>();
                int available = power.Available;
                if (available > charge && !power.TrySupply(available - charge))
                    throw new InvalidOperationException("Cannot prepare starting power.");
            }
            if (!Storage.TryPutSingle(core,1)) throw new InvalidOperationException("Cannot install the facility core.");
            if (cell != null && !TryPutItem(cell,0)) throw new InvalidOperationException("Cannot install the starting power cell.");
        }
        catch
        {
            if (cell != null && ReferenceEquals(Storage.GetSlot(0).Item, cell)) Storage.TryExport(0, out _);
            if (ReferenceEquals(Storage.GetSlot(1).Item, core)) Storage.TryExport(1, out _);
            throw;
        }
        finally
        {
            if (cell != null && !cell.IsHeld()) cell.Destroy();
            if (!core.IsHeld()) core.Destroy();
        }
    }
    public bool CanUpgrade(bool capacity)=>!Busy && (capacity ? !def.Fountain && Rows<12 : Appeal<100);
    public bool Upgrade(bool capacity,IGameItem part)
    {
        if (!CanUpgrade(capacity) || part?.Lifecycle!=ItemLifecycle.Alive ||
            (capacity ? !part.TryGet<Manufacturing.IMetalMaterial>(out _) : !part.Definition.Id.Equals(RetailFacilityContent.Electronics))) return false;
        if (capacity) Rows++; else Appeal+=5;
        UpgradeMaterial.Consume(part);
        RefreshLayout();
        ItemSound.Play(Owner,GameAudio.Ratchet);
        return true;
    }
    public bool Collect()
    {
        var p=Shop?.Player;
        if (p==null || Cash<=0 || p.Get<IPlayerWallet>().Balance>long.MaxValue-Cash) return false;
        long amount=Cash; Cash=0; p.Get<IPlayerWallet>().Add(amount); MarkDataChanged(); return true;
    }
    private bool CanPower(out IItemPower power)
    {
        power=null;
        return Storage.GetSlot(0).Item?.TryGet(out power)==true && power.CanSupply(PowerCost);
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if(def.Fountain || trigger!=ItemProcessTrigger.Overnight || Busy || Storage.ItemCount<=2 || !CanPower(out var power) || Shop is not {} shop) return false;
        Busy=true;
        try
        {
            if (!power.TrySupply(PowerCost)) return false;
            var random=GameplayRandom.Current;
            foreach (var p in Storage.Contents)
            {
                if(p.OriginIndex<2 || def.Rule(p.Item) is not {Accepted:true} rule) continue;
                long price=Price(shop,TradeValue.Of(p.Item),false);
                if (price<=0) continue;
                duplicates.TryGetValue(p.Item.Definition,out int previous); duplicates[p.Item.Definition]=previous+1;
                if (previous>0 && random.NextDouble()>Math.Pow(.5,previous)) continue;
                eligible.Add((p.Item,price,rule));
            }
            foreach (var e in eligible)
                if (random.NextDouble()*100<Appeal*e.Rule.ChanceFactor(e.Price)*200/(200d+e.Price)) sold.Add((e.Item,e.Price));
            int guaranteed=Appeal>=50?3:Appeal>=25?2:1;
            for (int priority=1;priority>=0 && sold.Count<guaranteed;priority--)
                foreach (var e in eligible)
                {
                    if (sold.Count>=guaranteed) break;
                    if ((priority==1)!=e.Rule.Consumable || e.Rule.Luxury || e.Price>50 || sold.Exists(s=>s.Item==e.Item)) continue;
                    sold.Add((e.Item,e.Price));
                }
            foreach (var e in sold)
            {
                long value=Price(shop,TradeValue.Of(e.Item),true);
                if(value>long.MaxValue-Cash) continue;
                if(e.Item.TryGet<IItemAppraisal>(out var appraisal) && appraisal.ActualState!=appraisal.ClaimedState)
                    shop.Get<RetailSalesLedger>().RecordMislabel(value,e.Item.TryGet<IImmunivax>(out _));
                if(e.Item.TryGet<IStolenGoods>(out var stolen) && stolen.IsStolen)
                    shop.Get<ShopInvestigation>().Record(shop.Player,RetailSalesLedger.Fencing,value);
                Cash+=value; shop.RecordBusiness(BusinessStatEvent.VendingSale, value); e.Item.Destroy();
            }
            MarkDataChanged(); return true;
        }
        finally { eligible.Clear(); sold.Clear(); duplicates.Clear(); Busy=false; }
    }
    private static long Price(ShopSession shop,long basis,bool bonus)=> (long)Math.Clamp(decimal.Round(basis*(100m+shop.Get<RunOpening>().RetailMarkupPercent+(bonus?10:0))/100m),0,long.MaxValue);
    private IGameItem Reservoir(int port)=>RetailMachineDefinition.Water(Storage.GetSlot(2+port).Item);
    public void ProcessLateNight()
    {
        if (!def.Fountain || Busy || !CanPower(out var power) || Shop is not {} shop) return;
        bool any=false;
        for(int i=0;i<3;i++) if (Reservoir(i)?.TryGet<ILiquidContainer>(out var c)==true && c.Contents.Volume>0) { any=true; break; }
        if (!any || !power.TrySupply(PowerCost)) return;
        Busy=true;
        try
        {
            foreach(var offer in def.Catalog.Results.Get(BuiltInFlows.FountainSales))
            {
                if(Appeal<offer.MinimumAppeal || Appeal>offer.MaximumAppeal) continue;
                var source=Reservoir(offer.Port);
                if (source?.TryGet<ILiquidContainer>(out var water)!=true || water.Contents.Volume==0) continue;
                int purity=WaterStock.Purity(water.Contents); int band=WaterTestStrip.Band(purity);
                if (band>3) continue;
                var serving=factory.Create(offer.Vessel);
                try
                {
                    if (!serving.TryGet<IWaterQualityLabel>(out var label) || !serving.TryGet<ILiquidCapacity>(out var capacity)) continue;
                    int volume=(int)Math.Min(water.Contents.Volume,capacity.Microlitres);
                    if (volume<=0 || LiquidTransfer.Pour(source,serving,volume)==0) continue;
                    label.SetLabel(offer.DeclaredPurity,false);
                    long portion=Price(shop,Math.Max(0,TradeValue.Of(serving)-serving.Definition.DefaultUnitValue),true);
                    Cash=portion>long.MaxValue-Cash?long.MaxValue:Cash+portion;
                    shop.RecordBusiness(BusinessStatEvent.FountainSale, portion);
                    int claimed=WaterTestStrip.Band(offer.DeclaredPurity);
                    if (band>claimed) shop.Get<RetailSalesLedger>().RecordWater(portion,claimed,band);
                }
                finally { serving.Destroy(); }
            }
            MarkDataChanged();
        }
        finally { Busy=false; }
    }
    private int Fullness()
    {
        if (!def.Fountain)
        {
            int cells=0;
            foreach (var p in Storage.Contents) if (p.OriginIndex>=2) cells+=p.Item.Shape.Grid.OccupiedCount;
            return 100*cells/(8*Rows);
        }
        long volume=0,capacity=0;
        for(int i=0;i<3;i++) if (Reservoir(i) is {} item && item.TryGet<ILiquidContainer>(out var c) && item.TryGet<ILiquidCapacity>(out var cap))
        { volume+=c.Contents.Volume; capacity+=cap.Microlitres; }
        return capacity==0?0:(int)(100*volume/capacity);
    }
    public ShopSpriteReference Art
    {
        get
        {
            int rev=Owner.Components.InformationVersion;
            if (art!=null && rev==lastArtRevision) return art;
            int fill=Fullness(); lastArtRevision=rev;
            return art=def.Frames[fill==0?0:fill<=14?1:fill<=35?2:fill<=65?3:fill<=80?4:fill<=97?5:6];
        }
    }
    public int SectionCount=>def.Fountain?5:3;
    public int Revision=>Storage.Version;
    public SlotGrid Region(int section)=>section<2 || def.Fountain?new SlotGrid(section,1,1):new SlotGrid(2,8,Rows);
    public int VisibleWidth(int section)=>Region(section).Width;
    public string SectionTitleKey(int section)=>null;
    public bool TryGetPlacement(IGameItem item,out SlotPlacement placement)=>Storage.TryGetPlacement(item,out placement);
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    { WriteOperatingInfo(output); output.Add(cashHint.Get(def.Cash,Cash,"0")); }
    internal void WriteOperatingInfo(IItemInfoWriter output)
    {
        if (Rows != hintRows || Appeal != hintAppeal || def.Markup.Revision != hintLocale)
        {
            operatingHints.Clear();
            void Row(string line) => operatingHints.Add(new ItemInfoEntry(line,null,ItemHintStyle.Progress));
            Row(def.Markup.Value);
            if (!def.Fountain) Row(def.Popular.Value);
            Row(def.Appeal.Format(Appeal)); Row(def.UpgradeHeader.Value);
            if (!def.Fountain) Row(def.CapacityUpgrade.Format(def.Metal.Value,Rows-2,10));
            Row(def.AppealUpgrade.Format(def.Electronics.Value,(Appeal-15)/5,17));
            Row(def.Fountain ? def.EnergyUpgrade.Format(def.Electronics.Value,2,1) : def.EnergyUpgrade.Format(def.Metal.Value,1));
            Row(def.Draw.Value + def.DailyDraw.Format(PowerCost) + (PowerCost == 2 ? "" : def.BaseDraw.Format(2)));
            hintRows=Rows; hintAppeal=Appeal; hintLocale=def.Markup.Revision;
        }
        foreach (var hint in operatingHints) output.Add(hint);
        if (!CanPower(out _)) output.Add(new ItemInfoEntry(def.Insufficient.Value, null, ItemHintStyle.Warning));
    }
    public ItemWindowContent Build(IGameItem item)
    {
        void Watch(WindowMount m,Action refresh) { item.Components.InformationChanged+=refresh; m.OnClose(()=>item.Components.InformationChanged-=refresh); }
        return new ItemInventoryWindow(this,null,null,c=>
        {
            var parts=new WindowElement[SectionCount+1];
            parts[0]=WindowUI.Column(WindowUI.Text(def.Power.Value),c.Slots(0));
            parts[1]=WindowUI.Column(WindowUI.Text(def.CoreTitle.Value),c.Slots(1));
            for (int i=2;i<SectionCount;i++)
                parts[i]=def.Fountain?WindowUI.Column(WindowUI.Text(def.Ports[i-2].Value),c.Slots(i)):c.Slots(i);
            parts[SectionCount]=WindowUI.Column(2,
                WindowUI.ReactiveText(new WindowValue<string>(()=>def.Cash.Format(Cash),Watch),(_,value)=>value),
                WindowUI.Button(new WindowCaption(_=>def.Collect.Value),()=>Collect(),new WindowValue<bool>(()=>Cash>0,Watch)));
            return WindowUI.Row(4,parts);
        });
    }
    public override string StateKey=>"ps::component/retail_facility";
    public override JObject SaveData(IItemFactory operation)
    {
        var row=base.SaveData(operation); row["rows"]=Rows; row["appeal"]=Appeal; row["cash"]=Cash; return row;
    }
    public override void ReadData(JObject row,int version,IItemFactory operation)
    {
        int rows=row.Value<int>("rows"),appeal=row.Value<int>("appeal"); long cash=row.Value<long>("cash");
        if (rows<2 || rows>12 || def.Fountain && rows!=2 || appeal<15 || appeal>100 || appeal%5!=0 || cash<0)
            throw new ArgumentException("Invalid retail fixture state.");
        var old=(Rows,Appeal,Cash); var storage=Storage;
        (Rows,Appeal,Cash)=(rows,appeal,cash);
        try { base.ReadData(row,version,operation); }
        catch { if (ReferenceEquals(Storage,storage)) (Rows,Appeal,Cash)=old; throw; }
    }
}
