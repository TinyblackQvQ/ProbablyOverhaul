using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Nutrition;

public enum ColdCondition { Ambient, Chilled, Frozen, IceCold }
public enum RefrigeratorZone { Chill, Freeze }

/// <summary>Receiving product decides which condition the zone grants. Ordinary liquid containers need no sale effect.</summary>
public interface IRefrigeratedProduct : IItemComponent
{
    ColdCondition Condition { get; }
    /// <summary>Apply a powered cycle and return the condition granted by this zone.</summary>
    ColdCondition KeepCold(RefrigeratorZone zone);
}

internal sealed class RefrigeratedGoods : ItemComponent, IRefrigeratedProduct, IEarlyItemProcessor, ILateNightProcessor,
    IItemStateComponent, IItemInfoProvider, Trading.ITradePriceSource
{
    public void DescribePrice(int percent, System.Action<Trading.TradePriceLine> record) =>
        record(new Trading.TradePriceLine(labels[(int)Condition], percent, true));
    private readonly ColdCondition chill, freeze;
    private readonly TextRef[] labels;
    private bool kept;
    private RefrigeratedGoods(ColdCondition chill, ColdCondition freeze, TextRef[] labels)
    { this.chill = chill; this.freeze = freeze; this.labels = labels; }
    internal static void Register(ItemWriter writer)
    {
        var id = StockItem.Item("fridge");
        var texts = writer.Texts.ForSource(id.Source);
        var labels = new[] { null, texts.Bind(id, "chilled", "Chilled"), texts.Bind(id, "frozen", "Frozen"), texts.Bind(id, "iceCold", "Ice Cold") };
        var beverage = writer.Categories.Get(StockItem.Category("brevage"));
        var ration = writer.Categories.Get(StockItem.Category("water_ration"));
        foreach (var definition in ((ItemDefinitions)writer.Items).Definitions)
        {
            if (definition.Id.Source != ResourceId.VanillaSource) continue;
            ColdCondition chill = ColdCondition.Chilled, freeze = ColdCondition.Chilled;
            switch (definition.Id.Id)
            {
                case "beis_icecream": chill = ColdCondition.Ambient; freeze = ColdCondition.Frozen; break;
                case "nudka": freeze = ColdCondition.IceCold; break;
                case "bottled_water_premium": break;
                default: if (!definition.HasCategory(beverage) && !definition.HasCategory(ration)) continue; break;
            }
            definition.Extend(b =>
            {
                var product = new RefrigeratedGoods(chill, freeze, labels);
                b.Add<IRefrigeratedProduct>(product);
                b.Add<IEarlyItemProcessor>(product);
                b.Add<ILateNightProcessor>(product);
            });
        }
    }
    public ColdCondition Condition { get; private set; }
    public ColdCondition KeepCold(RefrigeratorZone zone)
    {
        var granted = zone == RefrigeratorZone.Freeze ? freeze : chill;
        if (granted != ColdCondition.Ambient) Maintain(granted);
        return granted;
    }
    private void Maintain(ColdCondition granted)
    {
        kept = true;
        SetCondition(granted);
    }
    private void SetCondition(ColdCondition next)
    {
        if (Condition == next) return;
        int Bonus(ColdCondition state) => state switch { ColdCondition.Ambient => 0, ColdCondition.Chilled => 20, _ => 25 };
        int previous = Bonus(Condition);
        Condition = next;
        if (Bonus(next) == previous) MarkDataChanged();
        else Owner.SetValueModifier(this, Bonus(next));
    }
    public void ProcessEarly(ItemProcessTrigger trigger) { if (trigger == ItemProcessTrigger.Overnight) kept = false; }
    public void ProcessLateNight() { if (!kept) SetCondition(ColdCondition.Ambient); kept = false; }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        if (Condition != ColdCondition.Ambient) output.Add(new ItemInfoEntry(labels[(int)Condition].Value));
    }
    public string StateKey => "ps::component/cold_condition";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["condition"] = (int)Condition, ["kept"] = kept };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["condition"]?.Type != JTokenType.Integer || data["kept"]?.Type != JTokenType.Boolean)
            throw new ArgumentException("Invalid cold condition.");
        var next = (ColdCondition)(int)data["condition"];
        if (next != ColdCondition.Ambient && next != chill && next != freeze) throw new ArgumentException("Unsupported cold condition.");
        kept = (bool)data["kept"];
        SetCondition(next);
    }
}
