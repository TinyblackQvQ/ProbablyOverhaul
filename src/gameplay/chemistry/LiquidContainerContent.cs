using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

public class WaterBottleOptions
{
    public ResourceId Id { get; }
    public string Name { get; set; } = "";
    public int UnitValue { get; set; }
    public ShapeGrid BodyShape { get; set; }
    public int Millilitres { get; set; }
    /// <summary>Optional exact capacity in microlitres overriding <see cref="Millilitres"/> for sub-millilitre containers.</summary>
    public int? CapacityMicrolitres { get; set; }
    /// <summary>Optional per-instance factory supplying a dynamic <see cref="ILiquidCapacity"/> component (e.g., <see cref="ToggleableLiquidCapacity"/>).</summary>
    public Func<ILiquidCapacity> CreateCapacity { get; set; }
    public string Atlas { get; set; } = "Items/water_container3";
    public string Sprite { get; set; }
    public string SpriteSource { get; set; } = ResourceId.VanillaSource;
    public bool UseLiquidLayers { get; set; } = true;
    public bool PlasticHandlingSound { get; set; }
    public bool Dropper { get; set; }
    public bool FilterSocket { get; set; }
    public ResourceId PourSoundClip { get; set; } = new("ps", "sound", "use_water_filter");
    public IReadOnlyList<WaterQualityGrade> QualityGrades { get; set; }
    public int DefaultDeclaredPurity { get; set; } = 9850;
    public int LiquidMicrolitresPerUnitValue { get; set; } = 25_000;
    public Action<ItemBuilder> ExtraAssemble { get; set; }

    public WaterBottleOptions(ResourceId id, ShapeGrid bodyShape, int millilitres, string atlas, string sprite)
    {
        if (millilitres <= 0) throw new ArgumentOutOfRangeException(nameof(millilitres));
        Id = id;
        BodyShape = bodyShape ?? throw new ArgumentNullException(nameof(bodyShape));
        Millilitres = millilitres;
        Atlas = atlas ?? throw new ArgumentNullException(nameof(atlas));
        Sprite = sprite ?? throw new ArgumentNullException(nameof(sprite));
    }
}

/// <summary>Standard liquid bottle definition exposing editable pour and transfer hooks.</summary>
public sealed class LiquidBottleDefinition : ItemDefinition, IDeclaresSharedComponents
{
    private readonly bool openWindowBesideItem;
    public int CapacityMicrolitres { get; }
    public HandlerSlot<Func<IGameItem, IGameItem, int, int>> TransferAmountHandler { get; }
    public HandlerSlot<Func<LiquidFilterTransferContext, Action>> FilterIncomingHandler { get; }
    public HandlerSlot<Action<LiquidPourCommitContext>> AfterPourHandler { get; }

    public LiquidBottleDefinition(ResourceId id, ShapeGrid bodyShape, int capacityMicrolitres,
        Action<ItemBuilder> assemble, bool openWindowBesideItem = false)
        : base(id, bodyShape, assemble)
    {
        if (capacityMicrolitres <= 0) throw new ArgumentOutOfRangeException(nameof(capacityMicrolitres));
        CapacityMicrolitres = capacityMicrolitres;
        this.openWindowBesideItem = openWindowBesideItem;
        TransferAmountHandler = CreateHandler<Func<IGameItem, IGameItem, int, int>>(
            "transfer/amount", LiquidTransfer.DefaultTransferAmount);
        FilterIncomingHandler = CreateHandler<Func<LiquidFilterTransferContext, Action>>(
            "transfer/filter_incoming", static ctx => LiquidTransfer.DefaultFilterIncoming(ctx.Target, ctx.Portion));
        AfterPourHandler = CreateHandler<Action<LiquidPourCommitContext>>(
            "transfer/after_pour", static _ => { });
    }

    public void DeclareComponents(SharedItemComponents components)
    {
        if (!openWindowBesideItem) return;
        components.Add<IItemWindow>(new ItemWindows.Binding(item =>
        {
            var window = ItemInventoryWindow.FromItem(item);
            window.OpenBesideItem = true;
            return window;
        }));
    }
}

public static class LiquidContainerContent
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

    public static LiquidBottleDefinition DefineBottle(ItemWriter writer, WaterBottleOptions options,
        ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource sprites = null,
        ItemCategoryDefinition emptyCategory = null, ItemCategoryDefinition filledCategory = null,
        I18n.TextRef contentsTitle = null, I18n.TextRef labelTitle = null)
    {
        if (writer == null) throw new ArgumentNullException(nameof(writer));
        if (options == null) throw new ArgumentNullException(nameof(options));
        sprites ??= writer.Assets.HasHost ? writer.Assets : null;
        var titleId = new ResourceId(ResourceId.VanillaSource, "tooltip", "liquid");
        var texts = writer.Texts.ForSource(ResourceId.VanillaSource);
        contentsTitle ??= texts.Bind(titleId, "contents", ContentsHeading);
        labelTitle ??= texts.Bind(titleId, "label", LabelHeading);
        emptyCategory ??= writer.Categories.Get(new ResourceId(ResourceId.VanillaSource, "category", "household_good"));
        filledCategory ??= writer.Categories.Get(new ResourceId(ResourceId.VanillaSource, "category", "water"));
        var water = writer.Chemicals.Get(new ResourceId(ResourceId.VanillaSource, "chemical", "water"));
        var chemistry = writer.Chemistry;
        var sampler = new LiquidDropper();
        var art = new ShopSpriteReference(options.Atlas, options.Sprite);
        int capacityMicrolitres = options.CapacityMicrolitres is { } exact
            ? (exact > 0 ? exact : throw new ArgumentOutOfRangeException(nameof(options), "CapacityMicrolitres must be positive."))
            : checked(options.Millilitres * 1000);
        var sharedCapacity = options.CreateCapacity == null ? new LiquidCapacity(capacityMicrolitres) : null;
        var layers = sprites != null && options.UseLiquidLayers
            ? BottleLayers.Create(sprites, options.Atlas, options.Sprite, options.Dropper, options.SpriteSource)
            : null;
        var definition = new LiquidBottleDefinition(options.Id, options.BodyShape, capacityMicrolitres, builder =>
        {
            var capacity = options.CreateCapacity != null ? options.CreateCapacity() : sharedCapacity;
            builder.Add<ShopSpriteReference>(art);
            builder.Add<ILiquidCapacity>(capacity);
            int maxVolume = capacity is IToggleableLiquidCapacity toggleCap ? Math.Max(capacityMicrolitres, toggleCap.MaximumMicrolitres) : capacityMicrolitres;
            new LiquidContainer(chemistry, maximumVolume: maxVolume, contentsTitle: contentsTitle, labelTitle: labelTitle).Register(builder);
            LiquidPourTarget.Register(builder);
            var label = new WaterQualityLabel(water, options.QualityGrades, options.DefaultDeclaredPurity);
            builder.Add<IWaterQualityLabel>(label);
            builder.Add<IWaterScanRecord>(label);
            var trade = new BottledLiquidTrade(emptyCategory, filledCategory, options.LiquidMicrolitresPerUnitValue);
            builder.Add<IBottledLiquidValuation>(trade);
            builder.Add<IItemUnitValue>(trade);
            builder.Add<Trading.IItemValueBasis>(trade);
            if (!builder.TryGet<Gameplay.IItemCondition>(out _))
                builder.Add<Gameplay.IItemCondition>(new Gameplay.ShabbyItemCondition());
            if (layers != null)
            {
                builder.Add<ProbablyOverhaul.Unity.Visuals.IRenderAssets>(layers);
                builder.Add<BottleAppearance>(new BottleAppearance(capacityMicrolitres));
            }
            if (options.PlasticHandlingSound) builder.Add<IItemHandlingSound>(new PlasticBottleSound());
            if (options.Dropper) builder.Add<LiquidDropper>(sampler);
            if (options.FilterSocket)
            {
                builder.Add<PourSound>(new PourSound(options.PourSoundClip));
                var socket = new WaterFilterSocket(builder.Factory);
                builder.Add<IWaterFilterSocket>(socket);
                builder.Add<IItemSocket>(socket);
                builder.Add<IItemContents>(socket);
                builder.Add<IItemStorageAccess>(socket);
                builder.Add<IItemInventoryPanel>(socket);
            }
            options.ExtraAssemble?.Invoke(builder);
        }, options.FilterSocket)
        { DefaultUnitValue = options.UnitValue, DefaultName = options.Name };
        definition.AddCategory(emptyCategory);
        return definition;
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
        Bottle("med_bottle_sulfur", "Bottle of Sulfur", "sulfur", 250, 3, 1, 2, atlas: "Items/items_medical");
        Bottle("med_bottle_catalytic_culture", "Bottle of Catalytic Culture", "catalytic_culture", 250, 3, 1, 2, atlas: "Items/items_medical");
        Bottle("med_bottle_saltpeter", "Bottle of Saltpeter", "saltpeter", 150, 1, 1, 1, atlas: "Items/items_medical");

        void Bottle(string id, string name, string sprite, int millilitres, int price, int width, int height,
            bool dropper = false, bool filterSocket = false, string atlas = "Items/water_container3")
        {
            var options = new WaterBottleOptions(new ResourceId(writer.Source, "item", id),
                ShapeGrid.Rectangle(width, height), millilitres, atlas, sprite)
            {
                Name = name,
                UnitValue = price,
                UseLiquidLayers = atlas != "Items/items_medical",
                PlasticHandlingSound = id is "small_bottled_water" or "bottled_water" or "mini_bottle" or "large_bottled_water" or "water_jug" or "med_bottle_sulfur" or "med_bottle_catalytic_culture" or "med_bottle_saltpeter",
                Dropper = dropper,
                FilterSocket = filterSocket
            };
            var definition = DefineBottle(writer, options, sprites, household, water, contents, labelTitle);
            writer.Register(definition);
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

public sealed class WaterQualityGrade
{
    public string Id { get; }
    public int MinimumPurityBasisPoints { get; }
    public int DeclaredPurityBasisPoints { get; }
    public int PriceModifierPercent { get; }
    public ItemLabelChoice Choice { get; }

    public WaterQualityGrade(string id, int minimumPurityBasisPoints, int declaredPurityBasisPoints,
        int priceModifierPercent, Dialogue.DialogueText caption = null)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("Grade id is required.", nameof(id));
        if ((uint)minimumPurityBasisPoints > 10000) throw new ArgumentOutOfRangeException(nameof(minimumPurityBasisPoints));
        if ((uint)declaredPurityBasisPoints > 10000) throw new ArgumentOutOfRangeException(nameof(declaredPurityBasisPoints));
        Id = id;
        MinimumPurityBasisPoints = minimumPurityBasisPoints;
        DeclaredPurityBasisPoints = declaredPurityBasisPoints;
        PriceModifierPercent = priceModifierPercent;
        Choice = new ItemLabelChoice(id, caption ?? new Dialogue.DialogueText("Mechanic", "mech_condition_" + id), priceModifierPercent);
    }
}

public sealed class WaterQualityLabel : ItemComponent, IGradedWaterQualityLabel, IWaterScanRecord, IEditableItemLabel, IItemStateComponent, IItemInfoProvider
{
    private static readonly ResourceId WaterId = ResourceId.Parse("ps::chemical/water");
    public static bool MatchesPurity(IItemLiquid sample, int declared) =>
        sample.Volume > 0 && sample.Catalog.TryGet(WaterId, out var water) &&
        sample.GetAmount(water) * 10000L / sample.Volume == declared;

    public static bool TryGetDisplayPurity(IGameItem item, out int purity)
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
    public int DefaultDeclaredPurity { get; }
    public IReadOnlyList<WaterQualityGrade> GradeTable { get; }
    public static readonly string[] Grades = { "pure_water", "high_quality_water", "basewater", "ghostwater", "rustwater", "gutterflow" };
    private static readonly int[] MinimumValues = { 9990, 9900, 9800, 9600, 9000, 0 };
    private static readonly int[] DeclaredValues = { 9990, 9900, 9800, 9600, 9000, 3500 };
    public static readonly int[] PriceModifiers = { 100, 50, 0, -33, -75, -90 };
    public static readonly IReadOnlyList<WaterQualityGrade> DefaultGrades = Array.AsReadOnly(Array.ConvertAll(
        Grades, id =>
        {
            int index = Array.IndexOf(Grades, id);
            return new WaterQualityGrade(id, MinimumValues[index], DeclaredValues[index], PriceModifiers[index]);
        }));
    public static readonly IReadOnlyList<ItemLabelChoice> Options = Array.AsReadOnly(Array.ConvertAll(Grades,
        id => new ItemLabelChoice(id, new Dialogue.DialogueText("Mechanic", "mech_condition_" + id), PriceModifiers[Array.IndexOf(Grades, id)])));
    public ResourceId LabelId => new("ps", "label", "water_purity");
    public Dialogue.DialogueText Title { get; } = new("Mechanic", "item_feature_category_water_purity");
    public IReadOnlyList<ItemLabelChoice> Choices { get; }
    public WaterQualityGrade ResolveGrade(int purity)
    {
        for (int i = 0; i < GradeTable.Count; i++)
            if (purity >= GradeTable[i].MinimumPurityBasisPoints)
                return GradeTable[i];
        return GradeTable[GradeTable.Count - 1];
    }
    public string SelectedId => ResolveGrade(DisplayPurity).Id;
    public bool TrySelect(string id)
    {
        for (int i = 0; i < GradeTable.Count; i++)
        {
            if (GradeTable[i].Id != id) continue;
            SetLabel(GradeTable[i].DeclaredPurityBasisPoints, false);
            return true;
        }
        return false;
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
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) { }
    private int declared;
    public bool Exposed { get; private set; }
    public WaterQualityLabel(Chemical water, IReadOnlyList<WaterQualityGrade> grades = null, int defaultDeclaredPurity = 9850)
    {
        if ((uint)defaultDeclaredPurity > 10000) throw new ArgumentOutOfRangeException(nameof(defaultDeclaredPurity));
        this.water = water ?? throw new ArgumentNullException(nameof(water));
        DefaultDeclaredPurity = declared = defaultDeclaredPurity;
        GradeTable = grades == null ? DefaultGrades :
            grades.Count > 0 ? Array.AsReadOnly(grades.ToArray()) : throw new ArgumentException("At least one quality grade is required.", nameof(grades));
        Choices = ReferenceEquals(GradeTable, DefaultGrades) ? Options :
            Array.AsReadOnly(GradeTable.Select(g => g.Choice).ToArray());
    }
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

/// <summary>Splits a liquid vessel's valuation between its empty shell (wear-discounted, exempt from market price events when filled) and its liquid contents.</summary>
public interface IBottledLiquidValuation : IItemComponent
{
    bool IsFilled { get; }
    long ContainerSaleValue { get; }
    long LiquidSaleValue { get; }
}

public sealed class BottledLiquidTrade : ItemComponent, IBottledLiquidValuation, IItemUnitValue, Trading.IItemValueBasis
{
    private readonly ItemCategoryDefinition household, water;
    private readonly int microlitresPerUnitValue;
    private ILiquidContainer liquid;
    private bool filled;
    public bool IsFilled => filled;
    public BottledLiquidTrade(ItemCategoryDefinition emptyCategory, ItemCategoryDefinition filledCategory, int microlitresPerUnitValue = 25_000)
    {
        if (microlitresPerUnitValue <= 0) throw new ArgumentOutOfRangeException(nameof(microlitresPerUnitValue));
        household = emptyCategory;
        water = filledCategory;
        this.microlitresPerUnitValue = microlitresPerUnitValue;
    }

    // REV13 adds the empty container value to 40 per litre, rounded to the nearest currency unit.
    private long LiquidValue
    {
        get
        {
            long half = microlitresPerUnitValue / 2;
            return ((liquid ?? Owner.Get<ILiquidContainer>()).Contents.Volume + half) / microlitresPerUnitValue;
        }
    }
    private WaterQualityGrade ResolveGrade()
    {
        var label = Owner.Get<IWaterQualityLabel>();
        if (label is IGradedWaterQualityLabel graded) return graded.ResolveGrade(label.DisplayPurity);
        int index = WaterTestStrip.Band(label.DisplayPurity);
        return WaterQualityLabel.DefaultGrades[index];
    }
    public long ContainerSaleValue
    {
        get
        {
            long shell = Owner.Definition.DefaultUnitValue;
            if (shell <= 0) return 0;
            int wear = 0;
            if (Owner.TryGet<Gameplay.IItemCondition>(out var cond) && cond.Shabby) wear -= 75;
            if (Owner.TryGet<Shop.ISecondHandItem>(out var used) && used.IsSecondHand) wear -= 50;
            if (wear == 0) return shell;
            return (long)Math.Round(shell * Math.Max(0.0, 1.0 + wear / 100.0), MidpointRounding.AwayFromZero);
        }
    }
    public long LiquidSaleValue => !filled ? 0 : (long)decimal.Round(
        LiquidValue * (100m + ResolveGrade().PriceModifierPercent) / 100m);
    public long UnitValue => checked(ContainerSaleValue + LiquidSaleValue);
    public long BaseValue => checked(Owner.Definition.DefaultUnitValue + LiquidValue);
    public void ExplainValue(Action<Trading.TradePriceLine> record)
    {
        if (Owner.TryGet<Gameplay.IItemCondition>(out var cond) && cond.Shabby)
            Trading.TradeQuoteText.Percent(record, Trading.TradePriceReasons.Shabby, -75);
        if (!filled) return;
        var grade = ResolveGrade();
        // The modifier applies to the water, excluding the bottle.
        Trading.TradeQuoteText.Percent(record, grade.Choice.Caption, grade.PriceModifierPercent);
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
        if (household != null) Owner.Categories.Set(household, !filled);
        if (water != null) Owner.Categories.Set(water, filled);
    }
    protected override void OnDestroyed()
    {
        if (liquid != null) liquid.Changed -= OnLiquidChanged;
    }
}
