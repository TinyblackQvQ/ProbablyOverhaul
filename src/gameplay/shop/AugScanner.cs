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

public interface IAugScanner : IPlayerItemUse
{
    bool? Reading(ShopVisit visit);
}

internal sealed class AugScanner : Workstation, IAugScanner, IItemInfoProvider, ISocketStorage, IRechargeableMachine
{
    private static readonly string scanned = new ResourceId("ps","observation","aug_scan").FullId;
    private static readonly ResourceId detected = new("ps","sound","tools/aug_alert"), clear = new("ps","sound","tools/scan");
    private readonly LaboratoryText text;
    private AugScanner(WorkstationDefinition d,ItemBuilder b,LaboratoryText text) :
        base(d,b.Factory,1,(item,slot) => item.TryGet<IItemPower>(out _)) => this.text = text;
    public DialogueText ActionName => text["activate"];
    private IItemPower Power => GetSlot(0).Item?.TryGet<IItemPower>(out var p) == true ? p : null;
    protected override bool IsBatterySocket(int index) => index == 0;
    public bool IsSocketSlot(int index) => index == 0;
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(0).Item,amount);
    public bool? Reading(ShopVisit visit) => (bool?)visit?.Data[scanned];
    public bool CanUse(Player player) => player != null && player.HeldItems.Contains(Owner) &&
        player.Inventory?.Session?.CurrentVisit is { } visit && !Reading(visit).HasValue && Power?.CanSupply(25) == true;
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        var visit = player.Inventory.Session.CurrentVisit;
        bool augmented = visit.TryGet<ICustomerIdentity>(out var subject) && subject.IsAug;
        if (!Power.TrySupply(25)) return false;
        visit.Data[scanned] = augmented;
        ItemSound.Play(Owner,augmented ? detected : clear);
        MarkDataChanged();
        return true;
    }
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(text["power"].Format(25)));
        if (ChargingEquipment.ShopOf(Owner)?.CurrentVisit is { } visit)
            output.Add(new ItemInfoEntry(text.Get(Reading(visit) switch { true => "detected", false => "clear", null => "ready" })));
    }
    internal static void Register(ItemWriter w)
    {
        var id = StockItem.Item("aug_scanner");
        var text = new LaboratoryText(w,id,("power","{0} power per scan"),("activate","Scan"),("ready","Ready to scan"),
            ("detected","Aug detected"),("clear","No aug detected"));
        var def = new WorkstationDefinition(id,ShapeGrid.Rectangle(2,3),(b,d) =>
        {
            var scanner = new AugScanner(d,b,text);
            b.Add<IAugScanner>(scanner); b.Add<IPlayerItemUse>(scanner); b.Add<IItemMachine>(scanner); b.Add<IWorkstationAccess>(scanner);
            b.Add<ISocketStorage>(scanner); b.Add<IItemContents>(scanner); b.Add<IRechargeableMachine>(scanner);
            b.Add<IItemInventoryPanel>(new FarmPanel(() => scanner.Slots,new FarmPanel.Section(FarmPanel.Socket(0),backdrop:FarmPanel.Battery,icon:FarmPanel.Power)));
        });
        def.DefaultName = "Aug Scanner"; def.DefaultUnitValue = 200;
        StockItem.Art(id.Id).Bind(def);
        def.AddCategory(w.Categories.Get(StockItem.Category("container"))); w.Register(def);
        w.SetWindowBuilder(def.Id,ItemInventoryWindow.FromItem);
    }
}
