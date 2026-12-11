using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;

namespace ChemistryGuide;

public sealed class ChemistryGuideMod : ContentMod
{
    public ChemistryGuideMod() : base(ChemIds.Source) { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Chemicals, ChemicalPhaseAndEffects.Register);
        plan.OnRegister(BuiltInFlows.WaterTreatments, rules =>
        {
            var rule = QuickWaterTreatment.Register(rules);
            CustomCartridgeStep.Override(rules, rule);
        });
        plan.OnRegister(FinishingRecipe.Definitions, recipes => FinishingRecipeExample.Register(recipes, Source));
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            QuickBottle.Register(items);
            RawBeaker.Register(items);
            QuickBlendable.Register(items);
            QuickCartridge.Register(items);
            RegisterRecoveryModule.Register(items);
        });
        plan.OnRegister(BuiltInFlows.ChemicalRecipes, recipes =>
        {
            QuickRecipeFormula.Register(recipes);
            QuickRecipeCallback.Register(recipes);
        });
        ExtendPurifier.Attach(plan);
    }
}
