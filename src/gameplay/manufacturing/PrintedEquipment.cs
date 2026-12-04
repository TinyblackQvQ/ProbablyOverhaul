using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

public enum EquipmentGrade { Poor, Fair, Good, Excellent, New }
public interface IEquipmentGrade : IItemComponent { EquipmentGrade Grade { get; set; } }
public interface IAssemblyPart : IItemComponent { }
public interface IFrameProduct : IItemComponent { void Assemble(EquipmentGrade grade, int? printQuality); }

internal sealed class EquipmentRepair : ItemComponent, IItemDropTarget, IItemStateComponent
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly IEquipmentGrade equipment;
    private readonly int chancePerPart;
    private int accumulated;
    internal EquipmentRepair(IEquipmentGrade equipment, int chancePerPart)
    {
        this.equipment = equipment;
        this.chancePerPart = chancePerPart;
        OnDropItem = new ItemDropHandlers(this, TryDrop, AcceptsDrop);
    }
    public bool AcceptsDrop(IGameItem part) => Owner?.Lifecycle == ItemLifecycle.Alive && part?.Lifecycle == ItemLifecycle.Alive &&
        part != Owner && equipment.Grade < EquipmentGrade.Excellent && part.TryGet<IAssemblyPart>(out _) && EquipmentWork.IsAllowed(Owner, part);
    public bool TryDrop(IGameItem part)
    {
        if (!AcceptsDrop(part)) return false;
        Owner.Runtime?.RequireMainThread();
        int chance = Math.Min(100, accumulated + chancePerPart);
        if (GameplayRandom.Current.Next(100) < chance) { equipment.Grade++; accumulated = 0; }
        else accumulated = chance;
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

internal class Equipment : ItemComponent, IEquipmentGrade, IItemStateComponent, Trading.ITradePriceSource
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
    internal Equipment(EquipmentGrade grade) => this.grade = grade;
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

internal sealed class MeleeEquipment : Equipment, IPrintedProduct
{
    internal MeleeEquipment() : base(EquipmentGrade.Good) { }
    public void FinishPrint(int quality)
    {
        long score = (long)quality + GameplayRandom.Current.Next(20, 31);
        Grade = score < 25 ? EquipmentGrade.Poor : score < 60 ? EquipmentGrade.Fair :
            score < 90 ? EquipmentGrade.Good : EquipmentGrade.Excellent;
    }
}

public enum EquipmentRating { Firepower, Style, Reliability, Recoil, Ergonomics, Accuracy }
public interface IEquipmentRatings : IItemComponent { int Rating(EquipmentRating stat); SuppressionLevel Suppression { get; } }

internal sealed class RatedEquipment : Equipment, IFrameProduct, IPrintedProduct
{
    internal RatedEquipment(EquipmentGrade grade) : base(grade) { }
    internal int QualityBonus => PrintQuality.GetValueOrDefault();

    public void Assemble(EquipmentGrade grade, int? printQuality)
    { PrintQuality = printQuality; Grade = printQuality.HasValue ? EquipmentGrade.New : grade; MarkDataChanged(); }
    public void FinishPrint(int quality) { PrintQuality = quality; MarkDataChanged(); }
}

internal sealed class EquipmentRatings : IEquipmentRatings, IItemInfoProvider
{
    private readonly RatedEquipment equipment;
    private readonly int[] ratings;
    private readonly EquipmentSockets sockets;
    private readonly EquipmentStatTexts statTexts;

    internal EquipmentRatings(RatedEquipment equipment, int[] ratings, EquipmentSockets sockets, EquipmentStatTexts statTexts)
    {
        this.equipment = equipment;
        this.ratings = ratings;
        this.sockets = sockets;
        this.statTexts = statTexts ?? EquipmentStatTexts.CreateFallback();
    }
    public SuppressionLevel Suppression => sockets?.Suppression ?? SuppressionLevel.None;
    public int Rating(EquipmentRating stat)
    {
        long printed = ratings[(int)stat] * (100L + equipment.QualityBonus) / 100;
        long percent = 0, flat = 0;
        sockets?.Modifiers(stat, out percent, out flat);
        decimal adjusted = decimal.Truncate((decimal)printed * (100 + ((int)equipment.Grade - 2) * 15 + percent) / 100) + flat;
        return (int)Math.Clamp(adjusted, int.MinValue, int.MaxValue);
    }

    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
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

internal sealed class EquipmentFrame : Equipment, IItemDropTarget, IPrintedProduct
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly ResourceId product;
    private readonly IItemFactory factory;
    internal EquipmentFrame(ResourceId product, IItemFactory factory) : base(EquipmentGrade.New)
    {
        this.product = product;
        this.factory = factory;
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
            if (item.Shape.Flip is { } flip) flip.Flipped = Owner.Shape.Flip?.Flipped == true;
            placed = Owner.TryReplaceWith(item);
            if (!placed) return false;
            try { part.Destroy(); } finally { Owner.Destroy(); }
            return true;
        }
        finally { if (!placed && !item.IsHeld()) item.Destroy(); }
    }
}
