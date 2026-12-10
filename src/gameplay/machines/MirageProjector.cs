using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

/// <summary>The display bonus earned by the last powered projector for this shop day.</summary>
public sealed class ProjectorDisplay : IHostStateComponent, IHostComponentLifetime
{
    private readonly IModifiableProperty<int> attraction;
    public int Bonus { get; private set; }
    public ProjectorDisplay(ShopSession shop) => attraction = shop.AttractionAdjustment;

    public void SetBonus(int value)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        if (value == 0) attraction.RemoveModifier(this);
        else attraction.SetModifier(this, value);
        Bonus = value;
    }

    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "projector_display");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    JObject IHostStateComponent.SaveState(IItemFactory factory) => Bonus == 0 ? null : new JObject { ["bonus"] = Bonus };
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory) => SetBonus((int)data["bonus"]);
    void IHostComponentLifetime.OnRemoved() => SetBonus(0);
}

internal sealed class MirageProjector : Workstation, IMachinePowerDraw, IRechargeableMachine, ISocketStorage, IItemProcessor, IModuleBreakdownReceiver, IItemInfoProvider
{
    internal static readonly ResourceId Id = StockItem.Item("mirage_projector");
    private static readonly ResourceId note = StockItem.Item("postit");
    private static readonly SlotGrid modules = new(1,7,5);
    private const int Manual = 36, BaseDraw = 16;
    private readonly TextRef activeText, idleText, required, daily, baseDraw, insufficient;
    private int statsRevision = -1, cachedPower, cachedBonus, displayedDraw = -1;
    private long lineRevision;
    private string powerLine;
    private bool active;
    private QuantityTooltip bonusLine;
    private MirageProjector(WorkstationDefinition definition, IItemFactory factory, TextRef active, TextRef idle,
        TextRef required, TextRef daily, TextRef baseDraw, TextRef insufficient)
        : base(definition,factory,Manual+1,Accepts,null,new[] { modules },true)
    {
        activeText = active; idleText = idle; this.required = required; this.daily = daily;
        this.baseDraw = baseDraw; this.insufficient = insufficient;
    }
    private static bool Accepts(IGameItem item,int index) => index switch {
        0 => item.TryGet<IItemPower>(out _), Manual => item.Definition.Id.Equals(note), _ => item.TryGet<IMachineModule>(out _)
    };
    protected override bool IsBatterySocket(int index) => index == 0;
    public bool IsSocketSlot(int index) => !modules.ContainsIndex(index);
    protected override bool CanExport(int index,string side) => base.CanExport(index,side) && (!modules.ContainsIndex(index) || CanRemoveInstalledModule(index));
    bool IModuleBreakdownReceiver.TryReplaceModule(IGameItem installed,IGameItem replacement) =>
        Storage.TryGetPlacement(installed,out var p) && modules.ContainsIndex(p.OriginIndex) &&
        replacement.TryGet<IMachineModule>(out _) && Storage.TryReplaceGridItem(installed,replacement);
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(0).Item,amount);
    private void UpdateStats()
    {
        int revision = Owner.Components.InformationVersion;
        if (statsRevision == revision) return;
        var stats = ModuleStats.FromBay(Storage,modules);
        cachedPower = (int)Math.Clamp(BaseDraw - BaseDraw * (long)stats.Efficiency/100,0,int.MaxValue);
        cachedBonus = Math.Max(0,100 + stats.Performance/4 + stats.Quality/2);
        statsRevision = revision;
    }
    public int PowerDraw { get { UpdateStats(); return cachedPower; } }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        RequireRuntimeMutation();
        if (trigger != ItemProcessTrigger.Overnight || Busy) return false;
        if (OutingStashScope.IsPowerSuppressed(Owner) || ChargingEquipment.ShopOf(Owner) is not { } shop)
        {
            if (active) { active = false; MarkDataChanged(); }
            return false;
        }
        Busy = true;
        try
        {
            UpdateStats();
            bool supplied = GetSlot(0).Item?.TryGet<IItemPower>(out var power) == true && power.TrySupply(cachedPower);
            if (active != supplied) { active = supplied; MarkDataChanged(); }
            if (!supplied) return false;
            shop.Get<ProjectorDisplay>().SetBonus(cachedBonus);
            ModuleAffixes.AfterRun(Storage,modules);
            return true;
        }
        finally { Busy = false; }
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        UpdateStats();
        output.Add(bonusLine.Get(active ? activeText : idleText,cachedBonus,"0").WithPresentation(active ? ItemHintStyle.Complete : ItemHintStyle.Caution));
        if (displayedDraw != cachedPower || lineRevision != required.Revision)
        {
            powerLine = required.Value + daily.Format(cachedPower) + (cachedPower == BaseDraw ? "" : baseDraw.Format(BaseDraw));
            displayedDraw = cachedPower; lineRevision = required.Revision;
        }
        output.Add(new ItemInfoEntry(powerLine,null,ItemHintStyle.Progress));
        if (GetSlot(0).Item?.TryGet<IItemPower>(out var power) != true || !power.CanSupply(cachedPower))
            output.Add(new ItemInfoEntry(insufficient.Value,null,ItemHintStyle.Warning));
    }
    public override JObject SaveData(IItemFactory operation)
    {
        var data=base.SaveData(operation); data["active"]=active; return data;
    }
    public override void ReadData(JObject data,int version,IItemFactory operation)
    {
        bool restored=data.Value<bool>("active");
        base.ReadData(data,version,operation); active=restored; statsRevision=-1; MarkDataChanged();
    }
    internal static void InstallInstructions(IItemFactory factory,IGameItem projector) =>
        MachineInstructions.Install(factory,projector);
    internal static void Register(ItemWriter w)
    {
        var active = w.Texts.Bind(Id,"active"); var idle = w.Texts.Bind(Id,"inactive");
        var required = w.Texts.Bind(Id,"energy_heading"); var daily = w.Texts.Bind(Id,"daily_draw");
        var baseDraw = w.Texts.Bind(Id,"base_draw"); var insufficient = w.Texts.Bind(Id,"insufficient");
        var moduleLabel = w.Texts.Bind(Id,"modules");
        var def = new WorkstationDefinition(Id,ShapeGrid.Rectangle(3,3),(b,d) => {
            var machine = new MirageProjector(d,b.Factory,active,idle,required,daily,baseDraw,insufficient);
            machine.BindModuleBay(b,modules);
            b.Add<IItemMachine>(machine); b.Add<IWorkstationAccess>(machine); b.Add<IItemContents>(machine); b.Add<ISocketStorage>(machine);
            b.Add<IMachinePowerDraw>(machine); b.Add<IRechargeableMachine>(machine); b.Add<IItemProcessor>(machine); b.Add<IItemInfoProvider>(machine);
            var panel = FarmPanel.Create(()=>machine.Slots, ()=>machine,
                new FarmPanel.Section(FarmPanel.Socket(0),null,FarmPanel.Battery,FarmPanel.Power,MachineSectionTypes.Power),
                new FarmPanel.Section(modules,"modules",sectionType:MachineSectionTypes.Modules),
                new FarmPanel.Section(FarmPanel.Socket(Manual),null,FarmPanel.Note,FarmPanel.NoteIcon,MachineSectionTypes.Manual));
            b.Add<IItemInventoryPanel>(panel);
            b.Add<IMachineSectionLayout>(panel);
        }) { DefaultName="Mirage Projector", DefaultUnitValue=400 };
        StockItem.Art(Id.Id).Bind(def);
        foreach (var kind in new[] {"machine","container","standard_machine","protected_property"}) def.AddCategory(w.Categories.Get(StockItem.Category(kind)));
        w.Register(def);
        w.SetWindowBuilder(Id,item=>new ItemInventoryWindow(item.Get<IItemInventoryPanel>(),null,
            key=>key == "modules" ? moduleLabel.Value : key));
    }
}
