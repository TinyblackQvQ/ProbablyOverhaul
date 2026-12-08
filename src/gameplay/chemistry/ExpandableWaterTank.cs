using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Open definition for expandable liquid tanks, exposing capacity limits and upgrade material yield rules.</summary>
public sealed class WaterTankDefinition : ItemDefinition
{
    private readonly ChemicalScheduler chemistry;
    private readonly TextRef contentsTitle, labelTitle;
    private readonly Chemical water;
    private int initialMicrolitres = ExpandableWaterTank.DefaultInitialMicrolitres;
    private int maxMicrolitres = ExpandableWaterTank.DefaultMaxMicrolitres;

    public int InitialMicrolitres
    {
        get => initialMicrolitres;
        set
        {
            RequireEditable();
            if (value <= 0 || value > maxMicrolitres) throw new ArgumentOutOfRangeException(nameof(value));
            initialMicrolitres = value;
        }
    }

    public int MaxMicrolitres
    {
        get => maxMicrolitres;
        set
        {
            RequireEditable();
            if (value < initialMicrolitres) throw new ArgumentOutOfRangeException(nameof(value));
            maxMicrolitres = value;
        }
    }

    /// <summary>Returns whole litres added by a dropped upgrade part, or 0/negative to pass.</summary>
    public HandlerSlot<Func<IGameItem, int>> MaterialAdditionHandler { get; }

    public WaterTankDefinition(ResourceId id, ChemicalScheduler chemistry, Chemical water, TextRef contentsTitle, TextRef labelTitle)
        : base(id)
    {
        this.chemistry = chemistry ?? throw new ArgumentNullException(nameof(chemistry));
        this.water = water ?? throw new ArgumentNullException(nameof(water));
        this.contentsTitle = contentsTitle;
        this.labelTitle = labelTitle;
        MaterialAdditionHandler = CreateHandler<Func<IGameItem, int>>("material_addition", DefaultMaterialAddition);
    }

    public static int DefaultMaterialAddition(IGameItem part)
    {
        if (part.Definition.Id.Equals(ExpandableWaterTank.ScrapId)) return 2;
        if (!part.TryGet<IMetalMaterial>(out var ingot)) return 0;
        return ingot.Purity switch
        {
            MetalPurity.VeryLow => 3,
            MetalPurity.Low => 4,
            MetalPurity.High => 8,
            MetalPurity.VeryHigh => 10,
            MetalPurity.Perfect => 14,
            _ => 6
        };
    }

    protected override void AssembleComponents(ItemBuilder b)
    {
        b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(4, 4)));
        var pour = new LiquidPourTarget();
        var tank = new ExpandableWaterTank(pour, this);
        b.Add<ExpandableWaterTank>(tank);
        b.Add<ILiquidCapacity>(tank);
        b.Add<IMaterialUpgradeTarget>(tank);
        b.Add<ILiquidPourTarget>(pour);
        b.Add<IItemDropTarget>(pour);
        new LiquidContainer(chemistry, maximumVolume: long.MaxValue, contentsTitle: contentsTitle, labelTitle: labelTitle).Register(b);
        var mark = new WaterQualityLabel(water);
        b.Add<IWaterQualityLabel>(mark);
        b.Add<IWaterScanRecord>(mark);
    }
}

public class ExpandableWaterTank : ItemComponent, ILiquidCapacity, IMaterialUpgradeTarget, IItemStateComponent, IItemStateReadComplete
{
    public const int DefaultInitialMicrolitres = 20_000_000, DefaultMaxMicrolitres = 50_000_000;
    internal static readonly ResourceId ScrapId = StockItem.Item("scrap_metal");

    private readonly WaterTankDefinition definition;
    private readonly int configuredMax;
    private readonly LiquidPourTarget pour;
    private int bonusMaxMicrolitres;

    public int InitialMicrolitres { get; }
    public virtual int MaxMicrolitres => checked((definition?.MaxMicrolitres ?? configuredMax) + bonusMaxMicrolitres);
    public int Microlitres { get; protected set; }

    public ExpandableWaterTank(LiquidPourTarget pour, WaterTankDefinition definition)
        : this(pour, definition?.InitialMicrolitres ?? throw new ArgumentNullException(nameof(definition)), definition.MaxMicrolitres)
    {
        this.definition = definition;
    }

    public ExpandableWaterTank(LiquidPourTarget pour, int initialMicrolitres = DefaultInitialMicrolitres, int maxMicrolitres = DefaultMaxMicrolitres)
    {
        if (initialMicrolitres <= 0) throw new ArgumentOutOfRangeException(nameof(initialMicrolitres));
        if (maxMicrolitres < initialMicrolitres) throw new ArgumentOutOfRangeException(nameof(maxMicrolitres));
        this.pour = pour ?? throw new ArgumentNullException(nameof(pour));
        InitialMicrolitres = Microlitres = initialMicrolitres;
        configuredMax = maxMicrolitres;
    }

    protected override void OnCreated() => pour.OnDropItem.Subscribe(UseMaterial);

    protected virtual int CalculateAdditionLitres(IGameItem part) =>
        definition != null ? definition.MaterialAdditionHandler.Value(part) : WaterTankDefinition.DefaultMaterialAddition(part);

    /// <summary>Raise the maximum capacity limit for this tank instance (persisted per item).</summary>
    public bool TryExpandLimit(int nextMaxMicrolitres, int? setMicrolitres = null)
    {
        Owner?.Runtime?.RequireMainThread();
        int baseMax = definition?.MaxMicrolitres ?? configuredMax;
        if (nextMaxMicrolitres <= MaxMicrolitres || nextMaxMicrolitres < baseMax) return false;
        int nextCap = setMicrolitres ?? Microlitres;
        if (nextCap < Microlitres || nextCap > nextMaxMicrolitres) return false;
        bonusMaxMicrolitres = nextMaxMicrolitres - baseMax;
        Microlitres = nextCap;
        MarkDataChanged();
        return true;
    }

    public virtual ItemDropResult UseMaterial(IGameItem part, ItemDropPhase phase)
    {
        int addition = CalculateAdditionLitres(part);
        if (addition <= 0) return ItemDropResult.Pass;
        int max = MaxMicrolitres;
        if (Microlitres >= max || Owner.Components.Possession == null || !ReferenceEquals(Owner.Components.Possession, part.Components.Possession))
            return ItemDropResult.Reject;
        if (phase == ItemDropPhase.Preview) return ItemDropResult.Accept;
        var price = (IItemValueOverride)Owner;
        long value = checked((price.CustomUnitValue ?? Owner.Definition.DefaultUnitValue) + part.UnitValue);
        Microlitres = (int)Math.Min((long)max, (long)Microlitres + addition * 1_000_000L);
        price.CustomUnitValue = value;
        UpgradeMaterial.Consume(part);
        ItemSound.Play(Owner, GameAudio.Ratchet);
        MarkDataChanged();
        return ItemDropResult.Accept;
    }

    public string StateKey => "ps::component/water_tank";
    public int SchemaVersion => 1;
    public virtual JObject SaveData()
    {
        var data = new JObject { ["capacity"] = Microlitres };
        if (bonusMaxMicrolitres > 0) data["maxCapacity"] = MaxMicrolitres;
        return data;
    }

    public virtual void ReadData(JObject data, int version)
    {
        if (version != 1 || data == null) throw new ArgumentException("Invalid tank capacity.");
        int baseMax = definition?.MaxMicrolitres ?? configuredMax;
        int max = data["maxCapacity"]?.Type == JTokenType.Integer ? data.Value<int>("maxCapacity") : baseMax;
        if (max < baseMax) throw new ArgumentException("Invalid tank max capacity.");
        int value = data.Value<int>("capacity");
        if (value < InitialMicrolitres || value > max) throw new ArgumentException("Invalid tank capacity.");
        bonusMaxMicrolitres = max - baseMax;
        Microlitres = value;
        MarkDataChanged();
    }

    void IItemStateReadComplete.AfterRead()
    {
        if (Owner.Get<ILiquidContainer>().Contents.Volume > Microlitres) throw new ArgumentException("Tank contents exceed its capacity.");
    }

    internal static void Register(ItemWriter w, TextRef contents, TextRef label)
    {
        var water = w.Chemicals.Get(new Resources.ResourceId("ps", "chemical", "water"));
        var def = new WaterTankDefinition(StockItem.Item("water_tank"), w.Chemistry, water, contents, label)
        {
            DefaultName = "Water Tank",
            DefaultUnitValue = 350
        };
        StockItem.Art("water_tank").Bind(def);
        def.AddCategory(w.Categories.Get(StockItem.Category("household_good")));
        w.Register(def);
    }
}
