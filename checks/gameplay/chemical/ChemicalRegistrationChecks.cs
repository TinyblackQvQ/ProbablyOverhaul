using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using Matter = ProbablyOverhaul.Chemistry.Chemical;

static class ChemicalRegistrationChecks
{
    static int assertions;
    static ResourceId Id(string text) => ResourceId.Parse(text);
    static void Check(bool condition, string message)
    { assertions++; if (!condition) throw new Exception(message); }
    static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { assertions++; return; } throw new Exception("Expected " + typeof(T).Name); }
    public static void Run()
    {
        CheckLifecycle(); CheckPostStages(); CheckGameplayRegistration(); CheckInvalidSetup();
        Console.WriteLine($"CHEMICAL CONTENT PASS {assertions} assertions: phased registration, callbacks, dependencies, overrides and published component construction.");
    }
    static void CheckLifecycle()
    {
        var items = new ItemRegistry(); var factory = new ItemFactory(items);
        using var events = new EventBus(error => throw error);
        var registration = new ContentRegistration(items, events);
        var order = new List<string>();
        Matter water = null, salt = null, product = null;
        ChemicalRecipe original = null;
        ContentContext retained = null;
        ChemicalWriter chemicalWriter = null;
        ChemicalRecipeWriter recipeWriter = null;
        int listeners = 0, customCalls = 0, warnings = 0;
        var waterId = Id("ps::chemical/water");
        var recipeId = Id("ps::chemical_recipe/extract");
        var customId = Id("a::chemical_recipe/custom");
        var bottleId = Id("ps::item/bottle");
        registration.ConflictDetected += _ => {
            warnings++;
            Check(registration.Chemistry.IsReady && registration.Phase == ContentPhase.Published, "conflicts are published after all chemistry is ready");
        };
        var vanilla = new Mod("ps") {
            Categories = c => { order.Add("base categories"); c.RegisterCategory("container"); },
            Chemicals = c => {
                order.Add("base chemicals");
                chemicalWriter = c;
                water = c.RegisterChemical("water", boilingPoint: 100, freezingPoint: 0);
                salt = c.RegisterChemical("salt"); product = c.RegisterChemical("product");
                Expect<InvalidOperationException>(() => c.Chemicals.Register(Id("ps::chemical/bypass")));
                Expect<InvalidOperationException>(() => c.Chemicals.CompleteRegistration());
                Expect<InvalidOperationException>(() => c.Chemistry.Register(new ChemicalRecipe(Id("ps::chemical_recipe/bypass"), 0, new[] { water }, _ => { })));
                Expect<InvalidOperationException>(() => c.Chemistry.CompleteRegistration());
                Check(ReferenceEquals(c.Chemistry.Catalog, c.Chemicals), "all public catalog references keep the managed registration boundary");
                Check(water.Id.Source == ResourceId.VanillaSource, "base alias normalized automatically");
                Expect<InvalidOperationException>(() => c.Results.Get(BuiltInFlows.ChemicalRecipes));
            },
            Items = c => {
                order.Add("base items");
                Check(c.Chemicals.IsReady && !c.Chemistry.IsReady, "chemical identities close before items, recipes remain in setup");
                var initial = new GameLiquid(c.Chemicals, 80, new[] { new ChemicalAmount(water, 5) });
                c.Register(new ItemDefinition(bottleId, ShapeGrid.SingleCell, b => b.Add<ILiquidContainer>(new LiquidContainer(c.Chemistry, initial))));
            },
            Recipes = c => {
                order.Add("base recipes");
                recipeWriter = c;
                Check(c.Items.Get(bottleId) != null, "recipe registration can resolve already registered item definitions");
                original = c.RegisterChemicalRecipe("extract", 20, new[] { water }, work => work.SetAmount(water, 0));
            },
            Setup = c => { order.Add("base setup"); Expect<InvalidOperationException>(() => factory.Create(bottleId)); }
        };
        var a = new Mod("a") {
            Categories = c => order.Add("a categories"),
            Chemicals = c => {
                order.Add("a chemicals");
                Check(ReferenceEquals(water, c.RegisterChemical(waterId, boilingPoint: 102)), "override keeps chemical reference and integer index");
            },
            Items = c => order.Add("a items"),
            Recipes = c => {
                order.Add("a recipes");
                c.Register(new ChemicalRecipe(recipeId, 30, new[] { water }, work => work.SetAmount(water, 1)));
                var custom = c.RegisterChemicalRecipe("custom", 40, new[] { salt }, _ => { });
                Check(custom.Id.Equals(customId), "Mod local recipe IDs use the current source");
            },
            Setup = c => {
                order.Add("a setup"); water.FreezingPoint = -2;
                events.Subscribe<int>(_ => listeners++);
            }
        };
        var b = new Mod("b", "a") {
            Categories = c => order.Add("b categories"),
            Chemicals = c => { order.Add("b chemicals"); c.RegisterChemical(waterId, boilingPoint: 104); },
            Items = c => order.Add("b items"),
            Recipes = c => order.Add("b recipes"),
            Setup = c => {
                order.Add("b setup"); retained = c;
                Check(c.Chemicals.Get(waterId).BoilingPoint == 104 && water.FreezingPoint == -2, "post-setup sees final registration and prior ordinary edits");
                var current = c.Chemistry.GetRecipe(recipeId);
                Expect<InvalidOperationException>(() => c.ReplaceMain(original.Handler, _ => { }));
                c.ReplaceMain(current.Handler, work => work.SetAmount(water, 2));
                c.ReplaceMain(current.Handler, work => {
                    work.SetAmount(water, work.GetAmount(water) - 1); work.SetAmount(product, 17);
                });
                current.Order = 3;
                current.EntryTemperature = new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 70);
                var custom = c.Chemistry.GetRecipe(customId);
                custom.Order = 2; custom.SetEntryComponents();
                c.Edit(custom.Handler).RegAfter((ref FunctionCall<LiquidReaction, ValueTuple> _) => customCalls++);
                c.ReplaceMain(custom.Handler, _ => customCalls++); // first override of A's new recipe: no warning
                c.Events.Subscribe<int>(_ => listeners++); // listeners coexist and do not enter override history
            }
        };
        registration.Load(new ContentMod[] { b, vanilla, a });
        Check(string.Join("|", order) == "base categories|a categories|b categories|base chemicals|a chemicals|b chemicals|base items|a items|b items|base recipes|a recipes|b recipes|base setup|a setup|b setup",
            "all registration phases follow the same dependency ordering");
        Check(registration.Chemistry.IsReady && registration.Chemicals.Count == 3, "host completes both registries once");
        Check(registration.Conflicts.Count == 3 && warnings == 3, "only third chemical write and subsequent exclusive handler overrides warn");
        var conflicts = registration.Conflicts;
        Check(conflicts[0].TargetId.Equals(waterId) && conflicts[0].PreviousSource == "a" && conflicts[0].WinningSource == "b", "chemical provenance stays in registration");
        Check(conflicts[1].PreviousSource == "a" && conflicts[2].PreviousSource == "b" && conflicts[2].WinningSource == "b",
            "whole-recipe registration and callback replacement share override history");
        Check(registration.Chemistry.GetRecipeAt(0).Id.Equals(customId) && registration.Chemistry.GetRecipeAt(1).Order == 3,
            "final sort includes ordinary post-setup order edits");
        using var bottle = factory.Create(bottleId);
        bottle.OnFixedUpdate(1);
        var contents = bottle.Components.Get<ILiquidContainer>().Contents;
        Check(contents.GetAmount(water) == 4 && contents.GetAmount(product) == 17 && customCalls == 2,
            "published item uses the final callback and entry configuration");
        events.Publish(1);
        Check(listeners == 2 && registration.Conflicts.Count == 3, "nonexclusive event callbacks coexist without override warnings");
        Expect<InvalidOperationException>(() => chemicalWriter.RegisterChemical("late"));
        Expect<InvalidOperationException>(() => recipeWriter.RegisterChemicalRecipe("late", 0, new[] { water }, _ => { }));
        Expect<InvalidOperationException>(() => retained.ReplaceMain(registration.Chemistry.GetRecipe(recipeId).Handler, _ => { }));
        Check(!registration.Chemistry.TryGetRecipe(Id("b::chemical_recipe/missing"), out _), "optional recipe query reports missing content");
    }
    static void CheckPostStages()
    {
        var items = new ItemRegistry(); using var events = new EventBus(error => throw error);
        var registration = new ContentRegistration(items, events);
        var factory = new ItemFactory(items);
        var order = new List<string>();
        Matter water = null, agent = null, product = null;
        ChemicalRecipe original = null;
        ChemicalWriter chemicalWriter = null;
        ItemWriter itemWriter = null;
        int selected = 0;
        var bottleId = Id("ps::item/post_bottle");
        var extraItemId = Id("extra::item/entry");
        var lateItemId = Id("ps::item/late_entry");
        var lateCategoryId = Id("ps::category/late");
        var lateRecipeId = Id("ps::chemical_recipe/late");
        var vanilla = new Mod("ps") {
            Categories = c => { order.Add("b.cat"); c.RegisterCategory("base"); },
            PostCategories = c => {
                order.Add("b.pcat");
                Check(c.Categories.Get(Id("extra::category/extra")) != null, "category post-hook sees all normal registrations");
                c.RegisterCategory("late");
            },
            Chemicals = c => { order.Add("b.chem"); chemicalWriter = c; water = c.RegisterChemical("water", boilingPoint: 100); },
            PostChemicals = c => {
                order.Add("b.pchem");
                Check(c.Chemicals.Get(agent.Id) == agent && !c.Chemicals.IsReady, "chemical post-hook runs before identity closure");
                product = c.RegisterChemical("late_product", boilingPoint: water.BoilingPoint + agent.BoilingPoint);
            },
            Items = c => {
                order.Add("b.item");
                itemWriter = c;
                Check(c.Chemicals.IsReady && c.Chemicals.Get(product.Id) == product, "item stage sees post-injected chemicals");
                var initial = new GameLiquid(c.Chemicals, 20, new[] { new ChemicalAmount(water, 2) });
                var definition = new ItemDefinition(bottleId, ShapeGrid.SingleCell, b => b.Add<ILiquidContainer>(new LiquidContainer(c.Chemistry, initial)));
                definition.AddCategory(c.Categories.Get(lateCategoryId)); c.Register(definition);
            },
            PostItems = c => {
                order.Add("b.pitem");
                Check(c.Items.Get(extraItemId) != null, "item post-hook sees later Mod registrations");
                c.ForItems(definition => definition.Extend(b => b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1, 1)))), extraItemId);
                c.Register(new ItemDefinition(lateItemId, ShapeGrid.SingleCell));
            },
            Recipes = c => {
                order.Add("b.recipe");
                Check(c.Items.Get(lateItemId) != null, "recipe registration sees post-injected items");
                original = c.RegisterChemicalRecipe("convert", 10, new[] { water }, work => work.SetAmount(water, 0));
                c.RegisterChemicalRecipe("remove", 0, new[] { water }, _ => throw new InvalidOperationException("Removed recipe ran."));
            },
            PostRecipes = c => {
                order.Add("b.precipe");
                Check(c.Chemistry.GetRecipe(Id("extra::chemical_recipe/extra")) != null, "recipe post-hook sees all declared recipes");
                c.ReplaceMain(original.Handler, work => { work.SetAmount(water, 0); work.SetAmount(product, 5); });
                c.RegisterChemicalRecipe("late", 20, new[] { product }, _ => { });
            },
            Setup = c => order.Add("b.final")
        };
        var extra = new Mod("extra") {
            Categories = c => { order.Add("m.cat"); c.RegisterCategory("extra"); },
            PostCategories = c => { order.Add("m.pcat"); Check(c.Categories.Get(lateCategoryId) != null, "dependent post-category hook sees prior injection"); },
            Chemicals = c => { order.Add("m.chem"); agent = c.RegisterChemical("agent", boilingPoint: 50); },
            PostChemicals = c => { order.Add("m.pchem"); Check(product.BoilingPoint == 150, "post-hook executes custom computed configuration"); },
            Items = c => { order.Add("m.item"); c.Register(new ItemDefinition(extraItemId, _ => { })); },
            PostItems = c => {
                order.Add("m.pitem");
                Check(c.Items.Get(lateItemId) != null, "dependent item post-hook sees injected item");
                Expect<InvalidOperationException>(() => chemicalWriter.RegisterChemical("too_late"));
                Expect<InvalidOperationException>(() => factory.Create(bottleId));
            },
            Recipes = c => { order.Add("m.recipe"); c.RegisterChemicalRecipe("extra", 5, new[] { agent }, _ => { }); },
            PostRecipes = c => {
                order.Add("m.precipe");
                var removed = Id("ps::chemical_recipe/remove");
                Check(c.RemoveChemicalRecipe(removed) && !c.RemoveChemicalRecipe(removed), "remove a recipe by ID in the post phase");
                c.ReplaceMain(c.Chemistry.GetRecipe(lateRecipeId).Handler, work => work.SetAmount(product, work.GetAmount(product) - 1));
                c.ForCategories(_ => selected++, lateCategoryId);
                Expect<InvalidOperationException>(() => itemWriter.Register(new ItemDefinition(Id("extra::item/too_late"), ShapeGrid.SingleCell)));
            },
            Setup = c => order.Add("m.final")
        };
        registration.Load(new ContentMod[] { extra, vanilla });
        Check(string.Join("|", order) == "b.cat|m.cat|b.pcat|m.pcat|b.chem|m.chem|b.pchem|m.pchem|b.item|m.item|b.pitem|m.pitem|b.recipe|m.recipe|b.precipe|m.precipe|b.final|m.final",
            "each post-stage runs after all corresponding registrations, before the next kind, in dependency order");
        Check(selected == 1 && registration.Conflicts.Count == 0, "post-stage helpers retain selection and first-override rules");
        Check(!registration.Chemistry.TryGetRecipe(Id("ps::chemical_recipe/remove"), out _), "removed recipe is absent from the published scheduler");
        using var bottle = factory.Create(bottleId); bottle.OnFixedUpdate(1);
        Check(bottle.Components.Get<ILiquidContainer>().Contents.GetAmount(product) == 4, "post-injected recipes and handler replacements participate in runtime calculation");
        using var extraItem = factory.Create(extraItemId);
        Check(extraItem.Components.Get<IItemShape>().Grid.Width == 1, "item post-hook assembly logic applies after publication");
    }
    static void CheckGameplayRegistration()
    {
        var items = new ItemRegistry(); using var events = new EventBus(error => throw error);
        var registration = new ContentRegistration(items, events);
        Matter microbe = null, waste = null, debris = null;
        var id = Id("ps::item/heated_bottle");
        registration.Load(new[] { new Mod("ps") {
            Chemicals = c => {
                microbe = c.RegisterChemical("microbe"); waste = c.RegisterChemical("organic_waste"); debris = c.RegisterChemical("physical_contaminant");
            },
            Items = c => {
                var initial = new GameLiquid(c.Chemicals, 80, new[] { new ChemicalAmount(microbe, 100), new ChemicalAmount(waste, 100) });
                c.Register(new ItemDefinition(id, ShapeGrid.SingleCell, b => b.Add<ILiquidContainer>(new LiquidContainer(c.Chemistry, initial))));
            },
            Recipes = c => LiquidHeatRecipes.Register(c, microbe, waste, debris),
            Setup = c => c.ReplaceMain(c.Chemistry.GetRecipe(Id("ps::chemical_recipe/microbe_heat")).Handler, work => work.SetAmount(microbe, 0))
        } });
        using var item = new ItemFactory(items).Create(id);
        item.OnFixedUpdate(1);
        var liquid = item.Components.Get<ILiquidContainer>().Contents;
        Check(liquid.GetAmount(microbe) == 0 && liquid.GetAmount(waste) == 85 && liquid.GetAmount(debris) == 5,
            "gameplay heat rules register through Context and support callback replacement");
        Check(registration.Conflicts.Count == 0, "first override of gameplay default callback is silent");
    }
    static void CheckInvalidSetup()
    {
        var foreignCatalog = new ChemicalCatalog(); var foreign = foreignCatalog.Register(Id("other::chemical/foreign"));
        foreignCatalog.CompleteRegistration();
        var items = new ItemRegistry(); using var events = new EventBus(error => throw error);
        var registration = new ContentRegistration(items, events);
        Matter water = null; ChemicalRecipe recipe = null;
        var itemId = Id("ps::item/unpublished");
        Expect<ArgumentException>(() => registration.Load(new[] { new Mod("ps") {
            Chemicals = c => water = c.RegisterChemical("water"),
            Items = c => c.Register(new ItemDefinition(itemId, ShapeGrid.SingleCell)),
            Recipes = c => recipe = c.RegisterChemicalRecipe("water", 0, new[] { water }, _ => { }),
            Setup = c => recipe.SetEntryComponents(foreign)
        } }));
        Check(registration.Phase == ContentPhase.Failed && !registration.Chemistry.IsReady, "invalid post-setup binding fails before chemistry publication");
        Expect<InvalidOperationException>(() => new ItemFactory(items).Create(itemId));
    }
    sealed class Mod : ContentMod
    {
        public Action<CategoryWriter> Categories;
        public Action<CategoryWriter> PostCategories;
        public Action<ChemicalWriter> Chemicals;
        public Action<ChemicalWriter> PostChemicals;
        public Action<ItemWriter> Items;
        public Action<ItemWriter> PostItems;
        public Action<ChemicalRecipeWriter> Recipes;
        public Action<ChemicalRecipeWriter> PostRecipes;
        public Action<ContentContext> Setup;
        public Mod(string source, params string[] dependencies) : base(source, dependencies) { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Categories, RegisterCategories);
            plan.OnPostRegister(BuiltInFlows.Categories, PostCategoryRegister);
            plan.OnRegister(BuiltInFlows.Chemicals, RegisterChemicals);
            plan.OnPostRegister(BuiltInFlows.Chemicals, PostChemicalRegister);
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
            plan.OnPostRegister(BuiltInFlows.Items, PostItemRegister);
            plan.OnRegister(BuiltInFlows.ChemicalRecipes, RegisterChemicalRecipes);
            plan.OnPostRegister(BuiltInFlows.ChemicalRecipes, PostChemicalRecipeRegister);
        }

        private void RegisterCategories(CategoryWriter context) => Categories?.Invoke(context);
        private void PostCategoryRegister(CategoryWriter context) => PostCategories?.Invoke(context);
        private void RegisterChemicals(ChemicalWriter context) => Chemicals?.Invoke(context);
        private void PostChemicalRegister(ChemicalWriter context) => PostChemicals?.Invoke(context);
        private void RegisterItems(ItemWriter context) => Items?.Invoke(context);
        private void PostItemRegister(ItemWriter context) => PostItems?.Invoke(context);
        private void RegisterChemicalRecipes(ChemicalRecipeWriter context) => Recipes?.Invoke(context);
        private void PostChemicalRecipeRegister(ChemicalRecipeWriter context) => PostRecipes?.Invoke(context);
        public override void PostSetupContent(ContentContext context) => Setup?.Invoke(context);
    }
}
