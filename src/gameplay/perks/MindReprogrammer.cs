using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Presentation.WindowUI;

namespace ProbablyOverhaul.Gameplay;

public interface IMindReprogrammer : IItemComponent
{
    int Charges { get; }
    int CooldownDays { get; }
    bool CanApply(Player owner, PerkDefinition perk);
    bool TryApply(Player owner, PerkDefinition perk);
}

public interface IHypertechCharge : IItemComponent { }

internal sealed class MindReprogrammer : ItemComponent, IMindReprogrammer, IItemProcessor, ITurboBoostTarget, IItemDropTarget,
    IItemUnitValue, IItemInfoProvider, IItemWindow, IItemStateComponent
{
    private readonly PerkRegistry perks;
    private readonly LaboratoryText text;
    private long materialValue;
    private bool applying;
    public int Charges { get; private set; }
    public int CooldownDays { get; private set; }
    public long UnitValue => Owner.Definition.DefaultUnitValue + materialValue;
    public ItemDropHandlers OnDropItem { get; }
    private MindReprogrammer(PerkRegistry perks,LaboratoryText text)
    {
        this.perks = perks; this.text = text;
        OnDropItem = new ItemDropHandlers(this,Charge,CanCharge);
    }
    private bool CanCharge(IGameItem material) => material.TryGet<IHypertechCharge>(out _) &&
        Charges < int.MaxValue && material.UnitValue <= long.MaxValue-UnitValue && !applying;
    private bool Charge(IGameItem material)
    {
        if (!CanCharge(material)) return false;
        Charges++;
        materialValue += material.UnitValue;
        material.Destroy();
        MarkDataChanged();
        return true;
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (CooldownDays == 0 || applying) return false;
        CooldownDays--; MarkDataChanged(); return true;
    }
    public bool CanApply(Player owner,PerkDefinition perk)
    {
        if (applying || owner == null || Owner?.Lifecycle != ItemLifecycle.Alive || !owner.HeldItems.Contains(Owner) ||
            perk?.Starting?.MindEditable != true || CooldownDays != 0 || !perks.Definitions.Contains(perk)) return false;
        long cost = Math.Abs((long)perk.Starting.Cost);
        if (cost > Charges || cost > int.MaxValue/5) return false;
        if (owner.Get<PlayerPerks>().Owned.Contains(perk)) return true;
        if (perk.Starting.Disposition == PerkDisposition.Negative) return false;
        foreach (var owned in owner.Get<PlayerPerks>().Owned)
            if (perk.Starting.Excludes(owned.Id) || owned.Starting?.Excludes(perk.Id) == true) return false;
        return true;
    }
    public bool TryApply(Player owner,PerkDefinition perk)
    {
        if (!CanApply(owner,perk)) return false;
        applying = true;
        try
        {
            bool changed = owner.Get<PlayerPerks>().Owned.Contains(perk) ? owner.Get<PlayerPerks>().TryRemove(perk.Id) : owner.Get<PlayerPerks>().TryAdd(perk.Id);
            if (!changed) return false;
            int cost = Math.Abs(perk.Starting.Cost);
            Charges -= cost; CooldownDays = cost*5; MarkDataChanged(); return true;
        }
        finally { applying = false; }
    }
    private string Status() => CooldownDays == 0 ? text.Get("ready") : CooldownDays == 1 ? text.Get("tomorrow") : text["cooldown"].Format(CooldownDays);
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(text["charges"].Format(Charges)));
        output.Add(new ItemInfoEntry(Status()));
        output.Add(new ItemInfoEntry(text.Get("hint")));
    }
    public ItemWindowContent Build(IGameItem item)
    {
        if (item.Components.Possession?.Owner is not Player player) return null;
        var changed = HusbandryWindows.ItemChanges(item);
        var choices = perks.Definitions.Where(p => p.Starting?.MindEditable == true).ToArray();
        var rows = new List<WindowElement>();
        rows.Add(ReactiveText(new WindowValue<int>(() => Charges,changed),(_,charge) => text["charges"].Format(charge)));
        rows.Add(ReactiveText(new WindowValue<int>(() => CooldownDays,changed),(_,days) => Status()));
        var buttons = choices.Select(p => Button(new WindowCaption(_ => p.Starting.Title?.Value ?? p.Id.FullId),() => TryApply(player,p),
            new WindowValue<bool>(() => CanApply(player,p),changed),96)).ToArray();
        for (int i = 0; i < buttons.Length; i+=3) rows.Add(Row(3,buttons.Skip(i).Take(3).ToArray()));
        return new ItemPanelWindow(Column(3,rows.ToArray()));
    }
    public string StateKey => "probablystolen::component/mind_reprogrammer";
    public int SchemaVersion => 1;
    public JObject SaveData() => new(){["charges"]=Charges,["cooldown"]=CooldownDays,["materials"]=materialValue};
    public void ReadData(JObject data,int version)
    {
        if (version != 1 || (int?)data?["charges"] is not int charges || charges < 0 ||
            (int?)data["cooldown"] is not int days || days < 0 || (long?)data["materials"] is not long value || value < 0 ||
            value > long.MaxValue-Owner.Definition.DefaultUnitValue) throw new ArgumentException("Invalid reprogrammer state.");
        Charges = charges; CooldownDays = days; materialValue = value;
    }
    internal static void Register(ItemWriter w)
    {
        var texts = new LaboratoryText(w,StockItem.Item("mind_reprogrammer"),("ready","Ready"),("tomorrow","Ready in one day"),
            ("cooldown","Ready in {0} days"),("charges","Charges: {0}"),("hint","Supply hypertech electronics to replenish charges."));
        StockItem.Define(w,"mind_reprogrammer","Mind Reprogrammer",5000,StockItem.Art("mind_reprogrammer"),3,2,b =>
        {
            var device = new MindReprogrammer(w.Perks,texts);
            b.Add<IMindReprogrammer>(device); b.Add<IItemProcessor>(device); b.Add<ITurboBoostTarget>(device);
            b.Add<IItemDropTarget>(device); b.Add<IItemWindow>(device); b.Add<IItemUnitValue>(device);
        },"tool");
    }
}
