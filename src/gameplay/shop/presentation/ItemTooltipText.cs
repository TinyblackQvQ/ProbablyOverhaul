using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

internal static class ItemTooltipText
{
    internal static void RegisterHints(ItemWriter writer)
    {
        var zh = new System.Collections.Generic.Dictionary<string,string>();
        void Set(string item,string field,string label) => zh.Add(StockItem.Item(item).LocalId + ":" + field,label);
        Set("water_filter_adv","recovery","每晚恢复 50 点耐久度。");
        Set("neuroactive_perfume","charges","剩余使用次数：{0}/5");
        Set("self_refilling_neuroactive_perfume","recharge","再过 {0} 晚恢复一次使用次数。");
        Set("xray_scanner","silhouette","扫描到的物品");
        Set("vending_machine","draw","每晚耗电：{0} kJ");
        Set("vending_fountain","draw","每晚耗电：{0} kJ");
        writer.Texts.ForSource(writer.Source).Register("zh",zh);
    }
    internal static void Register(ItemWriter writer, Func<ResourceId, string, string, string, TextRef> bind)
    {
        var id = new ResourceId(writer.Source, "tooltip", "item");
        TextRef Label(string field, string fallback) => bind(id, field, "tooltip_" + field, fallback);
        var quality = new ResourceId(writer.Source, "label", "water_purity");
        var labelTitle = bind(quality,"label","mech_label_tooltip_prefix","Label");
        var scanTitle = bind(quality,"last_scan","mech_last_scan","Last scan");
        var text = writer.Texts.ForSource(writer.Source);
        var chemicalGrades = Array.ConvertAll(Chemistry.ShopChemicalProduct.Grades, key =>
            text.Bind(new ResourceId(writer.Source, "chemical_grade", key), "name", key.Replace('_',' ')));
        writer.ReplaceInfoBuilder<Chemistry.ShopChemicalProduct>(product =>
            new ItemInfo(new ItemInfoEntry(chemicalGrades[product.EffectiveGrade].Value,labelTitle.Value)));
        var grades = Array.ConvertAll(Chemistry.WaterQualityLabel.Grades, key =>
            text.Bind(new ResourceId(writer.Source, "water_grade", key), "name", key.Replace('_',' ')));
        writer.ReplaceInfoBuilder<Chemistry.WaterQualityLabel>(label =>
        {
            if (label.Owner.Get<Chemistry.ILiquidContainer>().Contents.Volume == 0) return default;
            var line = new ItemInfoEntry(grades[WaterTestStrip.Band(label.DisplayPurity)].Value,labelTitle.Value);
            return label.LastScan is int scan ? new ItemInfo(line,new ItemInfoEntry(
                label.FormatLastScan(grades[WaterTestStrip.Band(scan)].Value),scanTitle.Value)) : new ItemInfo(line);
        });
        writer.ReplaceInfoBuilder<Nutrition.IItemCalories>(food => food.Calories is int calories
            ? new ItemInfo(new ItemInfoEntry(calories + " kcal")) : default);
        var levels = Array.ConvertAll(new[] { "low", "mid", "high", "critical" }, grade =>
            bind(id, "contraband_" + grade, "mech_contraband_" + grade, grade));
        var licensed = Array.ConvertAll(new[] { "low", "mid", "high" }, grade =>
            writer.Texts.ForSource(writer.Source).Bind(id, "licensed_" + grade, "Licensed (" + grade + ")"));
        writer.ReplaceInfoBuilder<IContraband>(goods =>
        {
            int level = goods.Level;
            if (level <= 0 || level > levels.Length) return default;
            var labels = level <= licensed.Length && goods is IItemOwnedComponent held && held.Owner.HeldRestriction() == 0 ? licensed : levels;
            return new ItemInfo(new ItemInfoEntry(labels[level - 1].Value));
        });
        var durability = Label("durability", "Durability");
        var charge = Label("charge", "Charge");
        var purity = Label("water_purity", "Water purity");
        var condition = Label("condition", "Condition");
        var equipmentGrades = Array.ConvertAll(new[] { "poor", "fair", "good", "excellent", "new" },
            key => text.Bind(new ResourceId(writer.Source, "equipment_grade", key), "name", key));
        writer.ReplaceInfoBuilder<Manufacturing.IEquipmentGrade>(equipment =>
            new ItemInfo(new ItemInfoEntry(equipmentGrades[(int)equipment.Grade].Value, condition.Value)));
        var shabby = Label("shabby", "Shabby");
        writer.ReplaceInfoBuilder<WaterFilterContent.WaterFilter>(filter => filter.Regenerates
            ? new ItemInfo(filter.Durability.WithTitle(durability.Value),filter.RecoveryHint)
            : new ItemInfo(filter.Durability.WithTitle(durability.Value)));
        writer.ReplaceInfoBuilder<PortablePurifier>(tool => new ItemInfo(tool.Charge.WithTitle(charge.Value)));
        writer.ReplaceInfoBuilder<WaterTestStrip>(strip => strip.PurityBasisPoints.HasValue ? new ItemInfo(strip.Reading.WithTitle(purity.Value)) : default);
        writer.ReplaceInfoBuilder<ShabbyItemCondition>(state => state.Shabby ? new ItemInfo(new ItemInfoEntry(shabby.Value, condition.Value)) : default);
    }
}

internal struct QuantityTooltip
{
    private TextRef template;
    private long revision;
    private decimal value;
    private ItemInfoEntry row;

    internal ItemInfoEntry Get(TextRef label, decimal number, string format)
    {
        if (template != label || revision != label.Revision || value != number)
        {
            row = new ItemInfoEntry(label.Format(number.ToString(format, label.Culture)));
            template = label;
            revision = label.Revision;
            value = number;
        }
        return row;
    }
}
