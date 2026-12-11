using ProbablyOverhaul.Resources;

namespace ChemistryGuide;

#region chem-ids
public static class ChemIds
{
    public const string Source = "chemguide";

    public static readonly ResourceId HerbalSap = new(Source, "chemical", "herbal_sap");
    public static readonly ResourceId HerbalVapor = new(Source, "chemical", "herbal_vapor");
    public static readonly ResourceId HerbalResin = new(Source, "chemical", "herbal_resin");

    public static readonly ResourceId SampleFlask = new(Source, "item", "sample_flask");
    public static readonly ResourceId RawBeaker = new(Source, "item", "raw_beaker");
    public static readonly ResourceId DriedHerb = new(Source, "item", "dried_herb");
    public static readonly ResourceId HerbalCapsule = new(Source, "item", "herbal_capsule");
    public static readonly ResourceId HerbalCapsuleSprite = new(Source, "sprite", "items/herbal_capsule");

    public static readonly ResourceId SapConcentrate = new(Source, "chemical_recipe", "sap_concentrate");
    public static readonly ResourceId ResinSynthesis = new(Source, "chemical_recipe", "resin_synthesis");
    public static readonly ResourceId HerbalCapsuleRecipe = new(Source, "finishing_recipe", "herbal_capsule");

    public static readonly ResourceId HerbalSapTreatment = new(Source, "water_treatment", "herbal_sap");
    public static readonly ResourceId FineCarbonFilter = new(Source, "item", "fine_carbon_filter");
    public static readonly ResourceId SapRecoveryModule = new(Source, "item", "sap_recovery_module");

    public static readonly ResourceId Water = new("ps", "chemical", "water");
    public static readonly ResourceId Alcohol = new("ps", "chemical", "alcohol");
}
#endregion
