using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Content;

public sealed class WineRecipeWriter : ContentContext
{
    internal WineRecipeWriter(ContentContext context) : base(context) { }

    public void Register(WineRecipe recipe)
    {
        RequireActive();
        WineRecipes.RegisterRecipe(recipe);
        Record(recipe.Id, recipe.Id, "Handler");
    }
    public bool RemoveWineRecipe(ResourceId id)
    {
        RequireActive();
        if (!WineRecipes.RemoveRecipe(id)) return false;
        Record(id, id, "Handler");
        return true;
    }
    public WineRecipe RegisterWineRecipe(string id, int order, IEnumerable<ResourceId> matches,
        Func<WineRecipeInput, (WineStartResult Result, WineBatch Batch)> resolve)
    {
        var recipe = new WineRecipe(new ResourceId(Source, "wine_recipe", id), order, matches, resolve);
        Register(recipe);
        return recipe;
    }
}
