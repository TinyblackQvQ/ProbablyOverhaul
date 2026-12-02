using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

public enum ProduceSize { Small, Normal, Large, Huge }
public interface ISizedProduce : IItemComponent { void SetSize(ProduceSize size); }
public interface IMealCap : IItemComponent { void MakeEdible(); }

internal sealed class ProduceForm
{
    internal readonly ShopSpriteReference Art;
    internal readonly ShapeGrid Shape;
    internal readonly I18n.TextRef Name;
    internal readonly int Price;
    internal readonly int? Calories;
    internal readonly GameLiquid Composition;
    internal readonly Chemical Infusion, ConvertTo;
    internal ProduceForm(string sprite, int width, int height, I18n.TextRef name, int price, int? calories, GameLiquid composition, Chemical infusion = null, Chemical convertTo = null)
    {
        Art = new ShopSpriteReference("Items/items_hydroponic_plant", sprite);
        Shape = ShapeGrid.Rectangle(width, height);
        Name = name; Price = price; Calories = calories; Composition = composition; Infusion = infusion; ConvertTo = convertTo;
    }
}

// Forms are shared definitions. Only the selected form and rotation travel with a harvested item.
internal sealed class CropProduce : ItemComponent, ISizedProduce, IItemSpriteVariant, IDynamicItemShape, IItemUnitValue
{
    private readonly ProduceForm[] forms;
    private int form, rotation;
    private readonly Action<IGameItem, int> applyCategories;
    internal CropProduce(ProduceForm[] forms, int defaultForm, Action<IGameItem, int> applyCategories)
    { this.forms = forms; form = defaultForm; this.applyCategories = applyCategories; }
    internal string Name => forms[form].Name.Value;
    public ShopSpriteReference Art => forms[form].Art;
    public IItemFlip Flip => null;
    public ShapeGrid Grid => forms[form].Shape;
    public int Rotation { get => rotation; set { ShapeGrid.ValidateRotation(value); rotation = value; } }
    public long UnitValue => forms[form].Price;
    internal ProduceForm Current => forms[form];
    internal bool IsEdibleCap => applyCategories != null && form >= 3;
    public void SetSize(ProduceSize size) => Select((int)size + (applyCategories != null && form >= 3 ? 3 : 0));
    internal void MakeEdible() { if (form < 3) Select(form + 3); }
    private void Select(int index, bool harvesting = true)
    {
        Owner?.Runtime?.RequireMainThread();
        if ((uint)index >= forms.Length) throw new ArgumentOutOfRangeException(nameof(index));
        if (Owner.Components.InventoryHolder != null && index != form)
            throw new InvalidOperationException("A placed harvest cannot change its footprint.");
        form = index;
        if (harvesting) applyCategories?.Invoke(Owner, index);
        MarkDataChanged();
    }
    public string StateKey => "probablystolen::component/crop_produce";
    public int SchemaVersion => 1;
    public JObject SaveData() => new JObject { ["form"] = form, ["rotation"] = rotation };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["form"]?.Type != JTokenType.Integer || data["rotation"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid harvest form.");
        ShapeGrid.ValidateRotation((int)data["rotation"]);
        Select((int)data["form"], false); Rotation = (int)data["rotation"];
    }
}

internal sealed class MealCap : IMealCap
{
    private readonly CropProduce produce;
    internal MealCap(CropProduce produce) => this.produce = produce;
    public void MakeEdible() => produce.MakeEdible();
}
