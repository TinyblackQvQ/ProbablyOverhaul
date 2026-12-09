using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

public interface IItemCondition : IItemComponent
{
    bool Shabby { get; }
    void SetShabby(bool shabby);
}

/// <summary>Shabby subtracts 75 percent from the current value of the item.</summary>
internal sealed class ShabbyItemCondition : ItemComponent, IItemCondition, IItemUnitValue, Trading.IItemValueBasis, IItemStateComponent, IItemInfoProvider
{
    private readonly Func<long> value;
    private readonly Func<int> conditionModifier;
    public bool Shabby { get; private set; }
    internal ShabbyItemCondition(Func<long> value = null, Func<int> conditionModifier = null)
    { this.value = value; this.conditionModifier = conditionModifier; }
    public void SetShabby(bool shabby)
    {
        if (Shabby == shabby) return;
        Shabby = shabby;
        MarkDataChanged();
    }

    internal static void AttachTo(ItemBuilder b, Func<long> value = null, Func<int> conditionModifier = null)
    {
        var condition = new ShabbyItemCondition(value, conditionModifier);
        b.Add<IItemCondition>(condition);
        b.Add<IItemUnitValue>(condition);
        b.Add<Trading.IItemValueBasis>(condition);
    }

    internal static void AttachWrappingValue(ItemBuilder b, Func<int> conditionModifier = null)
    {
        Func<long> baseValue = b.TryGet<IItemUnitValue>(out var existing) ? () => existing.UnitValue : null;
        var condition = new ShabbyItemCondition(baseValue, conditionModifier);
        b.Add<IItemCondition>(condition);
        b.Set<IItemUnitValue>(condition);
        b.Set<Trading.IItemValueBasis>(condition);
    }
    public void ExplainValue(Action<Trading.TradePriceLine> record)
    {
        if (Shabby) Trading.TradeQuoteText.Percent(record, Trading.TradePriceReasons.Shabby, -75);
        Trading.TradeQuoteText.Percent(record, Trading.TradeQuoteText.Intrinsic, conditionModifier?.Invoke() ?? 0);
    }
    public long BaseValue => value?.Invoke() ?? Owner.Definition.DefaultUnitValue;
    public long UnitValue
    {
        get
        {
            long amount = BaseValue;
            int percent = Math.Max(0, 100 + (conditionModifier?.Invoke() ?? 0) - (Shabby ? 75 : 0));
            return checked((long)Math.Round(amount * (percent / 100m)));
        }
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) { }
    public string StateKey => "ps::component/shabby";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["shabby"] = Shabby };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["shabby"]?.Type != JTokenType.Boolean) throw new ArgumentException("Invalid item condition.");
        SetShabby((bool)data["shabby"]);
    }
}
