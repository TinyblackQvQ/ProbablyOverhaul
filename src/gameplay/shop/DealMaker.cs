using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal sealed class DealMaker : Workstation, IMachinePowerDraw, IPlayerItemUse, IItemInfoProvider, ISocketStorage, IRechargeableMachine,
    IItemPanelCommands, IItemPanelCommandRevision, IItemWindow
{
    private static readonly SlotGrid modules = new(1,7,5);
    private static readonly ResourceId note = StockItem.Item("postit");
    private readonly LaboratoryText text;
    private QuantityTooltip usedHint,bonusHint,costHint;
    private readonly FarmPanel panel;
    private ShopVisit lastVisit;
    private int? lastBonus;
    private int contentRevision, commandRevision, checkedAt;
    private DealMaker(WorkstationDefinition def, ItemBuilder b, LaboratoryText words) :
        base(def,b.Factory,37,Accepts,null,new[] {modules},true)
    {
        text = words;
        panel = new FarmPanel(() => Slots,new FarmPanel.Section(FarmPanel.Socket(0),"power",FarmPanel.Battery,FarmPanel.Power),
            new FarmPanel.Section(modules,"modules"),new FarmPanel.Section(FarmPanel.Socket(36),"note",FarmPanel.Note,FarmPanel.NoteIcon));
    }
    private static bool Accepts(IGameItem item,int slot) => slot switch
    {
        0 => item.TryGet<IItemPower>(out _), 36 => item.Definition.Id.Equals(note), _ => item.TryGet<IMachineModule>(out _)
    };
    protected override bool IsBatterySocket(int index) => index == 0;
    public bool IsSocketSlot(int index) => !modules.ContainsIndex(index);
    protected override bool CanExport(int index,string side) =>
        base.CanExport(index,side) && (!modules.ContainsIndex(index) || CanRemoveInstalledModule(index));
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(0).Item,amount);
    public int PowerDraw => Settings().Power;
    private (int Power,int Bonus) Settings()
    {
        ModuleStats stats = default;
        foreach (var slot in Slots.Contents)
            if (modules.ContainsIndex(slot.MainIndex) && slot.Item.TryGet<IMachineModule>(out var module)) stats += module.Contribution;
        return ((int)Math.Clamp(25 - 25L * ((long)stats.Performance + stats.Efficiency) / 100,1,int.MaxValue),Math.Max(0,10 + stats.Quality / 10));
    }
    public DialogueText ActionName => text["activate"];
    private Player HeldBy => Owner.Components.Possession?.Owner as Player;
    private ShopVisit Visit(Player player) => player != null && player == HeldBy ? player.Inventory?.Session?.CurrentVisit : null;
    public bool CanUse(Player player) => Visit(player) is { } visit && !visit.GetBargainBonus().HasValue &&
        GetSlot(0).Item?.TryGet<IItemPower>(out var battery) == true && battery.CanSupply(Settings().Power);
    public bool TryUse(Player player)
    {
        if (Visit(player) is not { } visit || visit.GetBargainBonus().HasValue || GetSlot(0).Item?.TryGet<IItemPower>(out var battery) != true) return false;
        var settings = Settings();
        if (!visit.TryApplyBargainAnalysis(settings.Bonus,() => battery.TrySupply(settings.Power))) return false;
        Gameplay.ItemSound.Play(Owner, Gameplay.GameAudio.ModuleInsert);
        MarkDataChanged();
        return true;
    }
    public int CommandRevision
    {
        get
        {
            var visit = Visit(HeldBy);
            int now = Environment.TickCount, version = Owner.Components.InformationVersion;
            if (version != contentRevision || visit != lastVisit || visit?.GetBargainBonus() != lastBonus || unchecked((uint)(now - checkedAt)) >= 1000)
            {
                contentRevision = version; lastVisit = visit; lastBonus = visit?.GetBargainBonus(); checkedAt = now;
                unchecked { commandRevision++; }
            }
            return commandRevision;
        }
    }
    public int Count => 1;
    public string TitleKey => "control";
    public string LabelKey(int index) => "activate";
    public string Label(int index) => text.Get("activate");
    public bool CanExecute(int index) => index == 0 && CanUse(HeldBy);
    public bool Execute(int index) => index == 0 && TryUse(HeldBy);
    public ItemWindowContent Build(IGameItem item) => new ItemInventoryWindow(panel,this,text.Get,controls =>
        controls.SectionRow(MachineSection.Inventory(panel,0),MachineSection.Inventory(panel,1),MachineSection.Actions(this),MachineSection.Inventory(panel,2)));
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter output)
    {
        var settings = Settings();
        var visit = Visit(HeldBy);
        output.Add(visit?.GetBargainBonus() is int bonus ? usedHint.Get(text["used"],bonus,"0") :
            new ItemInfoEntry(text.Get(visit == null ? "no_customer" : "ready")));
        output.Add(bonusHint.Get(text["chance"],settings.Bonus,"0"));
        output.Add(costHint.Get(text["cost"],settings.Power,"0"));
    }
    internal static void Register(ItemWriter w)
    {
        var id = StockItem.Item("deal_maker");
        var words = new LaboratoryText(w,id,("activate","Activate"),("power","Power"),("modules","Modules"),("note","Note"),("control","Control"),
            ("no_customer","No customer present."),("used","Customer already under effect (+{0}%)."),("ready","Ready to analyze this customer."),
            ("chance","Bargain success bonus: +{0}%"),("cost","Power consumption: {0}"));
        var def = new WorkstationDefinition(id,ShapeGrid.Rectangle(3,2),(b,d) =>
        {
            var machine = new DealMaker(d,b,words);
            machine.BindModuleBay(b,modules);
            b.Add<IPlayerItemUse>(machine); b.Add<IMachinePowerDraw>(machine); b.Add<IItemMachine>(machine); b.Add<IWorkstationAccess>(machine);
            b.Add<ISocketStorage>(machine); b.Add<IItemContents>(machine); b.Add<IRechargeableMachine>(machine);
            b.Add<IItemCommands>(machine); b.Add<IItemInventoryPanel>(machine.panel); b.Add<IItemWindow>(machine);
        }) { DefaultName = "Deal Maker", DefaultUnitValue = 400 };
        StockItem.Art(id.Id).Bind(def);
        foreach (var group in new[] {"machine","container","standard_machine"}) def.AddCategory(w.Categories.Get(StockItem.Category(group)));
        w.Register(def); w.SetWindowBuilder(id,item => item.Get<IItemWindow>().Build(item));
    }
}
