using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

public abstract class WaterInspectionTool : ItemComponent
{
    private readonly Chemical water;
    protected WaterInspectionTool(Chemical water) => this.water = water;
    public int? Read(IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || !item.TryGet<ILiquidContainer>(out var container)) return null;
        var mix = container.Contents;
        return mix.Volume > 0 && mix.Catalog.Contains(water) ? (int)(10000L*mix.GetAmount(water)/mix.Volume) : null;
    }

    public bool Mismatched(IGameItem item) => Read(item) is int actual && item.TryGet<IWaterQualityLabel>(out var label)
        && !label.Exposed && WaterTestStrip.Band(label.DisplayPurity) != WaterTestStrip.Band(actual);
    public virtual bool CanMatch(IGameItem item, ShopSession shop) => shop.Player.HeldItems.Contains(item) && Mismatched(item);
    public virtual bool Match(IGameItem item,ShopSession shop)
    {
        if (!CanMatch(item, shop)) return false;
        item.Get<IWaterQualityLabel>().SetLabel(Read(item).Value,true);
        return true;
    }
    public virtual bool CanConfront(IGameItem item,ShopSession shop) =>
        Mismatched(item) && VisitTradeStock.Contains(shop.CurrentVisit, item) && shop.Get<ShopCounterTrade>().CanDiscussTrade && !shop.Get<DialogueSession>().IsActive;
    public virtual bool Confront(IGameItem item,ShopSession shop)
    {
        if (!CanConfront(item,shop)) return false;
        var label = item.Get<IWaterQualityLabel>();
        int actual = Read(item).Value;
        bool higher = actual > label.DisplayPurity;
        string reason = higher ? "higher" : WaterTestStrip.Band(actual) switch { 4=>"rust",5=>"gutter",3=>"ghost",2=>"base",_=>"incorrect" };
        var visit = shop.CurrentVisit;
        var speaker = shop.CurrentCustomerName;
        shop.Get<DialogueSession>().Open(new Conversation("player",key => key == "player"
            ? new DialogueLine(null,new DialogueText("Mechanic","water_"+reason+"_player"),"customer") { Position = DialogueSpeakerPosition.Player }
            : new DialogueLine(speaker,new DialogueText("Mechanic","water_"+(reason=="base"?"ghost":reason)+"_client"))));
        label.SetLabel(actual,true);
        if (higher && visit.TryGet<ICustomerFaction>(out var faction)) faction.GetStanding(shop.Player)?.Change(3);
        VisitTradeStock.Find(shop.CurrentVisit)?.TryConsign(item,Trading.TradeValue.Of(item), applyMarket: true, adjustmentPercent: -15, adjustmentReason: Trading.TradePriceReasons.InspectionId);
        return true;
    }
}

public sealed class WaterScanner : WaterInspectionTool, IMeasuredLabelTool, IItemTargetTool, IItemInspectionTool, ITargetToolWindow
{
    private WeakReference<IGameItem> scanned;
    public WaterScanner(Chemical water) : base(water) { }
    public bool CanCorrectLabel(IGameItem item, ShopSession shop) => CanMatch(item,shop);
    public bool CorrectLabel(IGameItem item, ShopSession shop) => Match(item,shop);
    public int? Scan(IGameItem item)
    {
        int? purity = Read(item);
        if (item.TryGet<IWaterScanRecord>(out var record)) record.RecordScan(purity);
        return purity;
    }
    public bool CanInspect(IGameItem item) => item?.Lifecycle == ItemLifecycle.Alive && item.TryGet<ILiquidContainer>(out _);
    public bool CanUseOn(IGameItem item) => CanInspect(item);
    public bool TryInspect(IGameItem item)
    {
        if (!CanInspect(item)) return false;
        scanned = new WeakReference<IGameItem>(item);
        Scan(item);
        return true;
    }
    public bool TryUseOn(IGameItem item) => TryInspect(item);
    public bool HasResult(IGameItem tool) => scanned != null && scanned.TryGetTarget(out var item) && CanInspect(item);
    public ItemWindowContent Build(IGameItem owner) =>
        scanned != null && scanned.TryGetTarget(out var target) && target.Lifecycle == ItemLifecycle.Alive
        ? new ItemHostedWindow(new Unity.WaterScannerWindow(this,target)) : null;
}
