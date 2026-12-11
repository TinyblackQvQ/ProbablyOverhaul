using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing.Editor;
using ProbablyOverhaul.Recycling;
using ProbablyOverhaul.Reloading;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class BetaExtensionChecks
{
    private static readonly ResourceId Part = new("external", "item", "printer_chip_sample");
    private static readonly ResourceId Output = new("external", "item", "catalog_sample");

    private static readonly ResourceId Tool = new("external", "item", "sorting_tool");
    private static readonly ResourceId Used = new("external", "item", "used_sample");

    internal static void Run(EventBus bus)
    {
        var items = new ItemRegistry();
        var content = new ContentRegistration(items, bus);
        var extension = new Extension();
        content.Load(new ContentMod[] { new BaseGameContent(), extension });
        var registry = new RegistryView(items, new[] { items.Get(Part), items.Get(Output) });
        CheckCassetteStock(content);
        CheckPublishedArmor(content, extension);
        using (var tool = content.ItemFactory.Create(Tool))
        using (var target = content.ItemFactory.Create(Output))
        {
            var actions = tool.Get<IItemTargetTool>();
            if (!actions.CanUseOn(target) || !actions.TryUseOn(target) || target.Lifecycle != ItemLifecycle.Destroyed)
                throw new InvalidOperationException("An external compactor could not supply its own target action.");
        }
        using (var first = content.ItemFactory.Create(Output))
        using (var second = content.ItemFactory.Create(Output))
        {
            var group = new HashSet<IGameItem> { first, second };
            var inputs = new ProbablyOverhaul.Unity.ShopViewResources(null, 1, null, null, null, null,
                null, null, null, default, null, null, null, default) { ReadGroupScrollDelta = () => -1 };
            var formation = new ShopFormation(0, 0, 0, false);
            if (!ProbablyOverhaul.Unity.UnityShopScene.RotateSelection(inputs, group, 0, 0, ref formation) ||
                formation.Turns != 1 || formation.Flip)
                throw new InvalidOperationException("Group wheel input must work with an independent wheel provider.");
        }
        var compactor = content.Results.Get(BuiltInFlows.MaterialCompactorKinds).Kinds.First();
        int publishedLimit = compactor.MaxStack;
        if (publishedLimit <= 0) throw new InvalidOperationException("Expected a registered material limit.");
        try { compactor.MaxStack = publishedLimit == 1 ? 2 : 1; }
        catch (InvalidOperationException) { }
        if (compactor.MaxStack != publishedLimit)
            throw new InvalidOperationException("A retained reference changed the active compactor after publication.");
        using var editor = new GunModEditorState(registry, content.ItemFactory, null,
            content.Results.Get(BuiltInFlows.GunModPlacements));
        editor.Discover();
        if (!editor.Mods.Any(entry => entry.Id == Part.FullId))
            throw new InvalidOperationException("The editor omitted an item exposed by an independent catalogue.");

        var recycler = new RecyclerCatalog(registry, content.ItemFactory,
            content.Results.Get(BuiltInFlows.PrintPrograms), content.Results.Get(BuiltInFlows.RecycleRecipes),
            content.Results.Get(BuiltInFlows.RecycleRecoveryRules));
        var usedItem = content.ItemFactory.Create(Used);
        try
        {
            var recipe = recycler.FindRecipe(usedItem);
            if (recipe == null || !recipe.Accepts(usedItem) || recipe.Yields.Count == 0)
                throw new InvalidOperationException("An independently registered used item lost its recovery recipe.");
            extension.AllowCleaning = false;
            if (recycler.FindRecipe(usedItem) != null)
                throw new InvalidOperationException("Recycling paid for a conversion that the installed policy disabled.");
            extension.AllowCleaning = true;
            if (recycler.FindRecipe(usedItem) == null)
                throw new InvalidOperationException("Re-enabling the policy did not restore the recipe.");
        }
        finally { usedItem.Destroy(); }
        if (recycler.SupplyOutputs is ICollection<ResourceId> supplies && !supplies.IsReadOnly ||
            recycler.StandardOutputs is ICollection<ResourceId> standard && !standard.IsReadOnly)
            throw new InvalidOperationException("Published recycling outputs exposed the underlying mutable list.");
        if (!recycler.IsSupplyOutput(Part))
            throw new InvalidOperationException("Recycling omitted the external component with a matching capability.");
    }

    private static readonly ResourceId Tape = new("external", "item", "cassette1");

    private static void CheckCassetteStock(ContentRegistration content)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        var stored = new List<IGameItem>();
        void Provide(Action<IGameItem> visit) => stored.ForEach(visit);
        var shop = run.Shop;
        shop.CollectingStoredPlayerItems += Provide;
        try
        {
            foreach (var track in content.Results.Get(BuiltInFlows.CassetteTracks))
                if (track.Pristine is {} id && !id.Equals(Tape))
                    stored.Add(content.ItemFactory.Create(id));
            if (!Tape.Equals(CassetteCatalog.PickCassette(shop, CassetteCatalog.StatePristine, false)))
                throw new InvalidOperationException("The only missing track from another contributor was not selected.");
            stored.Add(content.ItemFactory.Create(Tape));
            if (CassetteCatalog.PickCassette(shop, CassetteCatalog.StatePristine, false) != null ||
                CassetteCatalog.PickCassette(shop, CassetteCatalog.StatePristine, true) == null)
                throw new InvalidOperationException("Cassette duplicate handling ignored the supplied inventory.");
        }
        finally
        {
            shop.CollectingStoredPlayerItems -= Provide;
            foreach (var item in stored) item.Destroy();
        }
    }

    private static void CheckPublishedArmor(ContentRegistration content, Extension extension)
    {
        var armor = content.Results.Get(BuiltInFlows.ArmorDefinitions)[Extension.ArmorId];
        using var before = content.ItemFactory.Create(armor.ItemId);
        if (before.Get<IArmorCondition>().Capacity != 29 || armor.Categories[0] != "armor")
            throw new InvalidOperationException("Registration edits did not reach the assembled armor.");
        try { armor.Capacity = 7; }
        catch (InvalidOperationException) { }
        extension.ArmorCategories[0] = "changed_source";
        armor.Categories[0] = "changed_reader";
        using var after = content.ItemFactory.Create(armor.ItemId);
        if (armor.Categories[0] != "armor" || after.Get<IArmorCondition>().Capacity != before.Get<IArmorCondition>().Capacity)
            throw new InvalidOperationException("A retained armor definition changed the published category or new instances.");
    }

    private sealed class SampleCompactor : MaterialCompactorTool
    {
        internal SampleCompactor(WorkstationDefinition definition, IItemFactory factory, TextRef materialName)
            : base(definition, factory, Array.Empty<MaterialCompactorKindDefinition>(), materialName) { }

        protected override bool CanUseOnRuinedTarget(IGameItem target) => target.Definition.Id.Equals(Output);
        protected override bool TryUseOnRuinedTarget(IGameItem target)
        {
            if (!CanUseOnRuinedTarget(target)) return false;
            target.Destroy();
            return true;
        }
    }

    private sealed class SampleTape : ItemComponent, IMusicCassette
    {
        public ResourceId Track => new("external", "sound", "catalog_sample");
    }

    private sealed class Extension : ContentMod
    {
        internal Extension() : base("external") { }
        internal static readonly ResourceId ArmorId = new("external", "armor", "sample");
        internal string[] ArmorCategories { get; } = { "draft" };
        internal bool AllowCleaning { get; set; } = true;

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.ArmorDefinitions, writer =>
            {
                var armor = new ArmorItemDefinition(ArmorId, new ResourceId("external", "item", "sample_armor"))
                {
                    DefaultName = "Sample armor", BaseSprite = "sample", Categories = ArmorCategories
                };
                writer.Register(armor);
                armor.Capacity = 29;
                armor.Categories[0] = "armor";
            });
            plan.OnRegister(BuiltInFlows.CassetteTracks, writer => writer.Register(
                new CassetteTrackDefinition(new ResourceId("external", "cassette_track", "sample"), Tape, null, null)));
            plan.OnRegister(BuiltInFlows.Items, writer =>
            {
                var press = (AmmoPressDefinition)writer.Items.Get(StockItem.Item("ammo_press"));
                writer.Edit(press.CleanYieldHandler).Replace(args => AllowCleaning ? args.First : 0);
                var name = writer.Texts.ForSource("external").Bind(Tool, "name", "Test material");
                writer.Register(new WorkstationDefinition(Tool, ShapeGrid.SingleCell, (builder, definition) =>
                {
                    var tool = new SampleCompactor(definition, builder.Factory, name);
                    builder.Add<IItemMachine>(tool);
                    builder.Add<IItemTargetTool>(tool);
                }));
                writer.Register(new ItemDefinition(Tape, ShapeGrid.SingleCell, b => b.Add<IMusicCassette>(new SampleTape())));
                writer.Register(new ItemDefinition(Output, ShapeGrid.SingleCell));
                var part = new ItemDefinition(Part, ShapeGrid.SingleCell, builder =>
                {
                    var contribution = new ReloadProjectileComponent(101, 1, Output, 1, isSingle: true);
                    builder.Add<IReloadComponent>(contribution);
                    builder.Add<IReloadProjectile>(contribution);
                });
                part.AddCategory(writer.Categories.Get(StockItem.Category("gun_mod")));
                part.AddCategory(writer.Categories.Get(BlackPowderContent.SecuritySupplyCategory));
                writer.Register(part);
                writer.Register(new ItemDefinition(Used, ShapeGrid.SingleCell, builder =>
                {
                    var used = new UsedCasingComponent(101, 1, StockItem.Item("casing_box_22"), 1);
                    builder.Add<IUsedCasing>(used);
                }));
            });
        }
    }

    private sealed class RegistryView : IItemRegistry, IEnumerable<ItemDefinition>
    {
        private readonly IItemRegistry source;
        private readonly IEnumerable<ItemDefinition> visible;

        internal RegistryView(IItemRegistry source, IEnumerable<ItemDefinition> visible)
        {
            this.source = source;
            this.visible = visible;
        }

        public ItemDefinition Get(ResourceId id) => source.Get(id);
        public T Get<T>(ResourceId id) where T : ItemDefinition => source.Get<T>(id);
        public bool TryGet(ResourceId id, out ItemDefinition value) => source.TryGet(id, out value);
        public bool TryGetShared<T>(ResourceId id, out T value) where T : class, IItemComponent =>
            source.TryGetShared(id, out value);
        public IEnumerator<ItemDefinition> GetEnumerator() => visible.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
