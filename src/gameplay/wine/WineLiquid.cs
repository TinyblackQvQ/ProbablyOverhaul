using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

/// <summary>The liquid a standard 750 mL batch yields, including the impurities in its grade-two water.</summary>
internal sealed class WineLiquid
{
    private readonly Chemical water, alcohol, extract, organic, microbe, sediment, contaminant, mineral, metal;

    internal WineLiquid(ChemicalCatalog catalog)
    {
        Chemical Get(string id) => catalog.Get(new ResourceId(ResourceId.VanillaSource, "chemical", id));
        water = Get("water");
        alcohol = Get("alcohol");
        extract = Get("wine_extract");
        organic = Get("organic_waste");
        microbe = Get("microbe");
        sediment = Get("physical_contaminant");
        contaminant = Get("chemical_contaminant");
        mineral = Get("mineral");
        metal = Get("heavy_metal");
    }

    internal IItemLiquid Create(WineFermentation batch, double temperature)
    {
        const int volume = 750_000, ethanol = 150_000;
        int flavour = batch.IsCounterfeit ? 6000 : 3000 * Math.Min(5, batch.QualityTier);
        int addedContaminant = batch.IsCounterfeit ? 6000 : 0;
        int diluent = volume - ethanol - flavour - addedContaminant;
        var random = GameplayRandom.Current;
        int purity = 9800;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            double a = Math.Max(1e-9, random.NextDouble()), b = Math.Max(1e-9, random.NextDouble());
            int offset = (int)(-7.92 * (Math.Log(a) + Math.Log(b)));
            if (offset <= 99) { purity += offset; break; }
        }
        int pure = (int)(((long)diluent * purity + 9999) / 10000);
        int dirt = diluent - pure, tenth = dirt / 10, threeTenths = dirt * 30 / 100, fraction = dirt * 15 / 100;
        var sample = new GameLiquid(water.Catalog, temperature);
        sample.SetAmount(water, pure);
        sample.SetAmount(alcohol, ethanol);
        sample.SetAmount(extract, flavour);
        sample.SetAmount(microbe, tenth);
        sample.SetAmount(sediment, tenth);
        sample.SetAmount(contaminant, threeTenths + addedContaminant);
        sample.SetAmount(mineral, fraction);
        sample.SetAmount(metal, fraction);
        sample.SetAmount(organic, dirt - 2 * tenth - threeTenths - 2 * fraction);
        return sample;
    }
}
