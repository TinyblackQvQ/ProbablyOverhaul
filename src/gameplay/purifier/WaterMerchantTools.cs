using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

public interface IWaterTestStrip : IItemTargetTool, IItemInspectionTool
{
    int? PurityBasisPoints { get; }
    IGameItem TestedContainer { get; }
    bool CanMatch(ShopSession shop);
    bool Match(ShopSession shop);
    bool CanConfront(ShopSession shop);
    bool Confront(ShopSession shop);
}
public interface IPortablePurifier : IItemTargetTool
{
    int Remaining { get; }
    void SetRemaining(int charge);
}

public sealed class WaterTestStrip : WaterInspectionTool, IWaterTestStrip, IItemToolAvailability, IItemUnitValue, IItemSpriteVariant, IItemDocumentStateComponent, IItemInfoProvider
{
    private static readonly ShopSpriteReference Fresh = new("Items/items_amenities", "strip_new");
    private ItemReference tested;
    public IGameItem TestedContainer => tested?.Target;
    private ItemInfoEntry reading;
    internal ItemInfoEntry Reading => reading;
    public WaterTestStrip(Chemical water) : base(water) { }
    public int? PurityBasisPoints { get; private set; }
    public bool CanSelect => !PurityBasisPoints.HasValue;
    public long UnitValue => PurityBasisPoints.HasValue ? 0 : Owner.Definition.DefaultUnitValue;
    private static readonly ShopSpriteReference[] Bands = Array.ConvertAll(new[] { "strip0", "strip1", "strip2", "strip3", "strip4", "strip5" }, id => new ShopSpriteReference("Items/items_amenities", id));
    public static int Band(int value) => value >= 9990 ? 0 : value >= 9900 ? 1 : value >= 9800 ? 2 : value >= 9600 ? 3 : value >= 9000 ? 4 : 5;
    public ShopSpriteReference Art => PurityBasisPoints is int purity ? Bands[Band(purity)] : Fresh;
    public bool TryUseOn(IGameItem target) => TryInspect(target);
    public bool CanInspect(IGameItem target) => !PurityBasisPoints.HasValue && Read(target).HasValue;
    public bool CanMatch(ShopSession shop) => CanMatch(TestedContainer, shop);
    public bool Match(ShopSession shop) => Match(TestedContainer, shop);
    public bool CanConfront(ShopSession shop) => CanConfront(TestedContainer, shop);
    public bool Confront(ShopSession shop) => Confront(TestedContainer, shop);
    public bool CanUseOn(IGameItem target) => CanInspect(target);
    public bool TryInspect(IGameItem target)
    {
        if (PurityBasisPoints.HasValue || Read(target) is not int purity) return false;
        tested = ItemReference.To(target);
        SetReading(purity);
        if (target.TryGet<IWaterQualityLabel>(out var label)) label.StripTested = true;
        return true;
    }
    private void SetReading(int? purity)
    {
        PurityBasisPoints = purity;
        if (purity.HasValue) reading = new ItemInfoEntry((purity.Value / 100m).ToString("F2", CultureInfo.InvariantCulture) + "%", null);
        MarkDataChanged();
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    { if (PurityBasisPoints.HasValue) output.Add(reading); }
    public string StateKey => "ps::component/water_test_strip";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["purity"] = PurityBasisPoints };
    public JObject SaveData(IItemFactory operation)
    {
        var data = SaveData();
        if (tested?.Target != null) data["container"] = operation.Document.WriteReference(tested);
        return data;
    }
    public void ReadData(JObject data, int version)
    {
        var purity = data?.Value<int?>("purity");
        if (version != 1 || data == null || purity is < 0 or > 10000) throw new ArgumentException("Invalid strip reading.");
        tested = null;
        SetReading(purity);
    }
    public void ReadData(JObject data, int version, IItemFactory operation)
    {
        ReadData(data, version);
        if (data["container"] is { } id && PurityBasisPoints.HasValue) tested = operation.Document.ReadReference(id);
    }
}

public sealed class PortablePurifier : ItemComponent, IPortablePurifier, IEquippable, IItemToolAvailability, IItemStateComponent, IItemInfoProvider
{
    private static readonly Lazy<(I18n.TextRef Clean, I18n.TextRef Charge)> defaultMessages = new(() => BindMessages(
        new I18n.I18n().ForSource(ResourceId.VanillaSource), new ResourceId(ResourceId.VanillaSource, "item", "portable_water_purifier")));
    private readonly Chemical water;
    private readonly HashSet<Chemical> resistantChemicals;
    private readonly int targetPurityBasisPoints;
    private I18n.TextRef alreadyClean, notEnoughCharge;
    public int Capacity { get; }
    public int Remaining { get; private set; }
    public bool CanSelect => Remaining > 0;
    internal ItemInfoEntry Charge => charge;
    private ItemInfoEntry charge;

    internal static (I18n.TextRef Clean, I18n.TextRef Charge) BindMessages(I18n.TextCatalog catalog, ResourceId id) => (
        catalog.Bind(id, "already_clean", "This water is already Basewater or better."),
        catalog.Bind(id, "not_enough_charge", "The purifier doesn't have enough charge left to clean this much water."));

    internal void SetMessages(I18n.TextRef clean, I18n.TextRef lowCharge)
    {
        alreadyClean = clean;
        notEnoughCharge = lowCharge;
    }

    public PortablePurifier(Chemical water, Chemical heavy, Chemical chemical)
        : this(water, new[] { heavy, chemical }) { }

    public PortablePurifier(Chemical water, IEnumerable<Chemical> resistantChemicals, int capacity = 300, int targetPurityBasisPoints = 9800)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        if ((uint)targetPurityBasisPoints > 10000) throw new ArgumentOutOfRangeException(nameof(targetPurityBasisPoints));
        this.water = water ?? throw new ArgumentNullException(nameof(water));
        this.resistantChemicals = new HashSet<Chemical>();
        if (resistantChemicals != null)
            foreach (var chem in resistantChemicals)
                if (chem != null && !ReferenceEquals(chem, water))
                    this.resistantChemicals.Add(chem);
        Capacity = Remaining = capacity;
        this.targetPurityBasisPoints = targetPurityBasisPoints;
        charge = ChargeInfo(capacity, capacity);
    }

    private static ItemInfoEntry ChargeInfo(int value, int capacity) => new(value + " / " + capacity, value, capacity, null);
    public void SetRemaining(int amount)
    {
        if ((uint)amount > (uint)Capacity) throw new ArgumentOutOfRangeException(nameof(amount));
        Remaining = amount; charge = ChargeInfo(amount, Capacity); MarkDataChanged();
    }
    private bool Check(IGameItem target, out ILiquidContainer bottle, out int need, out int cost, out I18n.TextRef reason)
    {
        bottle = null; need = cost = 0; reason = null;
        if (target == null || !target.TryGet(out bottle)) return false;
        var sample = bottle.Contents;
        long total = sample.Volume;
        if (total <= 0 || total > int.MaxValue || !sample.Catalog.Contains(water)) return false;
        need = (int)((total * targetPurityBasisPoints + 9999) / 10000) - sample.GetAmount(water);
        cost = (int)((total + 99999) / 100000);
        if (need <= 0) { reason = alreadyClean ?? defaultMessages.Value.Clean; return false; }
        if (Remaining < cost) { reason = notEnoughCharge ?? defaultMessages.Value.Charge; return false; }
        return true;
    }
    public EquippablePreview PreviewTarget(ToolTarget target)
    {
        if (target.Kind != ToolTargetKind.Item || target.IsReadOnly) return EquippablePreview.Deny();
        if (Check(target.Item, out _, out _, out _, out var reason)) return EquippablePreview.Allow();
        return reason != null ? EquippablePreview.Deny(new ItemInfo(new ItemInfoEntry(reason.Value))) : EquippablePreview.Deny();
    }
    public bool TryUseOnTarget(ToolTarget target) => target.Kind == ToolTargetKind.Item && !target.IsReadOnly && TryUseOn(target.Item);
    public bool CanUseOn(IGameItem target) => Check(target, out _, out _, out _, out _);
    public bool TryUseOn(IGameItem target)
    {
        if (!Check(target, out var bottle, out int need, out int cost, out _)) return false;
        var sample = bottle.Contents;
        long total = sample.Volume;
        int pure = sample.GetAmount(water);
        var result = new GameLiquid(sample.Catalog, sample.Temperature);
        result.CopyFrom(sample);
        int resistant = 0;
        foreach (var chem in resistantChemicals)
            if (sample.Catalog.Contains(chem))
                resistant += sample.GetAmount(chem);
        int ordinary = (int)total - pure - resistant;
        int ordinaryKept = Math.Max(0, ordinary - need);
        int resistantKept = resistant - Math.Max(0, need - ordinary);
        int left = 0;
        for (int i = 0; i < result.Catalog.Count; i++)
        {
            var substance = result.Catalog.GetAt(i);
            if (substance == water || sample.GetAmount(substance) == 0) continue;
            bool last = resistantChemicals.Contains(substance);
            int amount = (int)((long)sample.GetAmount(substance) * (last ? resistantKept : ordinaryKept) / (last ? resistant : ordinary));
            result.SetAmount(substance, amount);
            left += amount;
        }
        result.SetAmount(water, (int)total - left);
        result.SetTemperature(sample.Temperature);
        if (!bottle.SetContents(result, () => { SetRemaining(Remaining - cost); return true; })) return false;
        var contents = bottle.Contents;
        if (contents.Volume > 0 && target.TryGet<IWaterQualityLabel>(out var label))
            label.SetLabel((int)(contents.GetAmount(water) * 10000L / contents.Volume), false);
        return true;
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) => output.Add(charge);
    public string StateKey => "ps::component/portable_purifier";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["charge"] = Remaining };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["charge"]?.Type != JTokenType.Integer) throw new ArgumentException("Invalid purifier charge.");
        SetRemaining((int)data["charge"]);
    }
}

internal static class WaterMerchantTools
{
    internal static void Register(ItemWriter writer)
    {
        var treatments = writer.Results.Get(BuiltInFlows.WaterTreatments);
        Chemical Get(string id) => writer.Chemicals.Get(new ResourceId("ps", "chemical", id));
        var water = Get("water");
        var resistant = treatments.GetResistantChemicals(writer.Chemicals);
        StockItem.Define(writer, "water_ration", "Water Ration", 30, "Items/items_food", "water_ration", 2, 2,
            b => b.Add<IItemTargetTool>(new WaterRation(750_000)), "water_ration");
        StockItem.Define(writer, "water_ration_small", "Small Water Ration", 15, "Items/items_food", "water_ration_small", 1, 2,
            b => b.Add<IItemTargetTool>(new WaterRation(375_000)), "water_ration");
        StockItem.Define(writer,"aquascan","AquaScan",200,"Items/items_amenities","aquascan",2,3,b =>
        {
            var scanner = new WaterScanner(water);
            b.Add<IMeasuredLabelTool>(scanner);
            b.Add<IItemTargetTool>(scanner); b.Add<IItemInspectionTool>(scanner); b.Add<IItemWindow>(scanner);
        },"household_good","water_purification_supply");
        StockItem.Define(writer,"labeler_blue","Blue Label Printer",50,"Items/items_tool","labeler_blue",2,3,b =>
        {
            var printer = new ItemNamePrinter();
            b.Add<INameWriterTool>(printer);
            b.Add<IItemTargetTool>(printer); b.Add<IItemWindow>(printer);
        },"dossier_item");
        StockItem.Define(writer,"labeler","Label Printer",50,"Items/items_tool","labeler",2,3,b =>
        {
            var printer = new LabelPrinter();
            b.Add<ILabelWriterTool>(printer);
            b.Add<IItemTargetTool>(printer); b.Add<IItemWindow>(printer);
        },"dossier_item");
        var stripDefinition = StockItem.Define(writer, "water_test_strip", "Water Testing Strip", 3, "Items/items_amenities", "strip_new", 1, 2, b =>
        {
            var strip = new WaterTestStrip(water);
            b.Add<IWaterTestStrip>(strip); b.Add<IItemTargetTool>(strip); b.Add<IItemInspectionTool>(strip); b.Add<IItemToolAvailability>(strip);
            b.Add<IItemUnitValue>(strip); b.Add<IItemSpriteVariant>(strip);
        }, "household_good", "water_purification_supply", "water_testing_strip");
        writer.SetTargetWindowBuilder(stripDefinition.Id, item => item.Get<IWaterTestStrip>().PurityBasisPoints.HasValue,
            item => new ItemDocumentWindow(StockItem.Document("water_test_result")));
        var labels = writer.Texts.ForSource(stripDefinition.Id.Source);
        var freshName = labels.Bind(stripDefinition.Id, "name", stripDefinition.DefaultName);
        var freshDescription = labels.Bind(stripDefinition.Id, "description", "");
        var usedName = labels.Bind(stripDefinition.Id, "usedName", "Used Water Testing Strip");
        var usedDescription = labels.Bind(stripDefinition.Id, "usedDescription", "");
        stripDefinition.NameSource = item => item.Get<IWaterTestStrip>().PurityBasisPoints.HasValue ? usedName.Value : freshName.Value;
        stripDefinition.DescriptionSource = item => item.Get<IWaterTestStrip>().PurityBasisPoints.HasValue ? usedDescription.Value : freshDescription.Value;
        var purifierMessages = PortablePurifier.BindMessages(labels, new ResourceId(writer.Source, "item", "portable_water_purifier"));
        StockItem.Define(writer, "portable_water_purifier", "Portable Water Purifier", 325, "Items/items_amenities", "portable_water_purifier", 2, 2, b =>
        {
            var tool = new PortablePurifier(water, resistant);
            tool.SetMessages(purifierMessages.Clean, purifierMessages.Charge);
            b.Add<IPortablePurifier>(tool); b.Add<IItemTargetTool>(tool); b.Add<IEquippable>(tool); b.Add<IItemToolAvailability>(tool);
            ShabbyItemCondition.AttachTo(b, conditionModifier: () => (int)Math.Round((tool.Remaining - 300) / 325f * 100f));
        }, "household_good", "water_purification_supply", "luxury_item");
    }
}
