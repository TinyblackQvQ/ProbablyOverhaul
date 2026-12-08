using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

public enum WineIngredientUse { Keep, Consume, Return }

/// <summary>Inputs available to a recipe before any ingredients are moved.</summary>
public sealed class WineRecipeInput
{
    public IReadOnlyList<IGameItem> Ingredients { get; }
    public long Volume { get; }
    public double Temperature { get; }
    public ChemicalCatalog Chemicals { get; }
    private readonly IItemLiquid liquid;

    internal WineRecipeInput(IGameItem[] ingredients, IItemLiquid liquid)
    {
        Ingredients = Array.AsReadOnly(ingredients);
        Chemicals = liquid.Catalog;
        Volume = liquid.Volume;
        Temperature = liquid.Temperature;
        this.liquid = liquid;
    }

    public int GetAmount(Chemical chemical) => liquid.GetAmount(chemical);
}

/// <summary>The resolved rules for one batch. These values travel with its save.</summary>
public sealed class WineFermentation
{
    public int Duration { get; }
    public int Power { get; }
    public int InitialScore { get; }
    public int FinishedScore { get; }
    public int QualityTier { get; }
    public int AlcoholStrength { get; }
    public int BaseValue { get; }
    public int? AgeValuePerDay { get; }
    public int? EmptyValueAfterDiscard { get; }
    public bool IsCounterfeit { get; }

    public WineFermentation With(int? initialScore = null, int? finishedScore = null, int? qualityTier = null, int? baseValue = null) =>
        new(Duration, Power, initialScore ?? InitialScore, finishedScore ?? FinishedScore, qualityTier ?? QualityTier,
            AlcoholStrength, baseValue ?? BaseValue, AgeValuePerDay, EmptyValueAfterDiscard, IsCounterfeit);

    public WineFermentation(int duration, int power, int initialScore, int finishedScore, int qualityTier,
        int alcoholStrength, int baseValue, int? ageValuePerDay = null, int? emptyValueAfterDiscard = null,
        bool isCounterfeit = false)
    {
        if (duration <= 0) throw new ArgumentOutOfRangeException(nameof(duration));
        if (power <= 0) throw new ArgumentOutOfRangeException(nameof(power));
        if (qualityTier < 0) throw new ArgumentOutOfRangeException(nameof(qualityTier));
        if (alcoholStrength < 0) throw new ArgumentOutOfRangeException(nameof(alcoholStrength));
        if (baseValue < 0) throw new ArgumentOutOfRangeException(nameof(baseValue));
        if (ageValuePerDay < 0) throw new ArgumentOutOfRangeException(nameof(ageValuePerDay));
        if (emptyValueAfterDiscard < 0) throw new ArgumentOutOfRangeException(nameof(emptyValueAfterDiscard));
        Duration = duration;
        Power = power;
        InitialScore = initialScore;
        FinishedScore = finishedScore;
        QualityTier = qualityTier;
        AlcoholStrength = alcoholStrength;
        BaseValue = baseValue;
        AgeValuePerDay = ageValuePerDay;
        EmptyValueAfterDiscard = emptyValueAfterDiscard;
        IsCounterfeit = isCounterfeit;
    }
}

public sealed class WineBatch
{
    public ResourceId WineId { get; }
    public WineFermentation Fermentation { get; }
    public IItemLiquid Product { get; }
    internal Func<IGameItem, WineIngredientUse> IngredientUse { get; }
    internal Action<IWineBottle> OnCommit { get; }

    public WineBatch(ResourceId wineId, WineFermentation fermentation, Func<IGameItem, WineIngredientUse> ingredientUse,
        IItemLiquid product = null, Action<IWineBottle> onCommit = null)
    {
        if (wineId.Kind != "wine") throw new ArgumentException("A result wine ID is required.", nameof(wineId));
        WineId = wineId;
        Product = product;
        Fermentation = fermentation ?? throw new ArgumentNullException(nameof(fermentation));
        IngredientUse = ingredientUse ?? throw new ArgumentNullException(nameof(ingredientUse));
        OnCommit = onCommit;
    }
}

/// <summary>All required item IDs must be present before Resolve is called. Return MissingIngredients or InsufficientLiquid to let later recipes try, or RecipeDeclined to veto the start.</summary>
public sealed class WineRecipe
{
    private readonly ResourceId[] matches;
    private readonly Func<WineRecipeInput, (WineStartResult Result, WineBatch Batch)> resolve;

    public ResourceId Id { get; }
    public int Order { get; }
    public IReadOnlyList<ResourceId> Matches { get; }

    public WineRecipe(ResourceId id, int order, IEnumerable<ResourceId> matches,
        Func<WineRecipeInput, (WineStartResult Result, WineBatch Batch)> resolve)
    {
        if (id.Kind != "wine_recipe") throw new ArgumentException("A wine recipe ID is required.", nameof(id));
        if (matches == null) throw new ArgumentNullException(nameof(matches));
        Id = id;
        Order = order;
        var requirements = new List<ResourceId>();
        foreach (var match in matches)
        {
            if (match.Kind != "item") throw new ArgumentException("Wine recipe matches must be item IDs.", nameof(matches));
            if (requirements.Contains(match)) throw new ArgumentException("Use Resolve for ingredient quantities.", nameof(matches));
            requirements.Add(match);
        }
        this.matches = requirements.ToArray();
        Matches = Array.AsReadOnly(this.matches);
        this.resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
    }

    internal (WineStartResult Result, WineBatch Batch) TryResolve(WineRecipeInput input)
    {
        foreach (var match in matches)
        {
            bool present = false;
            foreach (var ingredient in input.Ingredients)
                if (match.Equals(ingredient.Definition.Id)) { present = true; break; }
            if (!present) return (WineStartResult.MissingIngredients, null);
        }
        var result = resolve(input);
        if ((result.Result == WineStartResult.Started) != (result.Batch != null) ||
            (result.Result != WineStartResult.Started && result.Result != WineStartResult.MissingIngredients &&
             result.Result != WineStartResult.InsufficientLiquid && result.Result != WineStartResult.RecipeDeclined))
            throw new InvalidOperationException("Invalid wine recipe resolution: " + Id);
        return result;
    }
}

public sealed class WineRecipeCatalog
{
    private readonly List<WineRecipe> recipes = new List<WineRecipe>();
    private readonly bool contentManaged;
    public bool IsReady { get; private set; }
    public IReadOnlyList<WineRecipe> Recipes { get; }

    public bool IsRequiredIngredient(ResourceId item)
    {
        foreach (var recipe in recipes)
            for (int i = 0; i < recipe.Matches.Count; i++)
                if (recipe.Matches[i].Equals(item)) return true;
        return false;
    }

    public WineRecipeCatalog() : this(false) { }

    internal WineRecipeCatalog(bool contentManaged)
    {
        this.contentManaged = contentManaged;
        Recipes = recipes.AsReadOnly();
    }

    public void Register(WineRecipe recipe)
    {
        RequireStandaloneRegistration();
        RegisterRecipe(recipe);
    }

    public bool Remove(ResourceId id)
    {
        RequireStandaloneRegistration();
        return RemoveRecipe(id);
    }

    public void CompleteRegistration()
    {
        RequireStandaloneRegistration();
        Publish();
    }

    private void RequireStandaloneRegistration()
    {
        if (contentManaged) throw new InvalidOperationException("Use ContentContext to edit this catalog.");
    }

    internal void RegisterRecipe(WineRecipe recipe)
    {
        if (IsReady) throw new InvalidOperationException("Wine recipe registration has ended.");
        if (recipe == null) throw new ArgumentNullException(nameof(recipe));
        int index = Find(recipe.Id);
        if (index < 0) recipes.Add(recipe);
        else recipes[index] = recipe;
    }

    internal bool RemoveRecipe(ResourceId id)
    {
        if (IsReady) throw new InvalidOperationException("Wine recipe registration has ended.");
        int index = Find(id);
        if (index < 0) return false;
        recipes.RemoveAt(index);
        return true;
    }

    private int Find(ResourceId id)
    {
        for (int i = 0; i < recipes.Count; i++)
            if (recipes[i].Id.Equals(id)) return i;
        return -1;
    }

    internal void Publish()
    {
        if (IsReady) return;
        // Equal orders retain registration position, including replacements.
        for (int i = 1; i < recipes.Count; i++)
        {
            var recipe = recipes[i];
            int j = i - 1;
            while (j >= 0 && recipes[j].Order > recipe.Order) { recipes[j + 1] = recipes[j]; j--; }
            recipes[j + 1] = recipe;
        }
        IsReady = true;
    }

    internal (WineStartResult Result, ResourceId RecipeId, WineBatch Batch) Resolve(WineRecipeInput input)
    {
        if (!IsReady) throw new InvalidOperationException("Complete wine recipe registration first.");
        var failure = WineStartResult.MissingIngredients;
        foreach (var recipe in recipes)
        {
            var resolution = recipe.TryResolve(input);
            if (resolution.Batch != null) return (resolution.Result, recipe.Id, resolution.Batch);
            if (resolution.Result == WineStartResult.RecipeDeclined) return (WineStartResult.RecipeDeclined, recipe.Id, null);
            if (resolution.Result == WineStartResult.InsufficientLiquid) failure = resolution.Result;
        }
        return (failure, default, null);
    }
}
