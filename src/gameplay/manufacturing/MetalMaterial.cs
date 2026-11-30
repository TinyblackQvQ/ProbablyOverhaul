using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Manufacturing;

public enum MetalPurity { VeryLow, Low, Fair, High, VeryHigh, Perfect }

/// <summary>Physical purity of this piece of metal. Each consuming machine defines its own conversion.</summary>
public interface IMetalMaterial : IItemComponent
{
    MetalPurity Purity { get; set; }
}

public sealed class MetalMaterial : ItemComponent, IMetalMaterial, IItemStateComponent
{
    private MetalPurity purity = MetalPurity.Fair;
    public MetalPurity Purity
    {
        get => purity;
        set
        {
            Owner?.Runtime?.RequireMainThread();
            if ((uint)value > (uint)MetalPurity.Perfect) throw new ArgumentOutOfRangeException(nameof(value));
            if (purity == value) return;
            purity = value;
            MarkDataChanged();
        }
    }

    public string StateKey => "ps::component/metal_material";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["purity"] = (int)purity };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["purity"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid metal purity.");
        Purity = (MetalPurity)(int)data["purity"];
    }
}

/// <summary>The stock ingot's valuation and read-only tooltip both use the material installed on this instance.</summary>
internal sealed class IngotValue : ItemComponent, IItemUnitValue, IItemInfoProvider
{
    private static readonly int[] modifiers = { -25, -15, 0, 25, 50, 200 };
    private readonly TextRef title;
    private readonly TextRef[] grades;
    private IMetalMaterial material;

    internal IngotValue(TextRef title, TextRef[] grades) { this.title = title; this.grades = grades; }
    private IMetalMaterial Material => material ??= Owner.Get<IMetalMaterial>();
    public long UnitValue => (long)Math.Clamp(decimal.Round(Owner.Definition.DefaultUnitValue *
        (100m + modifiers[(int)Material.Purity]) / 100m), 0, long.MaxValue);
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output) =>
        output.Add(new ItemInfoEntry(grades[(int)Material.Purity].Value, title.Value));
}
