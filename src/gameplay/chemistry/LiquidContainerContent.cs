using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

internal static class LiquidContainerContent
{
    internal const string ContentsHeading = "Contents", LabelHeading = "Label";

    internal static void Configure(RegistrationPlan plan, Func<ResourceId, string, string, string, I18n.TextRef> bind, ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource sprites)
    {
        ShopWaterSupply.Register(plan);
        plan.OnRegister(BuiltInFlows.Categories, categories => categories.RegisterCategory("water"));
        plan.OnRegister(BuiltInFlows.Categories, categories =>
        {
            categories.RegisterCategory("water_purification_supply");
            categories.RegisterCategory("water_purification_tablet").ShowInTooltip = false;
            categories.RegisterCategory("farming_supplies");
        });
        plan.OnRegister(BuiltInFlows.Items, w => Register(w, bind, sprites));
        plan.OnRegister(BuiltInFlows.Items, DissolvingTablet.Register);
    }

    private static void Register(ItemWriter writer, Func<ResourceId, string, string, string, I18n.TextRef> bind, ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource sprites)
    {
        sprites ??= writer.Assets.HasHost ? writer.Assets : null;
        var titleId = new ResourceId(writer.Source, "tooltip", "liquid");
        var texts = writer.Texts.ForSource(writer.Source);
        var contents = bind?.Invoke(titleId, "contents", "contents", ContentsHeading) ?? texts.Bind(titleId, "contents", ContentsHeading);
        var labelTitle = bind?.Invoke(titleId, "label", "tooltip_liquid_label", LabelHeading) ?? texts.Bind(titleId, "label", LabelHeading);
        writer.ReplaceInfoBuilder<LiquidContainer>(liquid => liquid.BuildDetails(contents, labelTitle));
        var household = writer.Categories.Get(new ResourceId(writer.Source, "category", "household_good"));
        var water = writer.Categories.Get(new ResourceId(writer.Source, "category", "water"));
        var chemistry = writer.Chemistry;
        var sampler = new LiquidDropper();
        var writerWater = writer.Chemicals.Get(new ResourceId("ps", "chemical", "water"));
        ExpandableWaterTank.Register(writer, contents, labelTitle);
        Bottle("bottled_water", "Water Bottle", "normal", 750, 5, 1, 4);
        Bottle("small_bottled_water", "Small Water Bottle", "small", 450, 4, 1, 3);
        Bottle("mini_bottle", "Mini Bottle", "mini", 250, 3, 1, 2);
        Bottle("large_bottled_water", "Large Water Bottle", "large", 2000, 9, 2, 4);
        Bottle("water_jug", "Water Jug", "xl", 6000, 15, 4, 4, atlas: "Items/water_container4");
        Bottle("25ml_cylinder", "25 mL Graduated Cylinder", "25ml", 25, 7, 1, 2);
        Bottle("50ml_cylinder", "50 mL Graduated Cylinder", "50ml", 50, 10, 1, 2);
        Bottle("100ml_cylinder", "100 mL Graduated Cylinder", "100ml", 100, 15, 1, 2);
        Bottle("1ml_dropper", "1 mL Dropper", "1ml", 1, 120, 1, 2, dropper: true);
        Bottle("5ml_dropper", "5 mL Dropper", "5ml", 5, 10, 1, 2, dropper: true);
        Bottle("water_pitcher", "Water Filter Pitcher", "pitcher", 3000, 25, 3, 4, filterSocket: true, atlas: "Items/water_container4");

        Bottle("med_bottle_red", "Red Medicine Bottle", "med_bottle_red", 250, 3, 1, 2, atlas: "Items/items_medical");
        Bottle("med_bottle_blue", "Blue Medicine Bottle", "med_bottle_blue", 250, 3, 1, 2, atlas: "Items/items_medical");
        Bottle("med_bottle_violet", "Violet Medicine Bottle", "med_bottle_violet", 250, 3, 1, 2, atlas: "Items/items_medical");
        Bottle("med_bottle_orange", "Orange Medicine Bottle", "med_bottle_orange", 250, 3, 1, 2, atlas: "Items/items_medical");
        Bottle("med_bottle_small_pink", "Small Pink Medicine Bottle", "med_bottle_small_pink", 150, 3, 1, 1, atlas: "Items/items_medical");

        void Bottle(string id, string name, string sprite, int millilitres, int price, int width, int height,
            bool dropper = false, bool filterSocket = false, string atlas = "Items/water_container3")
        {
            bool plasticBottle = id is "small_bottled_water" or "bottled_water" or "mini_bottle" or "large_bottled_water" or "water_jug";
            var shape = ShapeGrid.Rectangle(width, height);
            var art = new ShopSpriteReference(atlas, sprite);
            var capacity = new LiquidCapacity(checked(millilitres * 1000));
            var layers = sprites != null && atlas != "Items/items_medical" ? BottleLayers.Create(sprites, atlas, sprite, dropper) : null;
            var definition = new ItemDefinition(new ResourceId(writer.Source, "item", id), builder =>
            {
                builder.Add<ShopSpriteReference>(art);
                builder.Add<IItemShape>(new ItemShape(shape));
                builder.Add<ILiquidCapacity>(capacity);
                new LiquidContainer(chemistry, maximumVolume: capacity.Microlitres, contentsTitle: contents, labelTitle: labelTitle).Register(builder);
                LiquidPourTarget.Register(builder);
                var label = new WaterQualityLabel(writerWater);
                builder.Add<IWaterQualityLabel>(label);
                builder.Add<IWaterScanRecord>(label);
                var trade = new BottledLiquidTrade(household, water);
                builder.Add<IItemUnitValue>(trade);
                builder.Add<Trading.IItemValueBasis>(trade);
                if (layers != null)
                {
                    builder.Add<ProbablyOverhaul.Unity.Visuals.IRenderAssets>(layers);
                    builder.Add<BottleAppearance>(new BottleAppearance(capacity.Microlitres));
                }
                if (plasticBottle) builder.Add<IItemHandlingSound>(new PlasticBottleSound());
                if (dropper) builder.Add<LiquidDropper>(sampler);
                if (filterSocket)
                {
                    builder.Add<PourSound>(new PourSound(new ResourceId("ps", "sound", "use_water_filter")));
                    var socket = new WaterFilterSocket(builder.Factory);
                    builder.Add<IWaterFilterSocket>(socket);
                    builder.Add<IItemSocket>(socket);
                    builder.Add<IItemContents>(socket);
                    builder.Add<IItemStorageAccess>(socket);
                    builder.Add<IItemInventoryPanel>(socket);
                }
            }) { DefaultUnitValue = price, DefaultName = name };
            definition.AddCategory(household);
            writer.Register(definition);
            if (filterSocket) writer.SetWindowBuilder(definition.Id, item =>
            {
                var window = ItemInventoryWindow.FromItem(item);
                window.OpenBesideItem = true;
                return window;
            });
        }
    }
}

/// <summary>The declared grade belongs to the bottle and travels with it when ownership changes.</summary>
public interface IWaterQualityLabel : IItemComponent
{
    int DisplayPurity { get; }
    bool Exposed { get; }
    bool StripTested { get; set; }
    void SetLabel(int purity, bool exposed);
}

/// <summary>Optional persistent reading on a sample. The sample owner invalidates it when the contents change.</summary>
public interface IWaterScanRecord : IItemComponent
{
    int? LastScan { get; }
    void RecordScan(int? purity);
}

internal sealed class WaterQualityLabel : ItemComponent, IWaterQualityLabel, IWaterScanRecord, IEditableItemLabel, IItemStateComponent, IItemInfoProvider
{
    private static readonly ResourceId WaterId = ResourceId.Parse("ps::chemical/water");
    internal static bool MatchesPurity(IItemLiquid sample, int declared) =>
        sample.Volume > 0 && sample.Catalog.TryGet(WaterId, out var water) &&
        sample.GetAmount(water) * 10000L / sample.Volume == declared;

    internal static bool TryGetDisplayPurity(IGameItem item, out int purity)
    {
        purity = 0;
        if (!item.TryGet<ILiquidContainer>(out var bottle) || bottle.Contents.Volume <= 0) return false;
        if (item.TryGet<IWaterQualityLabel>(out var label)) purity = label.DisplayPurity;
        else if (bottle.Contents.Catalog.TryGet(WaterId, out var water))
            purity = (int)(bottle.Contents.GetAmount(water) * 10000L / bottle.Contents.Volume);
        else return false;
        return true;
    }

    private readonly Chemical water;
    internal static readonly string[] Grades = { "pure_water", "high_quality_water", "basewater", "ghostwater", "rustwater", "gutterflow" };
    private static readonly int[] DeclaredValues = { 9990, 9900, 9800, 9600, 9000, 3500 };
    internal static readonly int[] PriceModifiers = { 100, 50, 0, -33, -75, -90 };
    internal static readonly IReadOnlyList<ItemLabelChoice> Options = Array.AsReadOnly(Array.ConvertAll(Grades,
        id => new ItemLabelChoice(id,new Dialogue.DialogueText("Mechanic","mech_condition_"+id),PriceModifiers[Array.IndexOf(Grades,id)])));
    public ResourceId LabelId => new("ps","label","water_purity");
    public Dialogue.DialogueText Title { get; } = new("Mechanic","item_feature_category_water_purity");
    public IReadOnlyList<ItemLabelChoice> Choices => Options;
    public string SelectedId => Grades[WaterTestStrip.Band(DisplayPurity)];
    public bool TrySelect(string id)
    {
        int index = Array.IndexOf(Grades,id);
        if (index < 0) return false;
        SetLabel(DeclaredValues[index],false); return true;
    }
    public int? LastScan { get; private set; }
    private string scanGrade, scanText;
    internal string FormatLastScan(string localizedGrade)
    {
        if (!ReferenceEquals(scanGrade, localizedGrade) || scanText == null)
        {
            scanGrade = localizedGrade;
            scanText = (LastScan.Value / 100m).ToString("F2") + "% " + localizedGrade;
        }
        return scanText;
    }
    public void RecordScan(int? purity)
    {
        if (LastScan == purity) return;
        if (purity is < 0 or > 10000) throw new ArgumentOutOfRangeException(nameof(purity));
        LastScan = purity; scanText = null; MarkDataChanged();
    }
    private bool tested;
    public bool StripTested { get => tested; set { if (tested != value) { tested = value; MarkDataChanged(); } } }
    private void OnContentsChanged(ILiquidContainer _)
    {
        StripTested = false;
        RecordScan(null);
    }
    private ILiquidContainer sample;
    protected override void OnCreated()
    {
        sample = Owner.Get<ILiquidContainer>();
        sample.Changed += OnContentsChanged;
    }
    protected override void OnDestroyed()
    {
        if (sample != null) sample.Changed -= OnContentsChanged;
    }
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter output) { }
    private int declared = 9850;
    public bool Exposed { get; private set; }
    internal WaterQualityLabel(Chemical water) { this.water = water; }
    public int DisplayPurity
    {
        get
        {
            if (!Exposed) return declared;
            var sample = Owner.Get<ILiquidContainer>().Contents;
            return sample.Volume == 0 ? declared : (int)(sample.GetAmount(water) * 10000L / sample.Volume);
        }
    }
    public void SetLabel(int purity, bool exposed)
    {
        if (purity is < 0 or > 10000) throw new ArgumentOutOfRangeException(nameof(purity));
        declared = purity;
        Exposed = exposed;
        if (!exposed) tested = false;
        MarkDataChanged();
    }
    public string StateKey => "ps::component/water_quality_label";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["declared"] = declared, ["exposed"] = Exposed, ["stripTested"] = tested, ["lastScan"] = LastScan };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["declared"]?.Type != JTokenType.Integer) throw new ArgumentException("Invalid water label.");
        SetLabel((int)data["declared"], data.Value<bool>("exposed"));
        StripTested = data.Value<bool>("stripTested");
        RecordScan(data.Value<int?>("lastScan"));
    }
}

internal sealed class BottledLiquidTrade : ItemComponent, IItemUnitValue, Trading.IItemValueBasis
{
    private readonly ItemCategoryDefinition household, water;
    private ILiquidContainer liquid;
    private bool filled;
    internal BottledLiquidTrade(ItemCategoryDefinition household, ItemCategoryDefinition water)
    { this.household = household; this.water = water; }

    // REV13 adds the empty container value to 40 per litre, rounded to the nearest currency unit.
    private long LiquidValue => ((liquid ?? Owner.Get<ILiquidContainer>()).Contents.Volume + 12_500) / 25_000;
    public long UnitValue => !filled ? BaseValue : checked(Owner.Definition.DefaultUnitValue + (long)decimal.Round(
        LiquidValue * (100m + WaterQualityLabel.PriceModifiers[WaterTestStrip.Band(Owner.Get<IWaterQualityLabel>().DisplayPurity)]) / 100m));
    public long BaseValue => checked(Owner.Definition.DefaultUnitValue + LiquidValue);
    public void ExplainValue(Action<Trading.TradePriceLine> record)
    {
        if (!filled) return;
        int grade = WaterTestStrip.Band(Owner.Get<IWaterQualityLabel>().DisplayPurity);
        var choice = WaterQualityLabel.Options[grade];
        // The modifier applies to the water, excluding the bottle.
        Trading.TradeQuoteText.Percent(record, choice.Caption, WaterQualityLabel.PriceModifiers[grade]);
    }

    protected override void OnCreated()
    {
        liquid = Owner.Get<ILiquidContainer>();
        filled = liquid.Contents.Volume > 0;
        liquid.Changed += OnLiquidChanged;
    }
    private void OnLiquidChanged(ILiquidContainer container)
    {
        bool nowFilled = container.Contents.Volume > 0;
        if (filled == nowFilled) return;
        filled = nowFilled;
        Owner.Categories.Set(household, !filled);
        Owner.Categories.Set(water, filled);
    }
    protected override void OnDestroyed()
    {
        if (liquid != null) liquid.Changed -= OnLiquidChanged;
    }
}
