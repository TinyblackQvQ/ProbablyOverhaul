using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Chemistry;

// The holder schedules an active sample at most once per reaction interval. Stock recipes inspect
// bound constituents without allocations. Boiling visits only the volatile definitions (three in REV13).
internal static class MixtureReactions
{
    internal static void Register(ChemicalRecipeWriter writer)
    {
        Chemical Get(string id) => writer.Chemicals.Get(new ResourceId(ResourceId.VanillaSource, "chemical", id));
        var water = Get("water");
        var alcohol = Get("alcohol");
        var plant = Get("plant_matter");
        var dream = Get("dream_cap_extract");
        var nightmare = Get("nightmare_extract");
        var dreamMush = Get("dream_cap_mush");
        var nightmareMush = Get("nightmare_cap_mush");
        var reducer = Get("reducing_agent");
        var binder = Get("lipobond_agent");
        var debris = Get("debris");
        var stabilizer = Get("stabilizing_agent");
        var nomore = Get("nomore");
        var acid = Get("acid");
        var alkali = Get("base");
        var fat = Get("fat");
        var fanta = Get("fanta");
        var methylol = Get("methylol");
        var chlorine = Get("chlorine");
        var contaminant = Get("chemical_contaminant");
        var microbes = Get("microbe");
        writer.Chemicals.TryGet(new ResourceId(ResourceId.VanillaSource, "chemical", "catalytic_culture"), out var catalyticCulture);

        void Extract(string id, int order, Chemical mush, Chemical extract)
        {
            writer.RegisterChemicalRecipe(id, order, new[] { mush, alcohol }, sample =>
            {
                int available = sample.GetAmount(mush);
                int used = Math.Min(available, Math.Max(2000, (int)Math.Round(available * .1)));
                double yield = .5 * Math.Min(1, sample.GetAmount(alcohol) / (5.0 * available));
                int produced = (int)Math.Round(used * yield);
                sample.TryConvert(mush, used, extract, produced);
                sample.AddAmount(plant, used - produced);
            }, AtLeast(40));
        }
        Extract("dream_cap_mush_reaction", 30, dreamMush, dream);
        Extract("nightmare_cap_mush_reaction", 40, nightmareMush, nightmare);
        writer.RegisterChemicalRecipe("nomore_reaction", 70, new[] { dream, reducer, binder }, sample =>
        {
            if (sample.Temperature > 55 || (long)sample.GetAmount(alcohol) * 10 > sample.Volume) return;
            int available = Math.Min(sample.GetAmount(dream), sample.GetAmount(reducer));
            double rate = (sample.Temperature >= 50 ? .1 : .05) * Math.Min(1, sample.GetAmount(binder) * 4.0 / sample.GetAmount(dream));
            int used = Math.Max(Math.Min(100, available), (int)Math.Round(available * rate));
            int produced = (int)Math.Round(used * .6);
            sample.TryConvert(dream, used, nomore, produced);
            sample.TryConsume(reducer, used);
            sample.AddAmount(debris, used - produced);
        }, AtLeast(45));

        void Degrade(string id, int order, Chemical substance, int onset, int lowRange, bool leavesResidue)
        {
            writer.RegisterChemicalRecipe(id, order, new[] { substance }, sample =>
            {
                double t = sample.Temperature;
                double rate = t < 70 ? .1 * ((t - onset) / lowRange) :
                    t < 100 ? .1 + .8 * ((t - 70) / 30) : .9 + .1 * Math.Min(1, (t - 100) / 20);
                int used = (int)(sample.GetAmount(substance) * rate);
                if (leavesResidue) sample.TryConvert(substance, used, plant, used);
                else sample.TryConsume(substance, used);
            }, AtLeast(onset));
        }
        Degrade("dream_cap_extract_degradation", 80, dream, 60, 10, false);
        Degrade("dream_cap_mush_degradation", 90, dreamMush, 50, 10, true);
        Degrade("nightmare_extract_degradation", 100, nightmare, 50, 2, false);
        Degrade("nightmare_mush_degradation", 110, nightmareMush, 50, 10, true);

        writer.RegisterChemicalRecipe("stabilizing_agent_sedimentation", 140, new[] { stabilizer }, sample =>
        {
            int a = sample.GetAmount(acid), b = sample.GetAmount(alkali);
            int available = (int)Math.Min((long)a + b, sample.GetAmount(stabilizer));
            int used = Math.Min(available, Math.Max(1000, available / 5));
            sample.TryConvert(stabilizer, used, debris, used);
            sample.TryConsume(acid, Math.Min(a, Math.Max(100, a / 20)));
            sample.TryConsume(alkali, Math.Min(b, Math.Max(100, b / 20)));
        });
        writer.RegisterChemicalRecipe("lipobond_sedimentation", 160, new[] { binder, fat }, sample =>
        {
            int available = (int)Math.Min(sample.GetAmount(fat), (long)sample.GetAmount(binder) * 8);
            int used = Math.Min(available, Math.Max(1000, available / 5));
            sample.TryConvert(fat, used, debris, used);
            sample.TryConvert(binder, used / 8, debris, used / 8);
        });
        writer.RegisterChemicalRecipe("fanta_heat", 180, new[] { fanta }, sample =>
            sample.SetAmount(fanta, (int)(sample.GetAmount(fanta) * .98)), AtLeast(130));
        writer.RegisterChemicalRecipe("methylol_heat", 190, new[] { methylol, reducer }, sample =>
        {
            if (sample.Temperature >= 130) return;
            int available = Math.Min(sample.GetAmount(methylol) - sample.GetAmount(stabilizer), sample.GetAmount(reducer));
            if (available <= 0) return;
            int used = Math.Min(available, Math.Max(1000, (int)(available * (sample.Temperature < 120 ? .025 : .15))));
            sample.TryConvert(methylol, used, fanta, (int)Math.Round(used * .1));
            sample.TryConsume(reducer, (int)Math.Round(used * .75));
        }, AtLeast(110));
        writer.RegisterChemicalRecipe("chlorine", 200, new[] { chlorine, water }, sample =>
        {
            int initial = sample.GetAmount(chlorine);
            int dose = Math.Min(initial, 15000);
            int budget = (int)(dose * 5.1);
            int currentContaminant = sample.GetAmount(contaminant);
            int currentMicrobes = sample.GetAmount(microbes);
            // Exclude chlorine from the volume denominator so consuming chlorine does not leave residual contaminants above 0.7%.
            long baseVolume = Math.Max(0L, sample.Volume - initial);
            long otherVolume = Math.Max(0L, baseVolume - currentContaminant - currentMicrobes);
            long steadyFloor = otherVolume * 7L / 993L;
            long floor = Math.Max(0L, currentContaminant - steadyFloor) + currentMicrobes <= budget
                ? steadyFloor
                : (long)(Math.Max(0L, baseVolume - budget) * .007);
            int removed = (int)Math.Clamp(currentContaminant - floor, 0L, budget);
            sample.TryConsume(contaminant, removed);
            int microbesRemoved = Math.Min(currentMicrobes, budget - removed);
            sample.TryConsume(microbes, microbesRemoved);
            if (catalyticCulture != null && sample.Contents.Catalog.Contains(catalyticCulture))
            {
                int cultureRemaining = budget - removed - microbesRemoved;
                if (cultureRemaining > 0)
                    sample.TryConsume(catalyticCulture, Math.Min(sample.GetAmount(catalyticCulture), cultureRemaining));
            }
            int left = initial - dose;
            sample.SetAmount(chlorine, Math.Max(0, left - Math.Max(1000, left / 5)));
        });

        var scheduler = writer.Chemistry;
        writer.RegisterChemicalRecipe("boiling", 210, Array.Empty<Chemical>(), sample =>
        {
            if (scheduler.UseVanillaBoiling)
            {
                var volatiles = sample.Contents.Catalog.VolatileChemicals;
                for (int i = 0; i < volatiles.Length; i++)
                {
                    var chem = volatiles[i];
                    if (chem.BoilingProduct != null || !chem.DisappearOnBoiling) continue;
                    if (sample.Temperature <= chem.BoilingPoint.Value) continue;
                    int avail = sample.GetAmount(chem);
                    if (avail <= 0) continue;
                    int consume = Math.Min(avail, Math.Max(100, (int)((double)avail * 0.02)));
                    if (sample.TryConsume(chem, consume))
                        sample.RecordPhaseChange(new LiquidPhaseChangeEvent(LiquidPhaseTransition.Boil, chem, consume, null, 0, sample.Temperature));
                }
                LiquidThermodynamics.SettleSuperheatedBoiling(sample, explicitProductsOnly: true);
                return;
            }
            LiquidThermodynamics.SettleSuperheatedBoiling(sample);
        });
    }

    private static ChemicalRecipeEntryTemperature AtLeast(double temperature) => new(NumberRelation.MoreOrEqual, temperature);
}
