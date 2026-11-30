using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Machines;

public interface IBoosterUpgrade : IItemComponent
{
    bool CanImprove { get; }
    bool TryImprove();
}

internal static class HypertechEquipment
{
    private sealed class Electronic : ISharableComponent, IHypertechCharge { }
    internal static void Register(ItemWriter w,IReadOnlyDictionary<ResourceId,ModuleAffixDefinition> affixes)
    {
        var electronic = new Electronic();
        StockItem.Define(w,"hypertech_electronic","Hypertech Electronics",2500,StockItem.Art("hypertech_electronic"),3,2,
            b => b.Add<IHypertechCharge>(electronic),"material");
        var hints = new LaboratoryText(w,StockItem.Item("energy_credit_hyp"),("output","Output: {0}"),("upgrade","Output upgrade +{0} ({1})"));
        StockItem.Define(w,"energy_credit_hyp","Hypertech Power Cell",2500,StockItem.Art("energy_credit_hyp"),1,2,b =>
        {
            var cell = new LimitedOutputCell(hints);
            b.Add<IItemPower>(cell); b.Add<IItemUnitValue>(cell); b.Add<IItemDropTarget>(cell);
        },"power_source","energy_cell");
        var shape = ShapeGrid.Rectangle(2,2);
        var art = new[]{StockItem.Art("system_uncapped_neural_core")};
        var core = new ItemDefinition(StockItem.Item("system_uncapped_neural_core"), b =>
            UniversalModule.Attach(b,art,new ModuleStats(200,-100,100),2,StockItem.Item("system_module_ruined"),affixes,fixedShape:shape))
            { DefaultName="Uncapped Neural Core", DefaultUnitValue=1500 };
        core.AddCategory(w.Categories.Get(StockItem.Category("module")));
        Contraband.Mark(core,w.Categories.Get(StockItem.Category("contraband")),4); w.Register(core);
        AccumulatingBooster.Register(w,false); AccumulatingBooster.Register(w,true);
    }
}
internal sealed class LimitedOutputCell : ItemComponent,IItemDropTarget,IItemPower,IItemUnitValue,IItemInfoProvider,IItemStateComponent
{
    private readonly LaboratoryText text;
    private int upgrades;
    private long value;
    private int Output => 12 + 10*upgrades;
    public ItemDropHandlers OnDropItem { get; }
    public long UnitValue => Owner.Definition.DefaultUnitValue + value;
    internal LimitedOutputCell(LaboratoryText text)
    {
        this.text = text; OnDropItem = new ItemDropHandlers(this,Upgrade,Accept);
    }
    private bool Accept(IGameItem item) => item.TryGet<IHypertechCharge>(out _) && upgrades < (int.MaxValue-12)/10 &&
        item.UnitValue <= long.MaxValue-UnitValue;
    private bool Upgrade(IGameItem part)
    {
        if (!Accept(part)) return false;
        value += part.UnitValue; upgrades++; UpgradeMaterial.Consume(part); MarkDataChanged(); return true;
    }
    public bool CanSupply(int amount) => Owner?.Lifecycle == ItemLifecycle.Alive && (uint)amount <= Output;
    public bool TrySupply(int amount) => CanSupply(amount);
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter writer)
    {
        writer.Add(new ItemInfoEntry(text["output"].Format(Output)));
        writer.Add(new ItemInfoEntry(text["upgrade"].Format(10,upgrades)));
    }
    public string StateKey => "probablystolen::component/limited_output_cell";
    public int SchemaVersion => 1;
    public JObject SaveData() => new(){["upgrades"]=upgrades,["value"]=value};
    public void ReadData(JObject data,int version)
    {
        if (version!=1 || (int?)data?["upgrades"] is not int n || n<0 || n>(int.MaxValue-12)/10 ||
            (long?)data["value"] is not long v || v<0 || v>long.MaxValue-Owner.Definition.DefaultUnitValue)
            throw new ArgumentException("Invalid power cell state.");
        upgrades=n; value=v;
    }
}
internal sealed class AccumulatingBooster : Workstation,ITurboBooster,IBoosterUpgrade,IItemProcessor,IRechargeableMachine,ISocketStorage,IItemInfoProvider
{
    private readonly bool hypertech;
    private readonly LaboratoryText text;
    private int rate = 5;
    private long charge;
    private AccumulatingBooster(WorkstationDefinition d,ItemBuilder b,bool hypertech,LaboratoryText text)
        : base(d,b.Factory,1,(i,slot) => i.TryGet<IItemPower>(out _)) { this.hypertech = hypertech; this.text=text; }
    internal static void Register(ItemWriter w,bool hypertech)
    {
        string id = hypertech ? "turbo_booster_hypertech" : "turbo_booster_adv";
        var text = new LaboratoryText(w,StockItem.Item(id),("charge","Charge: {0}/{1}"),("rate","Recharge: {0} per cycle (level {1})"));
        var states = hypertech ? null : new[] { StockItem.Art(id), StockItem.Art(id, "charging"), StockItem.Art(id, "ready") };
        var d = new WorkstationDefinition(StockItem.Item(id),ShapeGrid.Rectangle(3,hypertech?3:2),(b,def) =>
        {
            var tool = new AccumulatingBooster(def,b,hypertech,text);
            b.Add<ITurboBooster>(tool); b.Add<IItemTargetTool>(tool); b.Add<IItemProcessor>(tool); b.Add<IItemMachine>(tool);
            b.Add<IWorkstationAccess>(tool); b.Add<IItemContents>(tool); b.Add<IRechargeableMachine>(tool); b.Add<ISocketStorage>(tool);
            if (hypertech) b.Add<IBoosterUpgrade>(tool);
            b.Add<IItemInventoryPanel>(new FarmPanel(() => tool.Slots,new FarmPanel.Section(FarmPanel.Socket(0),backdrop:FarmPanel.Battery,icon:FarmPanel.Power)));
            if (!hypertech)
            {
                b.Add<IItemSpriteVariant>(new FarmArtwork(_=>states[tool.charge>=15 ? 2 : tool.GetSlot(0).Item?.TryGet<IItemPower>(out var supply)==true && supply.CanSupply(5) ? 1 : 0]));
            }
        });
        d.DefaultName = hypertech ? "Hypertech Turbo Booster" : "Advanced Turbo Booster";
        d.DefaultUnitValue = hypertech ? 15000 : 300;
        StockItem.Art(id).Bind(d);
        d.AddCategory(w.Categories.Get(StockItem.Category("tool"))); w.Register(d); w.SetWindowBuilder(d.Id,ItemInventoryWindow.FromItem);
    }
    public bool IsSocketSlot(int slot) => slot==0;
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(0).Item,amount);
    public bool CanImprove => hypertech && rate <= int.MaxValue-5;
    public bool TryImprove()
    {
        if (!CanImprove) return false;
        rate+=5; MarkDataChanged(); return true;
    }
    private bool Owned(IGameItem item) => Owner.Components.Possession is { } held && ReferenceEquals(item.Components.Possession,held);
    private static bool Allows(IGameItem item) => !item.TryGet<ITurboPowerAdmission>(out var supply) || supply.AllowsBoost;
    public bool CanUseOn(IGameItem target) => target != null && target != Owner && Owned(target) &&
        (!hypertech && target.TryGet<IBoosterUpgrade>(out var upgrade) && upgrade.CanImprove ||
         charge>=15 && TurboBoost.CheckTarget(Owner,target,Owned,Allows).CanRun);
    public bool TryUseOn(IGameItem target)
    {
        if (Busy || !CanUseOn(target)) return false;
        Busy = true;
        try
        {
            if (!hypertech && target.TryGet<IBoosterUpgrade>(out var upgrade) && upgrade.TryImprove())
            { Owner.Destroy(); return true; }
            if (charge<15 || !TurboBoost.TryProcessTarget(Owner,target,Owned,Allows)) return false;
            charge-=15; MarkDataChanged(); return true;
        }
        finally { Busy=false; }
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (Busy || !hypertech && charge>=15 || charge>long.MaxValue-rate ||
            GetSlot(0).Item?.TryGet<IItemPower>(out var power)!=true || !power.TrySupply(rate)) return false;
        charge+=rate; MarkDataChanged(); return true;
    }
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter writer)
    {
        writer.Add(new ItemInfoEntry(text["charge"].Format(charge,15)));
        if (hypertech) writer.Add(new ItemInfoEntry(text["rate"].Format(rate,rate/5)));
    }
    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation); data["rate"]=rate; data["charge"]=charge; return data;
    }
    public override void ReadData(JObject data,int version,IItemFactory operation)
    {
        if ((int?)data?["rate"] is not int r || r<5 || r%5 != 0 || !hypertech && r!=5 ||
            (long?)data["charge"] is not long c || c<0 || !hypertech && c>15) throw new ArgumentException("Invalid booster state.");
        base.ReadData(data,version,operation); rate=r; charge=c;
    }
}
