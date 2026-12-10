using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

public enum EquipmentGrade { Poor, Fair, Good, Excellent, New }
public interface IEquipmentGrade : IItemComponent { EquipmentGrade Grade { get; set; } }
public interface IAssemblyPart : IItemComponent { }
public interface IFrameProduct : IItemComponent { void Assemble(EquipmentGrade grade, int? printQuality); }

/// <summary>Accepts dropped assembly parts to repair equipment grade incrementally.</summary>
public class EquipmentRepair : ItemComponent, IItemDropTarget, IItemStateComponent
{
    public static readonly ResourceId RefurbishSuccessSound = new(ResourceId.VanillaSource, "sound", "modding1");
    public static readonly ResourceId RefurbishFailSound = new(ResourceId.VanillaSource, "sound", "modding2");
    public ItemDropHandlers OnDropItem { get; }
    private readonly IEquipmentGrade equipment;
    private int accumulated;
    public IModifiableProperty<int> ChancePerPart { get; }
    public int AccumulatedChance => accumulated;
    public int BaseRefurbishChance => Math.Min(100, accumulated + Math.Max(0, ChancePerPart.Value));
    public virtual int EffectiveChance => Math.Min(100, BaseRefurbishChance + FirearmDisassembly.GetSceneRefurbishBonus(Owner));

    public EquipmentRepair(IEquipmentGrade equipment, int chancePerPart)
    {
        this.equipment = equipment ?? throw new ArgumentNullException(nameof(equipment));
        if ((uint)chancePerPart > 100) throw new ArgumentOutOfRangeException(nameof(chancePerPart));
        ChancePerPart = new ModifiableProperty<int>(chancePerPart, static (a, b) => checked(a + b));
        OnDropItem = new ItemDropHandlers(this, TryDrop, AcceptsDrop);
    }
    public bool AcceptsDrop(IGameItem part) => Owner?.Lifecycle == ItemLifecycle.Alive && part?.Lifecycle == ItemLifecycle.Alive &&
        part != Owner && equipment.Grade < EquipmentGrade.Excellent && part.TryGet<IAssemblyPart>(out _) && EquipmentWork.IsAllowed(Owner, part);
    public bool TryDrop(IGameItem part)
    {
        if (!AcceptsDrop(part)) return false;
        Owner.Runtime?.RequireMainThread();
        int baseChance = BaseRefurbishChance;
        int rollChance = EffectiveChance;
        if (GameplayRandom.Current.Next(100) < rollChance)
        {
            equipment.Grade++;
            accumulated = 0;
            ItemSound.Play(Owner, RefurbishSuccessSound);
        }
        else
        {
            // Upstream 101-rev2 GunHelper: tool bonus increases this roll only and is not banked into accumulated pity.
            accumulated = baseChance;
            ItemSound.Play(Owner, RefurbishFailSound);
        }
        MarkDataChanged();
        part.Destroy();
        return true;
    }
    public string StateKey => "probablystolen::component/equipment_repair";
    public int SchemaVersion => 1;
    public JObject SaveData() => new JObject { ["accumulated"] = accumulated };
    public void ReadData(JObject data, int version)
    {
        int chance = (int)data["accumulated"];
        if (version != 1 || chance < 0 || chance > 100) throw new ArgumentException("Invalid repair state.");
        accumulated = chance;
    }
}

/// <summary>Persistent equipment condition grade with matching unit value multiplier and trade breakdown.</summary>
public class Equipment : ItemComponent, IEquipmentGrade, IItemStateComponent, Trading.ITradePriceSource
{
    public void DescribePrice(int percent, System.Action<Trading.TradePriceLine> record) =>
        record(new Trading.TradePriceLine(new Dialogue.DialogueText(new ResourceId("ps","equipment_grade",grade.ToString().ToLowerInvariant()),"name",null), percent, true));
    private static readonly int[] gradePrice = { -25, -12, 0, 12, 25 };
    private EquipmentGrade grade;
    protected int? PrintQuality { get; set; }
    public EquipmentGrade Grade
    {
        get => grade;
        set
        {
            Owner?.Runtime?.RequireMainThread();
            if ((uint)value >= gradePrice.Length) throw new ArgumentOutOfRangeException(nameof(value));
            if (grade == value) return;
            grade = value;
            Owner?.SetValueModifier(this, gradePrice[(int)grade]);
        }
    }
    public Equipment(EquipmentGrade grade = EquipmentGrade.Good)
    {
        if ((uint)grade >= gradePrice.Length) throw new ArgumentOutOfRangeException(nameof(grade));
        this.grade = grade;
    }
    protected override void OnCreated() => Owner.SetValueModifier(this, gradePrice[(int)grade]);
    public string StateKey => "probablystolen::component/equipment_grade";
    public int SchemaVersion => 1;
    public JObject SaveData() => new JObject { ["grade"] = (int)Grade, ["printQuality"] = PrintQuality };
    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Unknown equipment schema.");
        Grade = (EquipmentGrade)(int)data["grade"]; PrintQuality = data.Value<int?>("printQuality");
    }
}

/// <summary>Printed melee weapon whose print quality rolls its initial condition grade.</summary>
public sealed class MeleeEquipment : Equipment, IPrintedProduct
{
    public MeleeEquipment() : base(EquipmentGrade.Good) { }
    public void FinishPrint(int quality)
    {
        long score = (long)quality + GameplayRandom.Current.Next(20, 31);
        Grade = score < 25 ? EquipmentGrade.Poor : score < 60 ? EquipmentGrade.Fair :
            score < 90 ? EquipmentGrade.Good : EquipmentGrade.Excellent;
    }
}

public enum EquipmentRating { Firepower, Style, Reliability, Recoil, Ergonomics, Accuracy }
public interface IEquipmentRatings : IItemComponent { int Rating(EquipmentRating stat); SuppressionLevel Suppression { get; } }

/// <summary>Printable and frame-assembled equipment grade carrying base print quality bonus.</summary>
public sealed class RatedEquipment : Equipment, IFrameProduct, IPrintedProduct
{
    public RatedEquipment(EquipmentGrade grade = EquipmentGrade.Good) : base(grade) { }
    public int QualityBonus => PrintQuality.GetValueOrDefault();

    public void Assemble(EquipmentGrade grade, int? printQuality)
    { PrintQuality = printQuality; Grade = printQuality.HasValue ? EquipmentGrade.New : grade; MarkDataChanged(); }
    public void FinishPrint(int quality) { PrintQuality = quality; MarkDataChanged(); }
}

/// <summary>Computes live equipment ratings and formatted tooltips from grade, print quality, and installed attachments.</summary>
public sealed class EquipmentRatings : IEquipmentRatings, IItemInfoProvider
{
    private readonly IEquipmentGrade equipment;
    private readonly int[] ratings;
    private readonly IItemSockets sockets;
    private readonly EquipmentStatTexts statTexts;
    private readonly Func<int> qualityBonus;

    public EquipmentRatings(IEquipmentGrade equipment, int[] ratings, IItemSockets sockets = null,
        EquipmentStatTexts statTexts = null, Func<int> qualityBonus = null)
    {
        this.equipment = equipment ?? throw new ArgumentNullException(nameof(equipment));
        if (ratings == null || ratings.Length != (int)EquipmentRating.Accuracy + 1)
            throw new ArgumentException("Expected ratings for all six stats.", nameof(ratings));
        this.ratings = (int[])ratings.Clone();
        this.sockets = sockets;
        this.statTexts = statTexts ?? EquipmentStatTexts.CreateFallback();
        this.qualityBonus = qualityBonus ?? (equipment is RatedEquipment rated ? () => rated.QualityBonus : null);
    }

    public SuppressionLevel Suppression
    {
        get
        {
            if (sockets is EquipmentSockets concrete) return concrete.Suppression;
            var level = SuppressionLevel.None;
            if (sockets != null)
                foreach (var slot in sockets.Sockets)
                    if (slot.Installed?.TryGet<EquipmentSuppressor>(out var sound) == true && sound.Level > level)
                        level = sound.Level;
            return level;
        }
    }

    public int Rating(EquipmentRating stat)
    {
        long bonus = qualityBonus?.Invoke() ?? 0;
        long printed = ratings[(int)stat] * (100L + bonus) / 100;
        long percent = 0, flat = 0;
        if (sockets is EquipmentSockets concrete)
            concrete.Modifiers(stat, out percent, out flat);
        else if (sockets != null)
            foreach (var slot in sockets.Sockets)
                if (slot.Installed?.TryGet<IEquipmentAttachment>(out var part) == true)
                {
                    percent += part.Percent(stat);
                    flat += part.Flat(stat);
                }
        decimal adjusted = decimal.Truncate((decimal)printed * (100 + ((int)equipment.Grade - 2) * 15 + percent) / 100) + flat;
        return (int)Math.Clamp(adjusted, int.MinValue, int.MaxValue);
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        for (int i = 0; i <= (int)EquipmentRating.Accuracy; i++)
        {
            var stat = (EquipmentRating)i;
            int baseValue = ratings[i];
            int current = Rating(stat);
            string name = statTexts.StatName(stat);
            if (current != baseValue)
            {
                string color = current > baseValue ? "#7DD87D" : "#E8A855";
                output.Add(new ItemInfoEntry($"<color=#8EC8E8>{name}: </color><color={color}>{current}</color> <color=#8EC8E8>({baseValue})</color>"));
            }
            else output.Add(new ItemInfoEntry($"<color=#8EC8E8>{name}: {current}</color>"));
        }
        if (Suppression != SuppressionLevel.None)
            output.Add(new ItemInfoEntry($"<color=#7DD87D>{statTexts.Suppressed.Value}</color>"));
    }
}

/// <summary>Assembles a firearm frame into its target <see cref="IFrameProduct"/> when an <see cref="IAssemblyPart"/> is dropped onto it.</summary>
public sealed class EquipmentFrame : Equipment, IItemDropTarget, IPrintedProduct
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly ResourceId product;
    private readonly IItemFactory factory;
    public EquipmentFrame(ResourceId product, IItemFactory factory) : base(EquipmentGrade.New)
    {
        if (product.Kind != "item") throw new ArgumentException("Expected a product item ID.", nameof(product));
        this.product = product;
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        OnDropItem = new ItemDropHandlers(this, TryDrop);
    }
    public void FinishPrint(int quality) { PrintQuality = quality; MarkDataChanged(); }
    public bool TryDrop(IGameItem part)
    {
        Owner.Runtime?.RequireMainThread();
        if (Owner.Lifecycle != ItemLifecycle.Alive || part?.Lifecycle != ItemLifecycle.Alive ||
            !part.TryGet<IAssemblyPart>(out _) || !Owner.IsHeld()) return false;
        var item = factory.Create(product);
        bool placed = false;
        try
        {
            if (!item.TryGet<IFrameProduct>(out var result)) return false;
            result.Assemble(Grade, PrintQuality);
            if (Owner.TryGet<IPrintMaterialRecord>(out var sourceMaterials) && item.TryGet<IPrintMaterialRecord>(out var targetMaterials))
                targetMaterials.CopyFrom(sourceMaterials);
            if (item.Shape.Flip is { } flip) flip.Flipped = Owner.Shape.Flip?.Flipped == true;
            placed = Owner.TryReplaceWith(item);
            if (!placed) return false;
            try { part.Destroy(); } finally { Owner.Destroy(); }
            return true;
        }
        finally { if (!placed && !item.IsHeld()) item.Destroy(); }
    }
}
