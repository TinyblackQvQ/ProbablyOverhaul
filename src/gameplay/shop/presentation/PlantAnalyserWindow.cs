using System;
using System.Globalization;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using TMPro;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class PlantAnalyserWindow : ItemToolSheet, Runtime.IUpdatable
{
    private int version;
    private double refreshIn;
    private IItemHydroponicSeed seed;
    internal PlantAnalyserWindow(IGameItem target) : base(target) { }
    protected override ShopPanelArtwork Artwork(ShopViewResources resources) => resources.PlantAnalyser;
    protected override void Draw()
    {
        seed = target.Get<IItemHydroponicSeed>();
        scene.Audio.Channel<Audio.EffectsChannel>().Play(WaterScannerWindow.ScanSound);
        Refresh();
    }
    public void OnUpdate(double elapsed)
    {
        refreshIn -= elapsed;
        if (refreshIn <= 0 || target.Components.InformationVersion != version) Refresh();
    }
    private void Refresh()
    {
        var crop = seed.Crop;
        string Text(string key) => scene.Session.Text("Mechanic", "mech_seed_" + key);
        void Line(string slot, string key, params object[] values) =>
            Slot(slot).GetComponent<TMP_Text>().text = string.Format(CultureInfo.CurrentCulture, Text(key), values);
        Slot("title").GetComponent<TMP_Text>().text = target.DisplayName;
        Line("range", "nutriment_range", Math.Max(0, crop.NutrientLevel - crop.NutrientRange) / 100.0,
            ((long)crop.NutrientLevel + crop.NutrientRange) / 100.0);
        Line("nutrients", "nutrient_use", crop.MineralUsePerStep / 1000.0);
        Line("water", "water_usage", crop.WaterPerNight / 1000);
        string sensitivity = (crop.ContaminantEffect * crop.ContaminantSensitivity) switch {
            0 => "immune", 1 => "average", >= 1.5 => "very_sensitive", > 1.25 => "sensitive",
            > 1 => "slightly_sensitive", <= .5 => "very_resistant", < .75 => "resistant", _ => "slightly_resistant" };
        Line("sensitivity", "contaminant", Text("sensitivity_" + sensitivity));
        Slot("gauge").gameObject.SetActive(seed.IsGrowing);
        var fill = Slot("fill").GetComponent<Image>();
        fill.gameObject.SetActive(seed.IsGrowing);
        if (seed.IsGrowing)
        {
            Line("health", "growth_score", seed.HealthPoints / 100.0);
            fill.fillAmount = Math.Clamp(seed.HealthPoints / 10000f, 0, 1);
        }
        else Slot("health").GetComponent<TMP_Text>().text = "";
        version = target.Components.InformationVersion;
        refreshIn = 1;
    }
}
