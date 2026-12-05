using ProbablyOverhaul.Content;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Agriculture;

internal static class AgricultureContent
{
    internal static void ConfigureGenetics(RegistrationPlan plan, ISpriteLayerSource liquidSprites)
    {
        ModuleStatReader.Register<IPlantDnaModule>(plan, new("ps", "module_stat_reader", "plant_dna"),
            static module => module.Contribution, priority: 30);
        plan.OnRegister(BuiltInFlows.Items, (w,results) => DnaManipulator.Register(w,results.Get(AgricultureFlows.PlantGenes)));
        plan.OnRegister(BuiltInFlows.Items, PlantAnalyser.Register);
        plan.OnRegister(BuiltInFlows.Items, GeneScanner.Register);
        PlantCanopy.RegisterStock(plan, liquidSprites);
    }

    internal static void ConfigureFarms(RegistrationPlan plan, ISpriteLayerSource liquidSprites)
    {
        ModuleStatReader.Register<IHydroponicModule>(plan, new("ps", "module_stat_reader", "hydroponic"),
            static module => new((module as IHydroponicPerformanceModule)?.PerformancePercent ?? 0, module.EfficiencyPercent, 0), priority: 70);
        HusbandryContent.Configure(plan);
        Machines.RasWaterCycle.Configure(plan);
        HydroponicRules.Configure(plan, liquidSprites);
        BloomberryContent.Configure(plan);
        CoffeeContent.Configure(plan);
        HydroreedContent.Configure(plan);
        FieldCrops.Configure(plan);
    }

}
