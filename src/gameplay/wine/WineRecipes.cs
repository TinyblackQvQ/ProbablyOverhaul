using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

public static class WineRecipes
{
    public static readonly ResourceId Berry = ResourceId.Parse("ps::item/wine_berry");
    public static readonly ResourceId IllegalYeast = ResourceId.Parse("ps::item/wine_yeast_red");
    public static readonly ResourceId OrdinaryRecipe = ResourceId.Parse("ps::wine_recipe/vanilla");
    public static readonly ResourceId CounterfeitRecipe = ResourceId.Parse("ps::wine_recipe/counterfeit");
    public static readonly ResourceId Bloomberry = ResourceId.Parse("ps::wine/bloomberry");
    public static readonly ResourceId Gloomberry = ResourceId.Parse("ps::wine/gloomberry");
    private static readonly ResourceId Water = ResourceId.Parse("ps::chemical/water");

    public static void RegisterRecipes(WineRecipeWriter context)
    {
        context.Register(new WineRecipe(CounterfeitRecipe, 0, Array.Empty<ResourceId>(), input => Resolve(input, true)));
        context.Register(new WineRecipe(OrdinaryRecipe, 0xffff, Array.Empty<ResourceId>(), input => Resolve(input, false)));
    }

    public static WineBottleDefinition CreateBottle(ResourceId id, ShapeGrid shape, ContentContext context, Action<IGameItem, IWineBottle> stageCategories = null)
    {
        var recipes = context.WineRecipes;
        return new WineBottleDefinition(id, shape, context.Chemistry, recipes, 750_000, 6, 2, 12,
            item => item.TryGet<IWineIngredient>(out _) || item.TryGet<IWineYeast>(out _) ||
                recipes.IsRequiredIngredient(item.Definition.Id), new WineLiquid(context.Chemicals).Create, stageCategories)
        {
            AlcoholSubstance = context.Chemicals.Get(new ResourceId(ResourceId.VanillaSource, "chemical", "alcohol"))
        };
    }

    private static (WineStartResult, WineBatch) Resolve(WineRecipeInput input, bool counterfeit)
    {
        var result = TryEvaluateVanilla(input, counterfeit, out var rules);
        if (result != WineStartResult.Started) return (result, null);
        return (WineStartResult.Started, new WineBatch(counterfeit ? Gloomberry : Bloomberry, rules, DefaultIngredientUse));
    }

    public static WineStartResult TryEvaluateVanilla(WineRecipeInput input, bool counterfeit, out WineFermentation fermentation)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));
        fermentation = null;
        int berries = 0, power = 1;
        long score = 0;
        bool hasYeast = false, hasIllegalYeast = false;
        foreach (var item in input.Ingredients)
        {
            if (item.TryGet<IWineIngredient>(out var berry))
            {
                int value = berry.Condition;
                score += value < 0 ? value + 1 : value;
                berries++;
            }
            if (item.TryGet<IWineYeast>(out var yeast))
            {
                power = yeast.Power;
                hasYeast = true;
                hasIllegalYeast |= yeast.Counterfeit;
            }
        }
        if (counterfeit ? !hasIllegalYeast : berries == 0) return WineStartResult.MissingIngredients;
        if (input.Volume < 749_000) return WineStartResult.InsufficientLiquid;
        if (!input.Chemicals.TryGet(Water, out var water))
            throw new InvalidOperationException("Fermentation requires " + Water.FullId);

        int purity = (int)(10_000L * input.GetAmount(water) / input.Volume);
        score += (berries >= 2 ? 1 : 0) + (hasYeast ? 1 : 0) + EvaluateWaterScore(purity);
        fermentation = CreateVanillaFermentation(counterfeit, checked((int)score), power);
        return WineStartResult.Started;
    }

    public static WineIngredientUse DefaultIngredientUse(IGameItem item)
    {
        if (item.TryGet<IWineYeast>(out var yeast))
            return yeast.Reusable ? WineIngredientUse.Return : WineIngredientUse.Consume;
        return item.TryGet<IWineIngredient>(out _) ? WineIngredientUse.Consume : WineIngredientUse.Keep;
    }

    public static int EvaluateWaterScore(int purityPerTenThousand) =>
        purityPerTenThousand >= 9900 ? 1 : purityPerTenThousand >= 9800 ? 0 : purityPerTenThousand >= 9600 ? -1 : purityPerTenThousand >= 9000 ? -2 : -3;

    public static WineFermentation CreateVanillaFermentation(bool counterfeit, int score, int power)
    {
        int finishedScore = counterfeit ? 3 : score;
        int tier = finishedScore >= 6 ? 5 : finishedScore == 5 ? 4 : finishedScore >= 3 ? 3 : Math.Max(0, finishedScore);
        return new WineFermentation(4, power, score, finishedScore, tier, counterfeit ? 6 : tier == 0 ? 0 : 4 + tier,
            counterfeit ? 44 : 100, counterfeit ? (int?)null : 3,
            !counterfeit && tier == 0 ? 15 : (int?)null, counterfeit);
    }
}
