using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace AgricultureGuide;

public static class RegisterWineRecipe
{
    private static readonly ResourceId HoneyId = new("agriguide", "item", "wild_honey");
    private static readonly ResourceId MeadId = new("agriguide", "wine", "amber_mead");

    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.WineRecipes, recipes =>
        {
            recipes.RegisterWineRecipe("amber_mead", order: 100, matches: new[] { HoneyId }, resolve: input =>
            {
                var status = WineRecipes.TryEvaluateVanilla(input, counterfeit: false, out var baseFerm);
                if (status != WineStartResult.Started) return (status, null);

                var boosted = baseFerm.With(finishedScore: baseFerm.FinishedScore + 1, baseValue: 130);
                return (WineStartResult.Started, new WineBatch(MeadId, boosted, WineRecipes.DefaultIngredientUse));
            });
        });
    }
}
