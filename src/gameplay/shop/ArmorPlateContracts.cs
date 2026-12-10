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
public class ArmorItemDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId ItemId { get; }
    public string DefaultName { get; set; }
    public string DefaultDescription { get; set; }
    public string DefaultFlavor { get; set; }
    public string Atlas { get; set; } = "Items/items_armor";
    public string BaseSprite { get; set; }
    public string DamagedSprite { get; set; }
    public string VeryDamagedSprite { get; set; }
    public int Width { get; set; } = 3;
    public int Height { get; set; } = 3;
    public long DefaultUnitValue { get; set; }
    public int Capacity { get; set; }
    public int Efficiency { get; set; }
    public int Mitigation { get; set; }
    public int Protection { get; set; }
    public int Resilience { get; set; }
    public int AccuracyModifier { get; set; }
    public int DodgeModifier { get; set; }
    public bool IsPlate { get; set; }
    public bool IsCarrier { get; set; }
    public bool ShowInTooltip { get; set; } = true;
    public string[] Categories { get; set; } = { "armor" };

    public ArmorItemDefinition(ResourceId id, ResourceId itemId)
    {
        if (id.Kind != "armor")
            throw new ArgumentException("Expected an armor resource ID.", nameof(id));
        if (itemId.Kind != "item")
            throw new ArgumentException("Expected an item resource ID.", nameof(itemId));
        Id = id;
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
