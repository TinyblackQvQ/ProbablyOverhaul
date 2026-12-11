using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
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
        var hints = new LaboratoryText(w,StockItem.Item("energy_credit_hyp"),("output","Output: {0} kJ per cycle, unlimited"),
            ("upgrade","Upgrade: Electronic Parts (Hypertech), +{0} kJ output each ({1} applied)"), ("connected","Connected to: {0} ({1} kJ)"),
            ("draw_ok","Machine draw within output"), ("draw_over","Machine draw exceeds output: no power"));
        StockItem.Define(w,"energy_credit_hyp","Hypertech Power Cell",2500,StockItem.Art("energy_credit_hyp"),1,2,b =>
        {
            var cell = new LimitedOutputCell(hints);
            b.Add<IItemPower>(cell); b.Add<IItemUnitValue>(cell); b.Add<IItemDropTarget>(cell);
        },"power_source","energy_cell");
        var shape = ShapeGrid.Rectangle(2,2);
        NeuralCore("system_uncapped_neural_core", "Uncapped Neural Core", 1500, 4, new ModuleStats(200,-100,100),
            StockItem.Art("system_uncapped_neural_core"));
        NeuralCore("system_capped_neural_core", "Capped Neural Core", 250, 3, new ModuleStats(100,-100,50),
            new ShopSpriteReference("Items/items_module","module_black_4"));
        void NeuralCore(string id, string name, int price, int restriction, ModuleStats stats, ShopSpriteReference sprite)
        {
            var art = new[] { sprite };
            var core = new ItemDefinition(StockItem.Item(id), b =>
                UniversalModule.Attach(b,art,stats,2,StockItem.Item("system_module_ruined"),affixes,fixedShape:shape))
                { DefaultName = name, DefaultUnitValue = price };
            core.AddCategory(w.Categories.Get(StockItem.Category("module")));
            Contraband.Mark(core,w.Categories.Get(StockItem.Category("contraband")),restriction);
            w.Register(core);
        }
        AccumulatingBooster.Register(w,false); AccumulatingBooster.Register(w,true);
    }
}
internal sealed class LimitedOutputCell : ItemComponent,IItemDropTarget,IReservableItemPower,IItemUnitValue,IItemInfoProvider,IItemStateComponent
{
    private int upgrades;
    private long value;
    private int Output => 12 + 10*upgrades;
    private readonly I18n.TextRef outputText, upgradeText, connectedText, drawOk, drawOver;
    private long textRevision = -1;
    private int displayedOutput, displayedDraw, hostId, hostVersion, cellVersion, hostReadAt;
    private string outputLine, upgradeLine, hostName, connectedLine;
    public ItemDropHandlers OnDropItem { get; }
    public long UnitValue => Owner.Definition.DefaultUnitValue + value;
    internal LimitedOutputCell(LaboratoryText text)
    {
        outputText = text["output"]; upgradeText = text["upgrade"]; connectedText = text["connected"];
        drawOk = text["draw_ok"]; drawOver = text["draw_over"];
        OnDropItem = new ItemDropHandlers(this,Upgrade,Accept);
    }
    private bool Accept(IGameItem item) => item.TryGet<IHypertechCharge>(out _) && upgrades < (int.MaxValue-12)/10 &&
        item.UnitValue <= long.MaxValue-UnitValue;
    private bool Upgrade(IGameItem part)
    {
        if (!Accept(part)) return false;
        value += part.UnitValue; upgrades++; UpgradeMaterial.Consume(part); MarkDataChanged();
        ItemSound.Play(Owner,GameAudio.Ratchet);
        return true;
    }
    public int Available => Owner?.Lifecycle == ItemLifecycle.Alive ? Output : 0;
    public bool CanSupply(int amount) => Owner?.Lifecycle == ItemLifecycle.Alive && (uint)amount <= Output;
    public bool TrySupply(int amount) => CanSupply(amount);
    public PowerReservation ReserveUpTo(int maximum)
    {
        int draw = TrySupplyUpTo(maximum);
        return draw > 0 ? new PowerReservation(draw, static _ => { }) : null;
    }
    public int TrySupplyUpTo(int maxAmount)
    {
        if (maxAmount < 0) throw new ArgumentOutOfRangeException(nameof(maxAmount));
        return Owner?.Lifecycle == ItemLifecycle.Alive ? Math.Min(Output, maxAmount) : 0;
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter writer)
    {
    var item = context.Item;
        bool languageChanged = textRevision != outputText.Revision;
        if (languageChanged || displayedOutput != Output)
        {
            textRevision = outputText.Revision;
            displayedOutput = Output;
            outputLine = outputText.Format(Output);
            upgradeLine = upgradeText.Format(10, upgrades);
            if (languageChanged) connectedLine = null;
        }
        writer.Add(new ItemInfoEntry(outputLine, null, ItemHintStyle.Progress));
        writer.Add(new ItemInfoEntry(upgradeLine, null, ItemHintStyle.Progress));
        var holder = item.ImmediateHolder();
        var host = (holder as IItemOwnedComponent)?.Owner ?? holder as IGameItem;
        if (host?.TryGet<IMachinePowerDraw>(out var machine) != true) return;
        int now = Environment.TickCount;
        int version = host.Components.InformationVersion;
        int itemVersion = item.Components.InformationVersion;
        // Host edits invalidate immediately. Poll only the hovered cell for modules that write without notification.
        if (connectedLine == null || hostId != host.InstanceId || hostVersion != version || cellVersion != itemVersion ||
            unchecked((uint)(now - hostReadAt)) >= 1000)
        {
            int draw = machine.PowerDraw;
            string name = host.DisplayName;
            if (connectedLine == null || displayedDraw != draw || hostName != name)
                connectedLine = connectedText.Format(name, draw);
            displayedDraw = draw;
            hostName = name;
            hostId = host.InstanceId;
            hostVersion = version;
            cellVersion = itemVersion;
            hostReadAt = now;
        }
        writer.Add(new ItemInfoEntry(connectedLine, null, ItemHintStyle.Progress));
        writer.Add(displayedDraw <= Output ? new ItemInfoEntry(drawOk.Value, null, ItemHintStyle.Complete)
            : new ItemInfoEntry(drawOver.Value, null, ItemHintStyle.Caution));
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
internal sealed class AccumulatingBooster : Workstation,IMachinePowerDraw,ITurboBooster,ITurboBoosterCharge,IBoosterUpgrade,IItemProcessor,IRechargeableMachine,ISocketStorage,IItemInfoProvider
{
    private static readonly ResourceId BoostSound = new("ps", "sound", "turbo");
    private readonly bool hypertech;
    private readonly LaboratoryText text;
    private int rate = 5;
    public int PowerDraw => rate;
    private long charge;
    public long Charge => charge;
    public int ChargeThreshold => 15;
    public int ChargeRate => rate;
    public bool AccumulatesCharges => hypertech;
    private (long charge, int rate, long language)? lastReading;
    private ItemInfoEntry statusLine, progressLine, storedLine, rateLine, upgradeLine;
    private AccumulatingBooster(WorkstationDefinition d,ItemBuilder b,bool hypertech,LaboratoryText text)
        : base(d,b.Factory,1,(i,slot) => i.TryGet<IItemPower>(out _)) { this.hypertech = hypertech; this.text=text; }
    internal static void Register(ItemWriter w,bool hypertech)
    {
        string id = hypertech ? "turbo_booster_hypertech" : "turbo_booster_adv";
        var resource = StockItem.Item(id);
        var text = new LaboratoryText(w, resource, ("status", "Status: {0}"), ("ready", "Ready"),
            ("charging", "Charging"), ("charge", "Charge: {0}/{1}"));
        if (hypertech)
        {
            var texts = w.Texts.ForSource(resource.Source);
            text.Set("stored", texts.Bind(resource, "stored", "Stored uses: {0}"));
            text.Set("rate", texts.Bind(resource, "rate", "Recharge: {0} per cycle (level {1})"));
            text.Set("upgrade", texts.Bind(resource, "upgrade", "Use an Advanced Turbo Booster to increase charge speed and power draw."));
        }
        var states = hypertech ? null : new[] { StockItem.Art(id), StockItem.Art(id, "charging"), StockItem.Art(id, "ready") };
        var d = new WorkstationDefinition(StockItem.Item(id),ShapeGrid.Rectangle(3,hypertech?3:2),(b,def) =>
        {
            var tool = new AccumulatingBooster(def,b,hypertech,text);
            b.Add<IItemInfoProvider>(tool);
            b.Add<IMachinePowerDraw>(tool);
            b.Add<ITurboBooster>(tool); b.Add<ITurboBoosterCharge>(tool); b.Add<IItemTargetTool>(tool); b.Add<IItemProcessor>(tool); b.Add<IItemMachine>(tool);
            b.Add<IWorkstationAccess>(tool); b.Add<IItemContents>(tool); b.Add<IRechargeableMachine>(tool); b.Add<ISocketStorage>(tool);
            if (hypertech) b.Add<IBoosterUpgrade>(tool);
            var panel = FarmPanel.Create(() => tool.Slots, () => tool, new FarmPanel.Section(FarmPanel.Socket(0), backdrop: FarmPanel.Battery, icon: FarmPanel.Power, sectionType: MachineSectionTypes.Power));
            b.Add<IItemInventoryPanel>(panel);
            b.Add<IMachineSectionLayout>(panel);
            if (!hypertech)
            {
                ShabbyItemCondition.AttachTo(b);
                b.Add<IItemSpriteVariant>(new FarmArtwork(_=>states[tool.charge>=15 ? 2 : tool.GetSlot(0).Item?.TryGet<IItemPower>(out var supply)==true && supply.CanSupply(5) ? 1 : 0]));
            }
        });
        d.DefaultName = hypertech ? "Hypertech Turbo Booster" : "Advanced Turbo Booster";
        d.DefaultUnitValue = hypertech ? 15000 : 300;
        StockItem.Art(id).Bind(d);
        d.AddCategory(w.Categories.Get(StockItem.Category("tool"))); w.Register(d); w.SetWindowBuilder(d.Id,ItemInventoryWindow.FromItem);
    }
    public bool IsSocketSlot(int slot) => slot==0;
    protected override bool IsBatterySocket(int index) => index == 0;
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(0).Item,amount);
    public bool CanImprove => Owner?.Lifecycle == ItemLifecycle.Alive && hypertech && rate <= int.MaxValue-5;
    public bool TryImprove()
    {
        RequireRuntimeMutation();
        if (!CanImprove) return false;
        rate+=5; MarkDataChanged(); return true;
    }
    private bool Owned(IGameItem item) => Owner.Components.Possession is { } held && ReferenceEquals(item.Components.Possession,held);
    private static bool Allows(IGameItem item) => !item.TryGet<ITurboPowerAdmission>(out var supply) || supply.AllowsBoost;
    public bool CanUseOn(IGameItem target) => Owner?.Lifecycle == ItemLifecycle.Alive && target?.Lifecycle == ItemLifecycle.Alive && target != Owner && Owned(target) &&
        (!hypertech && target.TryGet<IBoosterUpgrade>(out var upgrade) && upgrade.CanImprove &&
            (GetSlot(0).Item == null || ChargingEquipment.ShopOf(Owner) != null) ||
         charge>=15 && TurboBoost.CheckTarget(Owner,target,Owned,Allows).CanRun);
    public bool TryUseOn(IGameItem target)
    {
        RequireRuntimeMutation();
        if (Busy || !CanUseOn(target)) return false;
        Busy = true;
        try
        {
            if (!hypertech && target.TryGet<IBoosterUpgrade>(out var upgrade) && upgrade.CanImprove)
            {
                var shop = ChargingEquipment.ShopOf(Owner);
                if (GetSlot(0).Item != null && shop == null) return false;
                if (!upgrade.TryImprove()) return false;
                try
                {
                    if (Storage.TryExport(0, out var cell)) shop.RestoreItem(cell);
                    ItemSound.Play(Owner, BoostSound);
                }
                finally { Owner.Destroy(); }
                return true;
            }
            if (charge<15 || !TurboBoost.TryProcessTarget(Owner,target,Owned,Allows)) return false;
            charge-=15; MarkDataChanged(); ItemSound.Play(Owner, BoostSound); return true;
        }
        finally { Busy=false; }
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        RequireRuntimeMutation();
        if (Owner?.Lifecycle != ItemLifecycle.Alive || Busy || !hypertech && charge>=15 || charge>long.MaxValue-rate ||
            GetSlot(0).Item?.TryGet<IItemPower>(out var power)!=true || !power.TrySupply(rate)) return false;
        charge+=rate; MarkDataChanged(); return true;
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter writer)
    {
        var key = (charge, rate, text["charge"].Revision);
        if (lastReading != key)
        {
            bool ready = charge >= 15;
            long progress = hypertech ? charge % 15 : charge;
            statusLine = new ItemInfoEntry(text["status"].Format(text.Get(ready ? "ready" : "charging")), null,
                ready ? ItemHintStyle.Complete : ItemHintStyle.Progress);
            progressLine = new ItemInfoEntry(text["charge"].Format(progress, 15), progress, 15);
            if (hypertech)
            {
                if (ready) storedLine = new ItemInfoEntry(text["stored"].Format(charge / 15));
                rateLine = new ItemInfoEntry(text["rate"].Format(rate, rate / 5));
                upgradeLine = new ItemInfoEntry(text.Get("upgrade"), null, ItemHintStyle.Muted);
            }
            lastReading = key;
        }
        writer.Add(statusLine);
        writer.Add(progressLine);
        if (!hypertech) return;
        if (charge >= 15) writer.Add(storedLine);
        writer.Add(rateLine);
        writer.Add(upgradeLine);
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
