using ProbablyOverhaul.Gameplay;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Agriculture;

public interface IBloomberryFruit : IWineIngredient
{
    int VisualVariant { get; }
    void SetGrade(int condition, int visualVariant);
}

internal sealed class BloomberryFruit : WineIngredient, IBloomberryFruit
{
    public int VisualVariant { get; private set; }
    internal BloomberryFruit() : base(1) { }

    public void SetGrade(int condition, int visualVariant)
    {
        Owner?.Runtime?.RequireMainThread();
        if (condition is not (-2 or -1 or 1 or 2)) throw new ArgumentOutOfRangeException(nameof(condition));
        if ((uint)visualVariant > 2) throw new ArgumentOutOfRangeException(nameof(visualVariant));
        Condition = condition;
        VisualVariant = visualVariant;
        MarkDataChanged();
    }

    public override JObject SaveData() => new JObject { ["condition"] = Condition, ["visualVariant"] = VisualVariant };
    public override void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion != SchemaVersion || data?["condition"]?.Type != JTokenType.Integer ||
            (data["visualVariant"] != null && data["visualVariant"].Type != JTokenType.Integer))
            throw new ArgumentException("Invalid bloomberry state.", nameof(data));
        SetGrade(data.Value<int>("condition"), data.Value<int?>("visualVariant") ?? 0);
    }

    internal static void InitializeStock(IGameItem item)
    {
        var random = GameplayRandom.Current;
        int roll = random.Next(-2, 2);
        item.Get<IBloomberryFruit>().SetGrade(roll >= 0 ? roll + 1 : roll, random.Next(3));
    }

    internal static void GradeHarvest(IGameItem item, int health)
    {
        var random = GameplayRandom.Current;
        int roll = random.Next(100);
        int condition = health switch
        {
            <= 25 => roll < 55 ? -2 : -1,
            <= 55 => roll < 25 ? -2 : roll < 70 ? -1 : 1,
            <= 85 => roll < 25 ? -1 : roll < 70 ? 1 : 2,
            _ => roll < 40 ? 1 : 2
        };
        item.Get<IBloomberryFruit>().SetGrade(condition, condition == -1 ? random.Next(3) : 0);
    }
}
