using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Agriculture;

/// <summary>The equipped footprint can respond to a growth stage and optionally relocate in its enclosure.</summary>
public interface IAnimalGrowthShape : IItemShape
{
    int Stage { get; }
    ShapeGrid PreviewStage(int stage);
    /// <summary>Assign the previewed stage. The coordinating storage publishes the change.</summary>
    void CommitStage(int stage);
}

public sealed class AnimalShape : ItemComponent, IAnimalGrowthShape, IDynamicItemShape
{
    private readonly IReadOnlyList<ShapeGrid> stages;
    private int stage, rotation;
    public IItemFlip Flip => null;
    public ShapeGrid Grid => stages[stage];
    public int Rotation { get => rotation; set { ShapeGrid.ValidateRotation(value); rotation = value; } }
    public AnimalShape(IReadOnlyList<ShapeGrid> stages, int stage)
    {
        this.stages = stages ?? throw new ArgumentNullException(nameof(stages));
        if ((uint)stage >= stages.Count || stages[stage] == null) throw new ArgumentOutOfRangeException(nameof(stage));
        this.stage = stage;
    }
    public int Stage => stage;
    public ShapeGrid PreviewStage(int desiredStage) => (uint)desiredStage < stages.Count && stages[desiredStage] != null
        ? stages[desiredStage] : throw new ArgumentOutOfRangeException(nameof(desiredStage));
    public void CommitStage(int desiredStage) => stage = desiredStage;
    public string StateKey => "probablystolen::component/animal_shape";
    public int SchemaVersion => 1;
    public JObject SaveData() => new JObject { ["stage"] = stage, ["rotation"] = Rotation };
    public void ReadData(JObject data, int schemaVersion)
    {
        int value = data.Value<int>("stage");
        if (schemaVersion != 1 || (uint)value >= stages.Count || stages[value] == null) throw new ArgumentException("Invalid animal footprint.");
        Rotation = data.Value<int>("rotation"); stage = value;
    }
}
