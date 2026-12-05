using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

internal static class ItemTooltipText
{
    internal static void Configure(RegistrationPlan plan, Func<ResourceId, string, string, string, I18n.TextRef> openingText)
    {
        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            foreach (var definition in ((Items.ItemDefinitions)writer.Items).Definitions)
                if (definition.Id.Source == ResourceId.VanillaSource) StockItem.BindText(definition, writer.Texts.ForSource(definition.Id.Source));
            ItemTooltipText.Register(writer, openingText ?? ((id, field, _, literal) =>
                writer.Texts.ForSource(id.Source).Bind(id, field, literal)));
        });
    }

    internal static void Register(ItemWriter writer, Func<ResourceId, string, string, string, TextRef> bind)
    {
        _ = new Machines.ModuleTooltip(writer);
        var id = new ResourceId(writer.Source, "tooltip", "item");
        TextRef Label(string field, string fallback) => bind(id, field, "tooltip_" + field, fallback);
        var quality = new ResourceId(writer.Source, "label", "water_purity");
        var labelTitle = bind(quality,"label","mech_label_tooltip_prefix","Label");
        var scanTitle = bind(quality,"last_scan","mech_last_scan","Last scan");
        var text = writer.Texts.ForSource(writer.Source);
        var chemicalGrades = Array.ConvertAll(Chemistry.ShopChemicalProduct.Grades, key =>
            text.Bind(new ResourceId(writer.Source, "chemical_grade", key), "name", key.Replace('_',' ')));
        writer.ReplaceInfoBuilder<Chemistry.ShopChemicalProduct>(product =>
            new ItemInfo(new ItemInfoEntry(chemicalGrades[product.EffectiveGrade].Value,labelTitle.Value, Presentation.ItemHintStyle.Label)));
        var grades = Array.ConvertAll(Chemistry.WaterQualityLabel.Grades, key =>
            text.Bind(new ResourceId(writer.Source, "water_grade", key), "name", key.Replace('_',' ')));
        writer.ReplaceInfoBuilder<Chemistry.WaterQualityLabel>(label =>
        {
            if (label.Owner.Get<Chemistry.ILiquidContainer>().Contents.Volume == 0) return default;
            var line = new ItemInfoEntry(grades[WaterTestStrip.Band(label.DisplayPurity)].Value,labelTitle.Value, Presentation.ItemHintStyle.Label);
            return label.LastScan is int scan ? new ItemInfo(line,new ItemInfoEntry(
                label.FormatLastScan(grades[WaterTestStrip.Band(scan)].Value),scanTitle.Value)) : new ItemInfo(line);
        });
        var caloriesLabel = text.Bind(id, "calories", "{0} kcal");
        var meatLabel = text.Bind(id, "meat_calories", "{0} kcal (meat)");
        var calorieRow = new QuantityTooltip();
        writer.ReplaceInfoBuilder<Nutrition.IItemCalories>((ctx, food) =>
        {
            if (food.Calories is not int calories) return default;
            var template = ctx.Item.TryGet<Agriculture.IAnimalFood>(out var nutrition) && nutrition.Meat ? meatLabel : caloriesLabel;
            var row = calorieRow.Get(template, calories, "0");
            return new ItemInfo(row.WithPresentation(Presentation.ItemHintStyle.Nutrition));
        });
        var levels = Array.ConvertAll(new[] { "low", "mid", "high", "critical" }, grade =>
            bind(id, "contraband_" + grade, "mech_contraband_" + grade, grade));
        var stolen = text.Bind(id, "stolen", "Stolen (heat {0})");
        writer.ReplaceInfoBuilder<IStolenGoods>(goods => goods.IsStolen
            ? new ItemInfo(new ItemInfoEntry(stolen.Format(goods.Heat), null, Presentation.ItemHintStyle.Stolen)) : default);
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
        var equipmentGrades = Array.ConvertAll(new[] { "poor", "fair", "good", "excellent", "new" },
            key => text.Bind(new ResourceId(writer.Source, "equipment_grade", key), "name", key));
        writer.ReplaceInfoBuilder<Manufacturing.IEquipmentGrade>(equipment =>
            new ItemInfo(new ItemInfoEntry(equipmentGrades[(int)equipment.Grade].Value, labelTitle.Value, Presentation.ItemHintStyle.Label)));
        var shabby = Label("shabby", "Shabby");
        writer.ReplaceInfoBuilder<WaterFilterContent.WaterFilter>(filter => filter.Regenerates
            ? new ItemInfo(filter.Durability.WithTitle(durability.Value),filter.RecoveryHint)
            : new ItemInfo(filter.Durability.WithTitle(durability.Value)));
        writer.ReplaceInfoBuilder<PortablePurifier>(tool => new ItemInfo(tool.Charge.WithTitle(charge.Value)));
        writer.ReplaceInfoBuilder<WaterTestStrip>(strip => strip.PurityBasisPoints.HasValue ? new ItemInfo(strip.Reading.WithTitle(purity.Value)) : default);
        writer.ReplaceInfoBuilder<ShabbyItemCondition>(state => state.Shabby ? new ItemInfo(new ItemInfoEntry(shabby.Value, labelTitle.Value, Presentation.ItemHintStyle.Label)) : default);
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
            row = new ItemInfoEntry(format == "0" ? label.Format(decimal.ToInt64(number)) : label.Format(number.ToString(format, label.Culture)));
            template = label;
            revision = label.Revision;
            value = number;
        }
        return row;
    }
}
