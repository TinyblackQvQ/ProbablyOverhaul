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

public sealed class RefrigeratedGoods : ItemComponent, IRefrigeratedProduct, IEarlyItemProcessor, ILateNightProcessor,
    IItemStateComponent, IItemInfoProvider, Trading.ITradePriceSource
{
    public void DescribePrice(int percent, System.Action<Trading.TradePriceLine> record) =>
        record(new Trading.TradePriceLine(labels[(int)Condition], percent, true));
    private readonly ColdCondition chill, freeze;
    private readonly TextRef[] labels;
    private readonly Func<ColdCondition, int> priceBonus;
    private bool kept;
    public RefrigeratedGoods(ColdCondition chill, ColdCondition freeze, TextRef[] labels, Func<ColdCondition, int> priceBonus = null)
    {
        this.chill = chill;
        this.freeze = freeze;
        this.labels = labels ?? throw new ArgumentNullException(nameof(labels));
        this.priceBonus = priceBonus ?? RefrigeratedProductRule.DefaultPriceBonus;
    }

    internal static void ApplyRules(ItemWriter writer, PublishedDefinitions<RefrigeratedProductRule> rules)
    {
        if (rules == null || rules.Count == 0) return;
        var id = StockItem.Item("fridge");
        var texts = writer.Texts.ForSource(id.Source);
        var labels = new[] { null, texts.Bind(id, "chilled", "Chilled"), texts.Bind(id, "frozen", "Frozen"), texts.Bind(id, "iceCold", "Ice Cold") };
        var categories = writer.Categories;
        RefrigeratedProductRule Select(ItemDefinition definition)
        {
            RefrigeratedProductRule selected = null;
            int bestSpecificity = 0;
            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (!rule.TryMatch(definition, categories, out int specificity) || specificity < bestSpecificity) continue;
                selected = rule;
                bestSpecificity = specificity;
            }
            return selected;
        }
        writer.BindPublishedDefinitions(definition =>
        {
            var resolved = Select(definition);
            if (resolved == null) return;
            definition.Extend(b =>
            {
                if (b.TryGet<IRefrigeratedProduct>(out _)) return;
                var product = new RefrigeratedGoods(resolved.ChillCondition, resolved.FreezeCondition, labels, resolved.PriceBonusHandler.Value);
                b.Add<IRefrigeratedProduct>(product);
                if (!b.TryGet<IEarlyItemProcessor>(out _)) b.Add<IEarlyItemProcessor>(product);
                if (!b.TryGet<ILateNightProcessor>(out _)) b.Add<ILateNightProcessor>(product);
            });
        });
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
        int previous = priceBonus(Condition);
        int updated = priceBonus(next);
        Condition = next;
        if (updated == previous) MarkDataChanged();
        else Owner.SetValueModifier(this, updated);
    }
    public void ProcessEarly(ItemProcessTrigger trigger) { if (trigger == ItemProcessTrigger.Overnight) kept = false; }
    public void ProcessLateNight() { if (!kept) SetCondition(ColdCondition.Ambient); kept = false; }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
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
