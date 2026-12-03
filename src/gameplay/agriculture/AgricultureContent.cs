using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Agriculture;

internal static class AgricultureContent
{
    internal static void ConfigureGenetics(RegistrationPlan plan, ISpriteLayerSource liquidSprites)
    {
        plan.OnRegister(BuiltInFlows.Items, (w,results) => DnaManipulator.Register(w,results.Get(AgricultureFlows.PlantGenes)));
        plan.OnRegister(BuiltInFlows.Items, PlantAnalyser.Register);
        plan.OnRegister(BuiltInFlows.Items, GeneScanner.Register);
        PlantCanopy.RegisterStock(plan, liquidSprites);
    }

    internal static void ConfigureFarms(RegistrationPlan plan, ISpriteLayerSource liquidSprites)
    {
        HusbandryContent.Configure(plan);
        HydroponicRules.Configure(plan, liquidSprites);
        BloomberryContent.Configure(plan);
        CoffeeContent.Configure(plan);
        HydroreedContent.Configure(plan);
        FieldCrops.Configure(plan);
    }

}
