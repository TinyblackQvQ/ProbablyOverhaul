using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public interface ISecondHandItem : IItemComponent
{
    bool IsSecondHand { get; }
    void SetSecondHand(bool value);
}

internal sealed class Perfume : ItemComponent, ISecondHandItem, IItemInfoProvider, IPlayerItemUse, IItemStateComponent, ILateNightProcessor, IItemUnitValue, Trading.ITradePriceSource
{
    public void DescribePrice(int percent, System.Action<Trading.TradePriceLine> record) =>
        record(new Trading.TradePriceLine(Trading.TradePriceReasons.SecondHand, percent, true));
    private readonly int kind;
    private readonly bool refill;
    private int uses = 5, nights;
    private Perfume(int kind, bool refill) { this.kind = kind; this.refill = refill; }
    private I18n.TextRef charges, recharge, tomorrow;
    private QuantityTooltip rechargeHint;
    private static readonly string[] remainingUses = { "(0/5)", "(1/5)", "(2/5)", "(3/5)", "(4/5)", "(5/5)" };
    internal static void Attach(ItemWriter w, string id, int kind, bool refill)
    {
        var text=w.Texts.ForSource("ps");
        var regular=StockItem.Item("neuroactive_perfume"); var automatic=StockItem.Item("self_refilling_neuroactive_perfume");
        var charges = text.Bind(regular, "charges", "Uses left:");
        var recharge = text.Bind(automatic, "recharge", "Next use in {0} days");
        var tomorrow = text.Bind(automatic, "tomorrow", "Next use tomorrow");
        var secondHand=text.Bind(automatic,"second_hand");
        w.Items.Get(StockItem.Item(id)).Extend(b =>
        {
            var spray = new Perfume(kind, refill) { secondHand = secondHand, charges = charges, recharge = recharge, tomorrow = tomorrow };
            b.Add<IPlayerItemUse>(spray);
            if (refill) { b.Add<ILateNightProcessor>(spray); b.Add<ISecondHandItem>(spray); }
            else b.Add<IItemUnitValue>(spray);
        });
    }
    public bool IsSecondHand { get; private set; }
    public void SetSecondHand(bool value)
    {
        if (IsSecondHand == value) return;
        IsSecondHand = value;
        Owner.SetValueModifier(this, value ? -50 : 0);
        MarkDataChanged();
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        if (IsSecondHand) output.Add(new ItemInfoEntry(secondHand.Value));
        output.Add(new ItemInfoEntry(remainingUses[uses], uses, 5, charges.Value, Presentation.ItemHintStyle.Progress));
        if (refill && uses < 5)
        {
            int days = 3 - nights;
            var nextUse = days == 1 ? new ItemInfoEntry(tomorrow.Value) : rechargeHint.Get(recharge, days, "0");
            output.Add(nextUse.WithPresentation(Presentation.ItemHintStyle.Recovery));
        }
    }
    private I18n.TextRef secondHand;
    public long UnitValue => Owner.Definition.DefaultUnitValue * uses / 5;
    public DialogueText ActionName { get; } = new("Mechanic", "item_feature_neuro_active_perfume");
    public bool CanUse(Player player) => uses > 0 && Owner.Components.Possession == player.HeldItems &&
        player.Inventory?.Session?.CurrentVisit is {} visit && (!visit.TryGet<PerfumeInfluence>(out var influence) || influence.Strength < kind);
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        player.Inventory.Session.CurrentVisit.Set(new PerfumeInfluence(kind));
        uses--;
        MarkDataChanged();
        if (uses == 0 && !refill) Owner.Destroy();
        return true;
    }
    public void ProcessLateNight()
    {
        if (uses >= 5) return;
        if (++nights == 3) { nights = 0; uses++; }
        MarkDataChanged();
    }
    public string StateKey => "ps::component/perfume";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["uses"] = uses, ["nights"] = nights, ["secondHand"] = IsSecondHand };
    public void ReadData(JObject data, int version)
    {
        int remaining = data.Value<int>("uses"), days = data.Value<int>("nights");
        if (version != 1 || remaining is < 0 or > 5 || days is < 0 or > 2) throw new ArgumentException("Invalid perfume state.");
        uses = remaining; nights = days;
        SetSecondHand(data.Value<bool>("secondHand"));
    }
}
