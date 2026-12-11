using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Marks an item that can be inserted into an <see cref="IArmorCarrier"/> plate slot.</summary>
public interface IArmorPlate : IItemComponent
{
}

/// <summary>Shared stateless marker attaching <see cref="IArmorPlate"/> capability.</summary>
public class ArmorPlateMarker : IArmorPlate, ISharableComponent
{
    public static readonly ArmorPlateMarker Instance = new();
}

/// <summary>Single-slot carrier holding an insertable armor plate whose stats combine with the carrier's base armor.</summary>
public interface IArmorCarrier : IItemComponent
{
    IGameItem InstalledPlate { get; }
    IArmorCondition InstalledArmor { get; }
    bool CanInstallPlate(IGameItem plate);
    bool TryInstallPlate(IGameItem plate);
    bool TryRemovePlate(out IGameItem plate);
    event Action PlateChanged;
}

/// <summary>Three-tier durability sprite set using integer percent thresholds matching upstream ArmorHelper (25% / 50%).</summary>
public class ArmorDamageSprites
{
    public static int VeryDamagedPercentThreshold { get; } = 25;
    public static int DamagedPercentThreshold { get; } = 50;

    public ShopSpriteReference Normal { get; }
    public ShopSpriteReference Damaged { get; }
    public ShopSpriteReference VeryDamaged { get; }

    public ArmorDamageSprites(string atlas, string normalSprite, string damagedSprite, string veryDamagedSprite)
        : this(
            new ShopSpriteReference(atlas, normalSprite),
            new ShopSpriteReference(atlas, damagedSprite),
            new ShopSpriteReference(atlas, veryDamagedSprite))
    {
    }

    public ArmorDamageSprites(ShopSpriteReference normal, ShopSpriteReference damaged, ShopSpriteReference veryDamaged)
    {
        Normal = normal;
        Damaged = damaged;
        VeryDamaged = veryDamaged;
    }

    public ShopSpriteReference Resolve(int current, int max)
    {
        if (max <= 0) return Normal;
        long scaled = Math.Max(0L, current) * 100L;
        if (scaled <= (long)max * VeryDamagedPercentThreshold) return VeryDamaged;
        if (scaled <= (long)max * DamagedPercentThreshold) return Damaged;
        return Normal;
    }
}

/// <summary>Data-driven definition registered on <see cref="BuiltInFlows.ArmorDefinitions"/> for armor plates, vests, and custom armor items.</summary>
public class ArmorItemDefinition : FunctionDefinition
{
    public ResourceId ItemId { get; }
    private string defaultName;
    public string DefaultName { get => defaultName; set { RequireEditable(); defaultName = value; } }
    private string defaultDescription;
    public string DefaultDescription { get => defaultDescription; set { RequireEditable(); defaultDescription = value; } }
    private string defaultFlavor;
    public string DefaultFlavor { get => defaultFlavor; set { RequireEditable(); defaultFlavor = value; } }
    private string atlas = "Items/items_armor";
    public string Atlas { get => atlas; set { RequireEditable(); atlas = value; } }
    private string baseSprite;
    public string BaseSprite { get => baseSprite; set { RequireEditable(); baseSprite = value; } }
    private string damagedSprite;
    public string DamagedSprite { get => damagedSprite; set { RequireEditable(); damagedSprite = value; } }
    private string veryDamagedSprite;
    public string VeryDamagedSprite { get => veryDamagedSprite; set { RequireEditable(); veryDamagedSprite = value; } }
    private int width = 3;
    public int Width { get => width; set { RequireEditable(); width = value; } }
    private int height = 3;
    public int Height { get => height; set { RequireEditable(); height = value; } }
    private long defaultUnitValue;
    public long DefaultUnitValue { get => defaultUnitValue; set { RequireEditable(); defaultUnitValue = value; } }
    private int capacity;
    public int Capacity { get => capacity; set { RequireEditable(); capacity = value; } }
    private int efficiency;
    public int Efficiency { get => efficiency; set { RequireEditable(); efficiency = value; } }
    private int mitigation;
    public int Mitigation { get => mitigation; set { RequireEditable(); mitigation = value; } }
    private int protection;
    public int Protection { get => protection; set { RequireEditable(); protection = value; } }
    private int resilience;
    public int Resilience { get => resilience; set { RequireEditable(); resilience = value; } }
    private int accuracyModifier;
    public int AccuracyModifier { get => accuracyModifier; set { RequireEditable(); accuracyModifier = value; } }
    private int dodgeModifier;
    public int DodgeModifier { get => dodgeModifier; set { RequireEditable(); dodgeModifier = value; } }
    private bool isPlate;
    public bool IsPlate { get => isPlate; set { RequireEditable(); isPlate = value; } }
    private bool isCarrier;
    public bool IsCarrier { get => isCarrier; set { RequireEditable(); isCarrier = value; } }
    private bool showInTooltip = true;
    public bool ShowInTooltip { get => showInTooltip; set { RequireEditable(); showInTooltip = value; } }
    private string[] categories = { "armor" };
    public string[] Categories
    {
        get => IsFrozen ? (string[])categories?.Clone() : categories;
        set { RequireEditable(); categories = value; }
    }

    protected override void OnFreezing()
    {
        categories = (string[])categories?.Clone();
        base.OnFreezing();
    }

    public ArmorItemDefinition(ResourceId id, ResourceId itemId) : base(id)
    {
        if (id.Kind != "armor")
            throw new ArgumentException("Expected an armor resource ID.", nameof(id));
        if (itemId.Kind != "item")
            throw new ArgumentException("Expected an item resource ID.", nameof(itemId));
        ItemId = itemId;
    }

    public bool HasDamageSprites =>
        !string.IsNullOrEmpty(BaseSprite) &&
        !string.IsNullOrEmpty(DamagedSprite) &&
        !string.IsNullOrEmpty(VeryDamagedSprite);

    public ArmorDamageSprites CreateDamageSprites() =>
        HasDamageSprites ? new ArmorDamageSprites(Atlas, BaseSprite, DamagedSprite, VeryDamagedSprite) : null;
}

/// <summary>Cached localization bindings for <see cref="ArmorCondition"/> tooltips.</summary>
public class ArmorTooltipTexts
{
    public static readonly ResourceId ComponentId = new(ResourceId.VanillaSource, "component", "armor_condition");

    public TextRef PlateLabel { get; }
    public TextRef Efficiency { get; }
    public TextRef Mitigation { get; }
    public TextRef Protection { get; }
    public TextRef Resilience { get; }
    public TextRef Accuracy { get; }
    public TextRef Dodge { get; }
    public TextRef Label { get; }
    public TextRef Plate { get; }
    public TextRef PlateNone { get; }

    public ArmorTooltipTexts(I18n.I18n texts)
    {
        if (texts == null) throw new ArgumentNullException(nameof(texts));
        var scoped = texts.ForSource(ComponentId.Source);
        PlateLabel = scoped.Bind(ComponentId, "plate_label", "Plate");
        Efficiency = scoped.Bind(ComponentId, "efficiency", "Efficiency: {0}%");
        Mitigation = scoped.Bind(ComponentId, "mitigation", "Mitigation: {0}%");
        Protection = scoped.Bind(ComponentId, "protection", "Protection: {0}");
        Resilience = scoped.Bind(ComponentId, "resilience", "Resilience: {0}");
        Accuracy = scoped.Bind(ComponentId, "accuracy", "Accuracy: {0}");
        Dodge = scoped.Bind(ComponentId, "dodge", "Dodge: {0}");
        Label = scoped.Bind(ComponentId, "label", "Armor:");
        Plate = scoped.Bind(ComponentId, "plate", "Plate: {0}");
        PlateNone = scoped.Bind(ComponentId, "plate_none", "Plate: none (takes one armor plate)");
    }
}
