using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

internal sealed class ClosedPen : ProbablyOverhaul.Items.ISlotStorageOwner, ProbablyOverhaul.Items.IItemSlotTransfer
{
    public int Attempts { get; private set; }
    public ProbablyOverhaul.Items.ISlotBase GetSlot(int index) => null;
    public bool TryPutItem(ProbablyOverhaul.Items.IGameItem item, int index, int? rotation = null, string side = null)
    { Attempts++; return false; }
    public bool TryExportItem(int index, out ProbablyOverhaul.Items.IGameItem item, string side = null)
    { item = null; return false; }
}

internal sealed class TestResident : IAquaticStock
{
    public FishForm Form => FishForm.Fish;
    public bool Dead => false;
    public int GeneratedPower => 0;
    public AquaticWaterLoad WaterLoad => new(0, 0, 20);
    internal int Stage { get; private set; }
    public void OnPowerLoss()
    {
        if (Stage != 0) throw new InvalidOperationException("Unexpected extra power loss.");
        Stage++;
    }
    public void ApplyWaterConditions(float waterRatio, float wastePercent, bool powered)
    {
        if (Stage != 1 || powered || waterRatio != 0 || wastePercent != 0) throw new InvalidOperationException("Unexpected tank conditions.");
        Stage++;
    }
}

internal sealed class TestBreeder : ILivestockBreeder
{
    public ResourceId Species => Rat.RatSpecies;
    public bool Female => true;
    public float Fertility => 100;
    public bool CanMate => Sire == null && RemainingMatings > 0;
    public int RemainingMatings { get; private set; } = 1;
    internal IComponentHost Sire { get; private set; }
    public void Conceive(IComponentHost sire) => Sire = sire;
    public void RecordMating() => RemainingMatings--;
}
