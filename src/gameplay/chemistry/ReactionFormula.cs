using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Registered volume-unit ratios, not molar stoichiometry. All arrays are private and pre-bound.</summary>
public sealed class ReactionFormula
{
    private readonly ChemicalCatalog catalog;
    private readonly Chemical[] entries;
    private readonly int[] inputIndices, required, affectedIndices;
    private readonly long[] deltas;
    private readonly double[] heatCoefficients;
    private readonly long volumeChange;
    public int MaximumBatchesPerRound { get; }
    public long EnergyMillijoulesPerBatch { get; }

    public ReactionFormula(ChemicalAmount[] inputs, ChemicalAmount[] outputs,
        int maximumBatchesPerRound = 1, long energyMillijoulesPerBatch = 0)
    {
        if (inputs == null || inputs.Length == 0) throw new ArgumentException("At least one consumed component is required.", nameof(inputs));
        if (maximumBatchesPerRound <= 0) throw new ArgumentOutOfRangeException(nameof(maximumBatchesPerRound));
        catalog = inputs[0].Chemical?.Catalog ?? throw new ArgumentException("Missing input chemical.", nameof(inputs));
        if (!catalog.IsReady) throw new InvalidOperationException("Publish chemical properties before defining formulas.");
        MaximumBatchesPerRound = maximumBatchesPerRound; EnergyMillijoulesPerBatch = energyMillijoulesPerBatch;
        var chemicals = new List<Chemical>(); var consumed = new List<int>(); var produced = new List<int>();
        Add(inputs, false); Add(outputs ?? Array.Empty<ChemicalAmount>(), true);
        var inputChemicals = new List<Chemical>(); var inputSlots = new List<int>(); var inputAmounts = new List<int>();
        affectedIndices = new int[chemicals.Count]; deltas = new long[chemicals.Count]; heatCoefficients = new double[chemicals.Count];
        for (int i = 0; i < chemicals.Count; i++)
        {
            var chemical = chemicals[i]; affectedIndices[i] = chemical.Index;
            if (consumed[i] > 0) { inputChemicals.Add(chemical); inputSlots.Add(chemical.Index); inputAmounts.Add(consumed[i]); }
            long delta = (long)produced[i] - consumed[i]; deltas[i] = delta;
            volumeChange += delta; heatCoefficients[i] = chemical.VolumetricHeatCapacity;
        }
        entries = inputChemicals.ToArray(); inputIndices = inputSlots.ToArray(); required = inputAmounts.ToArray();

        void Add(ChemicalAmount[] values, bool output)
        {
            foreach (var value in values)
            {
                if (!catalog.Contains(value.Chemical) || value.Amount <= 0) throw new ArgumentException("Formula coefficients require positive amounts in one catalog.");
                int index = chemicals.IndexOf(value.Chemical); // setup only; no runtime lookup
                if (index < 0) { index = chemicals.Count; chemicals.Add(value.Chemical); consumed.Add(0); produced.Add(0); }
                if (output) produced[index] = checked(produced[index] + value.Amount);
                else consumed[index] = checked(consumed[index] + value.Amount);
            }
        }
    }
    public ChemicalRecipe ToRecipe(ResourceId id, int order, ChemicalRecipeEntryTemperature? temperature = null) =>
        new ChemicalRecipe(id, order, entries, Run, temperature);
    private void Run(LiquidReaction reaction) => Apply(reaction);
    public int Apply(LiquidReaction reaction)
    {
        if (reaction == null || !ReferenceEquals(reaction.Contents.Catalog, catalog)) throw new ArgumentException("Wrong formula catalog.", nameof(reaction));
        var sample = reaction.Contents; int batches = MaximumBatchesPerRound;
        for (int i = 0; i < inputIndices.Length; i++) batches = Math.Min(batches, sample.AmountAt(inputIndices[i]) / required[i]);
        if (batches == 0) return 0;
        bool changed = false;
        var capacitySum = sample.ThermalState.HeatCapacity;
        for (int i = 0; i < affectedIndices.Length; i++)
        {
            GameLiquid.CheckedAmount(checked(sample.AmountAt(affectedIndices[i]) + deltas[i] * batches));
            capacitySum = capacitySum.Add(deltas[i] * batches * heatCoefficients[i]);
            if (deltas[i] != 0) changed = true;
        }
        long volume = checked(sample.Volume + volumeChange * batches);
        var capacity = LiquidThermodynamics.CapacityForVolume(capacitySum, volume);
        var state = LiquidThermodynamics.AtTemperature(capacity, sample.Temperature);
        if (EnergyMillijoulesPerBatch != 0)
            state = LiquidThermodynamics.AtEnergy(capacity, checked(state.EnergyMillijoules + EnergyMillijoulesPerBatch * batches), sample.Temperature);
        if (changed || !sample.ThermalState.SameAs(state))
        {
            // Every amount/energy has been validated; no mutation or allocation during preflight.
            for (int i = 0; i < affectedIndices.Length; i++)
                sample.WriteAmount(affectedIndices[i], (int)(sample.AmountAt(affectedIndices[i]) + deltas[i] * batches));
            sample.WriteSummary(volume, state); reaction.MarkChanged();
        }
        return batches;
    }
}
