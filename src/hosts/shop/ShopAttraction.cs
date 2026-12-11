using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

public sealed class ShopAttraction : IComponent
{
    /// <summary>External additive contributions apply to this store's base draw before the trash penalty.</summary>
    public Components.IWritableBaseProperty<int> AttractionBase { get; } = new Components.ModifiableProperty<int>(250, static (a, b) => checked(a + b));
    /// <summary>Per-source adjustments applied after the shop's trash penalty.</summary>
    public Components.IModifiableProperty<int> AttractionAdjustment { get; } = new Components.ModifiableProperty<int>(0, static (a, b) => checked(a + b));
    public int GarbageLevel { get; internal set; }
    public int TrashPenalty => GarbageLevel <= 2 ? 0 : (int)(AttractionBase.Value * (GarbageLevel * .05));
    public int Attractiveness => (int)Math.Clamp((long)AttractionBase.Value - TrashPenalty + AttractionAdjustment.Value, int.MinValue, int.MaxValue);
    internal void Write(JObject data)
    {
        data["baseAttractiveness"] = AttractionBase.BaseValue;
        data["garbageLevel"] = GarbageLevel;
    }
    internal void Read(JObject data)
    {
        AttractionBase.SetBase((int)data["baseAttractiveness"]);
        GarbageLevel = Math.Clamp(data.Value<int>("garbageLevel"), 0, 10);
    }
}
