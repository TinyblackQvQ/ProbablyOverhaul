using ProbablyOverhaul.Gameplay;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Unity;

static class Program
{
    private static readonly ResourceId Bottle = ResourceId.Parse("ps::item/wine_bottle");
    private static readonly ResourceId GoodBerry = WineRecipes.Berry;
    private static readonly ResourceId Spice = ResourceId.Parse("vintner::item/spice");
    private static readonly ResourceId Honey = ResourceId.Parse("vintner::item/honey");
    private static readonly ResourceId ReusableYeast = ResourceId.Parse("ps::item/wine_yeast_infinite");
    private static readonly ResourceId RedYeast = ResourceId.Parse("ps::item/wine_yeast_red");
    private static readonly ResourceId BloomberryWine = ResourceId.Parse("ps::wine/bloomberry");
    private static readonly ResourceId GloomberryWine = ResourceId.Parse("ps::wine/gloomberry");
    private const string BottleState = "probablystolen::component/wine_bottle";

    private static void Main()
    {
        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        var stock = new TestStock();
        content.Load(new[] { stock });
        var runtime = new ItemRuntimeContext(events);
        var factory = content.ItemFactory;
        var definition = content.Items.Get<WineBottleDefinition>(Bottle);
        Check(definition.RecipeCatalog.Recipes.Count == 2 && definition.RecipeCatalog.Recipes[0].Id.Equals(WineRecipes.CounterfeitRecipe) &&
            definition.RecipeCatalog.Recipes[1].Id.Equals(WineRecipes.OrdinaryRecipe), "two ordinary catalog entries sorted by order");

        using var original = factory.Create(Bottle);
        Check(original.UnitValue == 12, "new bottles expose their definition's empty value");
        var fresh = factory.Save(original);
        using (var restoredFresh = factory.Restore(fresh))
            Check(restoredFresh.UnitValue == definition.DefaultUnitValue, "fresh bottles inherit the published price");
        var preparing = original.Components.Get<IWineBottle>();
        var rows = new ShopItemInfoRows();
        const ItemInfoView summary = ItemInfoView.Summary;
        using var firstBerry = factory.Create(GoodBerry);
        Check(preparing.TryPutIngredient(firstBerry, 0, 0) && rows.Read(original, summary) && rows.Count == 1,
            "the registered wine builder shows the first ingredient");
        using var secondBerry = factory.Create(GoodBerry);
        var firstRow = rows[0];
        Check(!preparing.TryPutIngredient(secondBerry, 0, 0) && !rows.Read(original, summary), "a rejected placement leaves the row clean");
        int bottleVersion = original.Components.InformationVersion;
        Check(preparing.TryTakeIngredient(0, 0, out var removedBerry) && ReferenceEquals(removedBerry, firstBerry) && preparing.TryPutIngredient(secondBerry, 0, 0) &&
            original.Components.InformationVersion != bottleVersion && !rows.Read(original, summary) && (string)firstRow.Content == GoodBerry.Id,
            "swapping identical berries changes the bottle but keeps the same displayed icon");
        secondBerry.Destroy();
        Check(rows.Read(original, summary) && rows[0].Content == null && preparing.GetIngredient(0, 0) == null, "destroying a placed ingredient clears its icon");
        Check(preparing.TryStartFermentation(new List<IGameItem>()) == WineStartResult.MissingIngredients, "require berries or illegal yeast");
        Check(preparing.TryPutIngredient(factory.Create(GoodBerry), 0, 0), "insert good berry");
        Check(preparing.TryPutIngredient(MakePoorBerry(factory), 1, 0), "insert poor berry");
        Check(preparing.TryPutIngredient(factory.Create(ReusableYeast), 2, 0), "insert reusable yeast");
        Check(original.Components.Get<ILiquidContainer>().SetContents(stock.Mix(748_999, 0)), "fill below minimum");
        Check(preparing.TryStartFermentation(new List<IGameItem>()) == WineStartResult.InsufficientLiquid &&
            preparing.GetIngredient(0, 0)?.Lifecycle == ItemLifecycle.Alive, "reject low volume without consuming ingredients");
        Check(original.Components.Get<ILiquidContainer>().SetContents(stock.Mix(749_000, 0)) && !original.Components.Get<ILiquidContainer>().SetContents(stock.Mix(750_001, 0)),
            "honor minimum and capacity in microlitres");
        var saved = factory.Save(original);

        using var preparedItem = factory.Restore(JObject.Parse(saved.ToString()));
        preparedItem.Mount(runtime);
        var prepared = preparedItem.Components.Get<IWineBottle>();
        var berry = prepared.GetIngredient(0, 0);
        var reusable = prepared.GetIngredient(2, 0);
        Check(berry.IsMounted && preparedItem.Components.Get<ILiquidContainer>().Contents.Volume == 749_000 &&
            prepared.GetIngredient(1, 0).Components.Get<IWineIngredient>().Condition == -1, "restore liquid and ingredient components");
        var returned = new List<IGameItem>();
        Check(prepared.TryStartFermentation(returned) == WineStartResult.Started && prepared.Score == 5 &&
            prepared.FermentationPower == 2 && prepared.FermentationRemaining == 4 && preparedItem.Components.Get<ILiquidContainer>().Contents.Volume == 0 &&
            berry.Lifecycle == ItemLifecycle.Destroyed && returned.Count == 1 && ReferenceEquals(returned[0], reusable) && !reusable.IsMounted,
            "start once, calculate quality, drain and consume ingredients, and export reusable yeast");
        Check(prepared.RecipeId.Equals(WineRecipes.OrdinaryRecipe) && prepared.ResultWineId.Equals(BloomberryWine), "select ordinary wine during start");
        reusable.Dispose();
        Check(prepared.TryStartFermentation(returned) == WineStartResult.AlreadyStarted,
            "prevent a second fermentation while a batch is in progress");
        Check(!TurboBoost.IsEligible(preparedItem), "a fermenting wine bottle cannot be targeted by a booster");
        NightItemProcessing.RunNormal(new[] { preparedItem });
        Check(prepared.Stage == WineStage.Fermenting && prepared.FermentationRemaining == 2, "advance by yeast power only overnight");

        using (var discard = factory.Restore(factory.SaveToString(preparedItem)))
        {
            var source = discard.Get<ILiquidDiscardSource>();
            Check(source.CanDiscard && source.TryDiscard() && !source.CanDiscard,"discard a fermenting batch held outside the visible liquid");
            using var cleared = factory.Restore(factory.SaveToString(discard));
            var empty = cleared.Get<IWineBottle>();
            empty.AdvanceNight();
            Check(empty.Stage == WineStage.Preparing && empty.FermentationRemaining == 0 && cleared.Get<ILiquidContainer>().Contents.Volume == 0,
                "discarded wine remains empty after load and overnight processing");
        }
        using var restoredItem = factory.Restore(factory.SaveToString(preparedItem));
        var restored = restoredItem.Components.Get<IWineBottle>();
        restored.AdvanceNight();
        Check(restored.Stage == WineStage.Finished && restored.FermentationRemaining == 0 && restored.QualityTier == 4 &&
            restored.AlcoholStrength == 8 && restoredItem.Get<ProbablyOverhaul.Trading.IItemValueBasis>().BaseValue == 100 && restoredItem.UnitValue == 150, "resume countdown, finish and classify wine with quality bonus");
        var alcohol = content.Categories.Get(ResourceId.Parse("ps::category/alcohol"));
        var household = content.Categories.Get(ResourceId.Parse("ps::category/household_good"));
        var luxury = content.Categories.Get(ResourceId.Parse("ps::category/luxury_item"));
        Check(restoredItem.Categories.Contains(alcohol) && restoredItem.Categories.Contains(luxury) &&
            !restoredItem.Categories.Contains(household) && !preparedItem.Categories.Contains(alcohol) &&
            !preparedItem.Categories.Contains(household), "two stages of the same bottle have independent trade categories");
        restoredItem.Categories.Set(alcohol, false);
        using var editedWine = factory.Restore(factory.SaveToString(restoredItem));
        Check(!editedWine.Categories.Contains(alcohol) && editedWine.Categories.Contains(luxury), "an external category edit survives component restoration");
        Check(editedWine.Components.Get<ProbablyOverhaul.Nutrition.IDrinkableAlcohol>().TryDrink(out _) &&
            editedWine.Categories.Contains(household) && !editedWine.Categories.Contains(luxury), "drinking restores the empty bottle categories");
        restored.AdvanceNight();
        Check(restored.AgeDays == 1 && restoredItem.Get<ProbablyOverhaul.Trading.IItemValueBasis>().BaseValue == 103 && restoredItem.UnitValue == 154 && !restored.TryEmptyUndrinkableWine(), "finished wine ages base value before quality bonus");
        restored.SetQualityTier(5);
        Check(restoredItem.UnitValue == 180, "tier 5 master vintage adds +75%");
        restored.SetQualityTier(3);
        Check(restoredItem.UnitValue == 129, "tier 3 production adds +25%");
        restored.SetQualityTier(2);
        Check(restoredItem.UnitValue == 103, "tier 2 homebrew has 0% quality modifier");
        restored.SetQualityTier(1);
        Check(restoredItem.UnitValue == 88, "tier 1 bucket brew applies -15%");
        restored.SetQualityTier(0);
        Check(restoredItem.UnitValue == 0, "tier 0 undrinkable applies -100%");
        restored.SetQualityTier(4);

        using var fakeItem = factory.Create(Bottle);
        var fake = fakeItem.Components.Get<IWineBottle>();
        Check(fake.TryPutIngredient(factory.Create(RedYeast), 0, 0) && fakeItem.Components.Get<ILiquidContainer>().SetContents(stock.Mix(750_000, 0)) &&
            fake.TryStartFermentation(returned) == WineStartResult.Started, "illegal yeast can ferment alone");
        for (int i = 0; i < 3; i++) fake.AdvanceNight();
        Check(fake.Stage == WineStage.Finished && fake.IsCounterfeit && fake.Score == 3 &&
            fake.AlcoholStrength == 6 && fake.UnitValue == 44 && fake.AgeDays == 0 &&
            fake.ResultWineId.Equals(GloomberryWine), "counterfeit completion uses its own recipe and no aging");
        using var bottled = factory.Restore(factory.Save(fakeItem));
        Check(bottled.Get<IWineBottle>().RecipeId.Equals(WineRecipes.CounterfeitRecipe) &&
            bottled.Get<ILiquidContainer>().Contents.GetAmount(content.Chemicals.Get(ResourceId.Parse("ps::chemical/alcohol"))) == 150_000,
            "finished counterfeit wine retains its recipe and alcohol");
        using var mixedRecipeItem = factory.Create(Bottle);
        var mixedRecipe = mixedRecipeItem.Components.Get<IWineBottle>();
        Check(mixedRecipe.TryPutIngredient(factory.Create(GoodBerry), 0, 0) &&
            mixedRecipe.TryPutIngredient(factory.Create(RedYeast), 1, 0) && mixedRecipeItem.Components.Get<ILiquidContainer>().SetContents(stock.Mix(750_000, 0)) &&
            mixedRecipe.TryStartFermentation(returned) == WineStartResult.Started && mixedRecipe.RecipeId.Equals(WineRecipes.CounterfeitRecipe),
            "counterfeit wins when both vanilla recipes match");

        using var foulItem = factory.Create(Bottle);
        var foul = foulItem.Components.Get<IWineBottle>();
        Check(foul.TryPutIngredient(MakePoorBerry(factory), 0, 0) && foulItem.Components.Get<ILiquidContainer>().SetContents(stock.Mix(700_000, 49_000)) &&
            foul.TryStartFermentation(returned) == WineStartResult.Started, "use dirty water when total liquid meets the threshold");
        for (int i = 0; i < 4; i++) foul.AdvanceNight();
        Check(foul.QualityTier == 0 && foul.AlcoholStrength == 0 && foul.UnitValue == 0 && foul.TryEmptyUndrinkableWine() &&
            foul.Stage == WineStage.Preparing && foul.UnitValue == 15 && !foul.RecipeId.HasValue && !foul.ResultWineId.HasValue,
            "reset an undrinkable finished batch");

        var ingredients = (JArray)saved["components"][BottleState]["ingredients"];
        ingredients[1]["x"] = 0;
        using var collided = factory.Restore(saved);
        var mixed = collided.Components.Get<IWineBottle>();
        Check(mixed.UnplacedCount == 1 && mixed.TryStartFermentation(returned) == WineStartResult.UnplacedIngredients,
            "retain a blocked saved ingredient instead of brewing unseen contents");
        Check(mixed.TryTakeIngredient(0, 0, out var taken) && mixed.UnplacedCount == 0 &&
            mixed.GetIngredient(0, 0).Components.Get<IWineIngredient>().Condition == -1, "retry a saved ingredient once its cell is free");
        taken.Dispose();
        CheckRecipeExtension(factory);
        CheckVetoAndCommitHooks();
        StockWineChecks.Run(Check);
        Console.WriteLine("WINE PASS preparation, overnight progress, recipes, persistence, yeast return, aging and collision recovery.");
    }

    private static void CheckRecipeExtension(IItemFactory factoryWithoutAlternatives)
    {
        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        var stock = new TestStock();
        var alternatives = new AlternateRecipes();
        content.Load(new ContentMod[] { stock, alternatives });
        var recipes = content.WineRecipes.Recipes;
        Check(recipes.Count == 4 && recipes[0].Id.Equals(WineRecipes.CounterfeitRecipe) &&
            recipes[1].Id.Equals(AlternateRecipes.LightRecipe) && recipes[2].Id.Equals(AlternateRecipes.DarkRecipe) &&
            recipes[3].Id.Equals(AlternateRecipes.UnmatchedRecipe), "publish by order and remove vanilla ordinary rule");
        var factory = content.ItemFactory;
        using var first = factory.Create(Bottle);
        var light = first.Components.Get<IWineBottle>();
        using var spice = factory.Create(Spice);
        using var honey = factory.Create(Honey);
        Check(light.TryPutIngredient(spice, 0, 0) && light.TryPutIngredient(honey, 1, 0) &&
            light.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started &&
            light.RecipeId.Equals(AlternateRecipes.LightRecipe) && light.ResultWineId.Equals(AlternateRecipes.LightWine) &&
            spice.Lifecycle == ItemLifecycle.Destroyed && light.GetIngredient(1, 0) == honey &&
            alternatives.LightCalls == 1 && alternatives.DarkCalls == 0, "higher priority recipe handles its own ingredients and liquid rules");
        Check(light.TryTakeIngredient(1, 0, out var kept) && kept == honey, "unused ingredients remain recoverable during fermentation");

        using var restoredWithoutDefinition = factoryWithoutAlternatives.Restore(factory.SaveToString(first));
        var restored = restoredWithoutDefinition.Components.Get<IWineBottle>();
        restored.AdvanceNight();
        Check(restored.Stage == WineStage.Finished && restored.ResultWineId.Equals(AlternateRecipes.LightWine) &&
            restored.AlcoholStrength == 17 && restoredWithoutDefinition.Get<ProbablyOverhaul.Trading.IItemValueBasis>().BaseValue == 22 && restored.UnitValue == 19 && alternatives.LightCalls == 1,
            "finish a saved custom batch without re-resolving its recipe");

        using var second = factory.Create(Bottle);
        var dark = second.Components.Get<IWineBottle>();
        Check(dark.TryPutIngredient(factory.Create(Honey), 0, 0) &&
            dark.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started &&
            dark.RecipeId.Equals(AlternateRecipes.DarkRecipe) && dark.ResultWineId.Equals(AlternateRecipes.DarkWine) &&
            alternatives.LightCalls == 1 && alternatives.DarkCalls == 1, "skip the resolver when a required ingredient is absent");

        using var vanillaItem = factory.Create(Bottle);
        var vanilla = vanillaItem.Components.Get<IWineBottle>();
        Check(vanilla.TryPutIngredient(factory.Create(GoodBerry), 0, 0) && vanillaItem.Components.Get<ILiquidContainer>().SetContents(stock.Mix(749_000, 0)) &&
            vanilla.TryStartFermentation(new List<IGameItem>()) == WineStartResult.MissingIngredients,
            "removal changes the actual lineup");
        Check(vanilla.TryPutIngredient(factory.Create(RedYeast), 1, 0) &&
            vanilla.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started && vanilla.RecipeId.Equals(WineRecipes.CounterfeitRecipe),
            "counterfeit recipe applies when both ingredients are present");

        using var declineItem = factory.Create(Bottle);
        var decline = declineItem.Components.Get<IWineBottle>();
        Check(decline.TryPutIngredient(factory.Create(Spice), 0, 0) && decline.TryPutIngredient(factory.Create(Honey), 1, 0) &&
            declineItem.Components.Get<ILiquidContainer>().SetContents(stock.Mix(100, 0)) && decline.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started &&
            decline.RecipeId.Equals(AlternateRecipes.DarkRecipe) && alternatives.LightCalls == 2 && alternatives.DarkCalls == 2,
            "a resolver rejection lets a later matching recipe try");
    }

    private static IGameItem MakePoorBerry(IItemFactory factory)
    {
        var berry = factory.Create(GoodBerry);
        ((WineIngredient)berry.Components.Get<IWineIngredient>()).ReadData(new JObject { ["condition"] = -1 }, 1);
        return berry;
    }

    private static void Check(bool passed, string expectation)
    {
        if (!passed) throw new InvalidOperationException(expectation);
    }

    private sealed class TestStock : ContentMod
    {
        private sealed class IngredientStyle : IItemInfoPresentation { }
        private static readonly IngredientStyle ingredientStyle = new();
        private Chemical water, dirt;
        private ChemicalCatalog chemicals;
        internal TestStock() : base("ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.WineRecipes, RegisterWineRecipes);
            plan.OnRegister(BuiltInFlows.Categories, WineContent.RegisterCategories);
            plan.OnRegister(BuiltInFlows.Chemicals, RegisterChemicals);
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
            plan.OnPostRegister(BuiltInFlows.Items, items => items.ReplaceInfoBuilder<IWineBottle>(
                bottle => new ItemInfo(new ItemInfoEntry("Ingredients", null, ingredientStyle)
                    .WithContent(bottle.GetIngredient(0, 0)?.Definition.Id.Id))));
        }

        private void RegisterWineRecipes(WineRecipeWriter context) => WineRecipes.RegisterRecipes(context);

        private void RegisterChemicals(ChemicalWriter context)
        {
            chemicals = context.Chemicals;
            BaseGameLiquids.Register(context);
            water = chemicals.Get(ResourceId.Parse("ps::chemical/water"));
            dirt = context.RegisterChemical("contaminant");
        }

        internal GameLiquid Mix(int waterAmount, int dirtAmount) => new GameLiquid(chemicals, components:
            new[] { new ChemicalAmount(water, waterAmount), new ChemicalAmount(dirt, dirtAmount) });

        private void RegisterItems(ItemWriter context)
        {
            var cell = ShapeGrid.Rectangle(1, 1);
            context.Register(WineContent.CreateBottle(context, cell));
            context.Register(new ItemDefinition(GoodBerry, b => { b.Add<IItemShape>(new ItemShape(cell)); b.Add<IWineIngredient>(new WineIngredient(2)); }));
            context.Register(new ItemDefinition(ReusableYeast, b => { b.Add<IItemShape>(new ItemShape(cell)); b.Add<IWineYeast>(new WineYeast(2, reusable: true)); }));
            context.Register(new ItemDefinition(RedYeast, b => { b.Add<IItemShape>(new ItemShape(cell)); b.Add<IWineYeast>(new WineYeast(2, counterfeit: true)); }));
        }
    }

    private sealed class AlternateRecipes : ContentMod
    {
        internal static readonly ResourceId LightRecipe = ResourceId.Parse("vintner::wine_recipe/light");
        internal static readonly ResourceId DarkRecipe = ResourceId.Parse("vintner::wine_recipe/dark");
        internal static readonly ResourceId LightWine = ResourceId.Parse("vintner::wine/light");
        internal static readonly ResourceId DarkWine = ResourceId.Parse("vintner::wine/dark");
        internal int LightCalls { get; private set; }
        internal int DarkCalls { get; private set; }
        internal AlternateRecipes() : base("vintner", "ps") { }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
            plan.OnRegister(BuiltInFlows.WineRecipes, RegisterWineRecipes);
            plan.OnPostRegister(BuiltInFlows.WineRecipes, PostWineRecipeRegister);
        }

        private void RegisterItems(ItemWriter context)
        {
            var cell = ShapeGrid.Rectangle(1, 1);
            context.Register(new ItemDefinition(Spice, b => b.Add<IItemShape>(new ItemShape(cell))));
            context.Register(new ItemDefinition(Honey, b => b.Add<IItemShape>(new ItemShape(cell))));
        }

        internal static readonly ResourceId UnmatchedRecipe = ResourceId.Parse("vintner::wine_recipe/unmatched");

        private void RegisterWineRecipes(WineRecipeWriter context)
        {
            context.Register(new WineRecipe(DarkRecipe, 30, new[] { Honey }, _ =>
                throw new InvalidOperationException("Replaced resolver ran.")));
            context.Register(new WineRecipe(UnmatchedRecipe, 40, new[] { Spice, Honey, RedYeast }, _ =>
                throw new InvalidOperationException("Unmatched resolver ran.")));
            context.Register(new WineRecipe(LightRecipe, 10, new[] { Spice, Honey }, input =>
            {
                LightCalls++;
                Check(((IList<IGameItem>)input.Ingredients).IsReadOnly, "pass read-only ingredient list");
                return input.Volume == 0 ? (WineStartResult.Started, Batch(LightWine)) : (WineStartResult.MissingIngredients, null);
            }));
        }

        private void PostWineRecipeRegister(WineRecipeWriter context)
        {
            context.Register(new WineRecipe(DarkRecipe, 20, new[] { Honey }, input =>
            {
                DarkCalls++;
                return (WineStartResult.Started, Batch(DarkWine));
            }));
            Check(context.RemoveWineRecipe(WineRecipes.OrdinaryRecipe) &&
                !context.RemoveWineRecipe(WineRecipes.OrdinaryRecipe), "remove an existing recipe exactly once");
        }

        private static WineBatch Batch(ResourceId result) =>
            new WineBatch(result, new WineFermentation(2, 2, 0, 3, 1, 17, 22),
                item => (result.Equals(LightWine) ? item.Definition.Id.Equals(Spice) : item.Definition.Id.Equals(Honey))
                    ? WineIngredientUse.Consume : WineIngredientUse.Keep);
    }

    private static void CheckVetoAndCommitHooks()
    {
        var altBerry = ResourceId.Parse("veto::item/alt_berry");
        var specialYeast = ResourceId.Parse("veto::item/special_yeast");
        var declineTrigger = ResourceId.Parse("veto::item/decline_trigger");
        var specialRecipe = ResourceId.Parse("veto::wine_recipe/special");
        var vetoRecipe = ResourceId.Parse("veto::wine_recipe/mixed_veto");
        var containerFailRecipe = ResourceId.Parse("veto::wine_recipe/container_fail");
        var specialWine = ResourceId.Parse("veto::wine/special");
        int commits = 0;

        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        var stock = new TestStock();
        var vetoMod = new VetoMod(altBerry, specialYeast, declineTrigger, specialRecipe, vetoRecipe, containerFailRecipe, specialWine,
            bottle =>
            {
                Check(bottle.Stage == WineStage.Fermenting && bottle.RecipeId.Equals(specialRecipe), "OnCommit sees committed batch");
                commits++;
            },
            () => throw new InvalidOperationException("OnCommit ran after ContainerDeclined."));
        content.Load(new ContentMod[] { stock, vetoMod });

        var factory = content.ItemFactory;
        using var mixedBottle = factory.Create(Bottle);
        var mixed = mixedBottle.Get<IWineBottle>();
        var first = factory.Create(GoodBerry);
        var second = factory.Create(altBerry);
        Check(mixed.TryPutIngredient(first, 0, 0) && mixed.TryPutIngredient(second, 1, 0) &&
            mixedBottle.Get<ILiquidContainer>().SetContents(stock.Mix(750_000, 0)), "prepare mixed fruit bottle");
        Check(mixed.TryStartFermentation(new List<IGameItem>()) == WineStartResult.RecipeDeclined &&
            mixed.Stage == WineStage.Preparing && first.Lifecycle == ItemLifecycle.Alive && second.Lifecycle == ItemLifecycle.Alive &&
            ReferenceEquals(mixed.GetIngredient(0, 0), first) && ReferenceEquals(mixed.GetIngredient(1, 0), second) &&
            mixedBottle.Get<ILiquidContainer>().Contents.Volume == 750_000,
            "RecipeDeclined vetoes startup before vanilla fallback and preserves ingredients and liquid");

        Check(mixed.TryTakeIngredient(1, 0, out var removed) && ReferenceEquals(removed, second) &&
            mixed.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started &&
            mixed.RecipeId.Equals(WineRecipes.OrdinaryRecipe) && commits == 0,
            "single fruit falls through to vanilla recipe after mixed fruit removal");
        removed.Dispose();

        using var specialBottle = factory.Create(Bottle);
        var special = specialBottle.Get<IWineBottle>();
        Check(special.TryPutIngredient(factory.Create(altBerry), 0, 0) &&
            special.TryPutIngredient(factory.Create(specialYeast), 1, 0) &&
            specialBottle.Get<ILiquidContainer>().SetContents(stock.Mix(750_000, 0)) &&
            special.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started &&
            special.RecipeId.Equals(specialRecipe) && special.ResultWineId.Equals(specialWine) &&
            special.FermentationPower == 3 && commits == 1,
            "custom recipe reuses vanilla scoring and triggers OnCommit once on start");

        using var failBottle = factory.Create(Bottle);
        var fail = failBottle.Get<IWineBottle>();
        var kept = factory.Create(altBerry);
        var trigger = factory.Create(declineTrigger);
        Check(fail.TryPutIngredient(kept, 0, 0) && fail.TryPutIngredient(trigger, 1, 0) &&
            failBottle.Get<ILiquidContainer>().SetContents(stock.Mix(750_000, 0)) &&
            fail.TryStartFermentation(new List<IGameItem>()) == WineStartResult.ContainerDeclined &&
            fail.Stage == WineStage.Preparing && kept.Lifecycle == ItemLifecycle.Alive && trigger.Lifecycle == ItemLifecycle.Alive &&
            commits == 1,
            "ContainerDeclined does not invoke OnCommit and leaves ingredients intact");
    }

    private sealed class VetoMod : ContentMod
    {
        private readonly ResourceId altBerry, specialYeast, declineTrigger, specialRecipe, vetoRecipe, containerFailRecipe, specialWine;
        private readonly Action<IWineBottle> onSpecialCommit;
        private readonly Action onFailCommit;

        internal VetoMod(ResourceId altBerry, ResourceId specialYeast, ResourceId declineTrigger,
            ResourceId specialRecipe, ResourceId vetoRecipe, ResourceId containerFailRecipe, ResourceId specialWine,
            Action<IWineBottle> onSpecialCommit, Action onFailCommit) : base("veto", "ps")
        {
            this.altBerry = altBerry; this.specialYeast = specialYeast; this.declineTrigger = declineTrigger;
            this.specialRecipe = specialRecipe; this.vetoRecipe = vetoRecipe; this.containerFailRecipe = containerFailRecipe;
            this.specialWine = specialWine; this.onSpecialCommit = onSpecialCommit; this.onFailCommit = onFailCommit;
        }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Items, items =>
            {
                var cell = ShapeGrid.Rectangle(1, 1);
                items.Register(new ItemDefinition(altBerry, b => { b.Add<IItemShape>(new ItemShape(cell)); b.Add<IWineIngredient>(new WineIngredient(2)); }));
                items.Register(new ItemDefinition(specialYeast, b => { b.Add<IItemShape>(new ItemShape(cell)); b.Add<IWineYeast>(new WineYeast(3)); }));
                items.Register(new ItemDefinition(declineTrigger, b => b.Add<IItemShape>(new ItemShape(cell))));
            });
            plan.OnRegister(BuiltInFlows.WineRecipes, recipes =>
            {
                recipes.Register(new WineRecipe(specialRecipe, 50, new[] { specialYeast }, input =>
                {
                    var result = WineRecipes.TryEvaluateVanilla(input, counterfeit: false, out var rules);
                    if (result != WineStartResult.Started) return (result, null);
                    return (WineStartResult.Started, new WineBatch(specialWine, rules, WineRecipes.DefaultIngredientUse, onCommit: onSpecialCommit));
                }));
                recipes.Register(new WineRecipe(vetoRecipe, 100, Array.Empty<ResourceId>(), input =>
                {
                    ResourceId? firstFruit = null;
                    foreach (var item in input.Ingredients)
                    {
                        if (!item.TryGet<IWineIngredient>(out _)) continue;
                        if (firstFruit == null) firstFruit = item.Definition.Id;
                        else if (!firstFruit.Value.Equals(item.Definition.Id)) return (WineStartResult.RecipeDeclined, null);
                    }
                    return (WineStartResult.MissingIngredients, null);
                }));
                recipes.Register(new WineRecipe(containerFailRecipe, 200, new[] { altBerry, declineTrigger }, input =>
                    (WineStartResult.Started, new WineBatch(specialWine, WineRecipes.CreateVanillaFermentation(false, 3, 1),
                        WineRecipes.DefaultIngredientUse, new GameLiquid(input.Chemicals, input.Temperature), _ => onFailCommit()))));
            });
        }
    }
}
