using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Orchard;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Agriculture;
using SeedPacks;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;

using var bus = new EventBus(error => throw error);
{
    var registration = new ContentRegistration(new ItemRegistry(), bus);
    var baseContent = new BaseGameContent(plan => plan.OnRegister(BuiltInFlows.Scenes, writer =>
    {
        var definition = new SceneDefinition<WindowExtension.WindowScene>(WindowExtension.SceneId, () => new WindowExtension.WindowScene());
        definition.Extend(scene => scene.Windows.Register(WindowExtension.Phone, () => throw new Exception("Overridden factory ran.")));
        writer.Register(definition);
    }));
    var counterRules = new CounterUse.Rules();
    void Once(ref FunctionCall<CounterUse, bool> call)
    {
        if (call.Arguments.Uses > 0) call.Return(false);
    }
    var counterLimit = new Mod("counter_limit", plan => plan.OnPostRegister(BuiltInFlows.NightServices, w =>
    {
        w.Edit(counterRules.CanUse).RegBefore(Once);
        w.Edit(counterRules.TryUse).RegBefore(Once);
    }));
    registration.Load(new ContentMod[] { new WindowExtension(), counterRules, counterLimit, baseContent });
    using var host = new SceneHost(registration.Scenes, new ItemRuntimeContext(bus));
    var scene = registration.Scenes.Get(WindowExtension.SceneId);
    host.Open(scene);
    var windows = ((WindowExtension.WindowScene)host.Active).Windows;
    var phone = (WindowExtension.Reader)windows.Open(WindowExtension.Phone);
    var item = registration.ItemFactory.Create(WindowExtension.Item);
    var window = (WindowExtension.Reader)((ItemHostedWindow)ItemWindows.Build(item)).Window;
    windows.Mount(window);
    windows.Update(.01);
    if (window.Item != item || !ReferenceEquals(windows.Top, window) || window.Frames != 1 || phone.Frames != 1)
        throw new Exception("Item builder, window order or dispatch");
    if (windows.Open(WindowExtension.Phone) != phone || phone.Mounted != 1 || phone.Focused != 1 || !windows.CloseTop() || phone.Closed != 1)
        throw new Exception("Focus and close through the same host");
    windows.Update(.01);
    host.Open(scene);
    if (phone.Frames != 1 || window.Frames != 2 || window.Closed != 1 || windows.Count != 0 ||
        ReferenceEquals(((WindowExtension.WindowScene)host.Active).Windows.Open(WindowExtension.Phone), phone))
        throw new Exception("Scene re-entry retained a window or dispatched to a closed one");
    using (var player = ProbablyOverhaul.Players.Player.CreateNew(registration))
    using (var shop = new ShopSession(player, registration.ItemFactory, registration.Shop))
    {
        var counter = shop.Get<CounterUse>();
        if (!counter.CanUse() || !counter.TryUse() || counter.CanUse() || counter.TryUse() || counter.Uses != 1)
            throw new Exception("External shop functions failed to share the registered veto for preview and execution");
        var availability = new List<bool>();
        using var recipe = OrchardMod.WatchIngredient(player, item.Definition, availability.Add);
        shop.RestoreItem(item);
        item.Destroy();
        if (availability.Count != 3 || availability[0] || !availability[1] || availability[2])
            throw new Exception("External recipe did not follow the shop owner's item definition");
    }
    Console.WriteLine("External mod possession subscription passed.");
    Console.WriteLine("Scene window extension passed: replace, item builder, focus, update, close and scene re-entry.");
}
var orchard = new OrchardMod();
var provider = new SeedPacksMod();
var root = new Mod("ps");
var plantId = ResourceId.Parse("orchard::plant_gene/vigor");
var animalId = ResourceId.Parse("orchard::animal_gene/vigor");
var discardedId = ResourceId.Parse("addon::animal_gene/discarded");
GeneWriter<IPlantGene> retainedGenes = null;
var addon = new Mod("addon", plan => {
    plan.OnRegister(AgricultureFlows.PlantGenes, writer => {
        if (!writer.TryGet(plantId, out var prior) || ((OrchardPlantGene)prior).MaxRank != 3)
            throw new Exception("Dependency must contribute its annotated gene first.");
        writer.Register(new OrchardPlantGene(plantId, 6));
        retainedGenes = writer;
    });
    plan.OnRegister(AgricultureFlows.AnimalGenes, writer => {
        writer.Register(OrchardAnimalGene.Create(discardedId));
    });
    plan.OnPostRegister(AgricultureFlows.AnimalGenes, writer => {
        if (!writer.Remove(discardedId)) throw new Exception("Missing declared animal gene.");
    });
    plan.OnRegister(BuiltInFlows.Items, (items, results) => {
        var gene = results.Get(AgricultureFlows.PlantGenes)[plantId];
        var seed = new ItemDefinition(ResourceId.Parse("addon::item/check_seed"), ShapeGrid.SingleCell,
            builder => builder.Add<SeedTrait>(new SeedTrait(gene)));
        items.Register(seed);
    });
}, dependencies: new[] { "orchard" });
ItemDefinition previousWrench = null;
IAnimalGene previousAnimalGene = null;
for (int batch = 0; batch < 2; batch++)
{
    var registration = new ContentRegistration(new ItemRegistry(), bus);
    registration.Load(new ContentMod[] { addon, orchard, root, provider });
    var animals = registration.Results.Get(AgricultureFlows.AnimalGenes);
    using var seed = registration.ItemFactory.Create("addon::item/check_seed");
    if (animals.Count != 1 || !animals.TryGetValue(animalId, out var animal) ||
        ReferenceEquals(animal, previousAnimalGene) || seed.Components.Get<SeedTrait>().Gene is not OrchardPlantGene { MaxRank: 6 } trait ||
        !ReferenceEquals(trait, registration.Results.Get(AgricultureFlows.PlantGenes)[plantId]))
        throw new Exception("Gene flows lost an override, a removal, or per-batch isolation.");
    previousAnimalGene = animal;
    Expect<InvalidOperationException>(() => retainedGenes.Remove(plantId));
    foreach (var (name, size) in new[] { ("spring", 3), ("late", 7) })
    {
        using var item = registration.ItemFactory.Create(new ResourceId("orchard", "item", name));
        if (item.Components.Get<SeedCount>().Count != size || item.Definition.Id.Source != "orchard")
            throw new Exception("Lost the contributor's identity or pack contents.");
    }
    if (registration.Results.Get(SeedPacksMod.Packs).Count != 2) throw new Exception("Wrong batch result.");
    using var wrench = registration.ItemFactory.Create("orchard::item/wrench");
    using var tray = registration.ItemFactory.Create("orchard::item/trays/large");
    if (wrench.Definition is not OrchardWrench || ReferenceEquals(previousWrench, wrench.Definition) ||
        tray.Components.Get<IItemShape>().Grid.Width != 3)
        throw new Exception("Annotated class or static factory did not produce the expected items for this batch.");
    previousWrench = wrench.Definition;
    Expect<InvalidOperationException>(() => orchard.RetainedWriter.Add("expired", 1));
}
var withoutMods = new ContentRegistration(new ItemRegistry(), bus);
withoutMods.Load(new[] { root });
if (withoutMods.Results.Get(AgricultureFlows.PlantGenes).Count != 0 || withoutMods.Results.Get(AgricultureFlows.AnimalGenes).Count != 0)
    throw new Exception("Genes from an unloaded mod leaked into the new batch.");
Expect<ArgumentException>(() => new ContentRegistration(new ItemRegistry(), bus).Load(new[] {
    root, new Mod("badgene", plan => plan.OnRegister(AgricultureFlows.PlantGenes,
        writer => writer.Register(new OrchardPlantGene(animalId))))
}));
if (withoutMods.Items.TryGet(ResourceId.Parse("orchard::item/wrench"), out _))
    throw new Exception("Annotated entries were loaded without their mod.");
Expect<InvalidOperationException>(() => withoutMods.Results.Get(SeedPacksMod.Packs));

var wrongItemId = new ItemRegistry();
var mismatched = new ContentDeclaration<ItemDefinition>("expected", _ =>
    new ItemDefinition(ResourceId.Parse("ps::item/unexpected"), ShapeGrid.SingleCell));
Expect<InvalidOperationException>(() => new ContentRegistration(wrongItemId, bus).Load(new[] {
    new Mod("ps", plan => new ItemEntries().Bind(plan, new[] { mismatched }))
}));
if (wrongItemId.Count != 0) throw new Exception("An item factory published a different ID from its declaration.");

var missing = new ContentRegistration(new ItemRegistry(), bus);
bool ran = false;
Expect<ArgumentException>(() => missing.Load(new[] { root, new Mod("missing", plan => {
    plan.OnRegister(BuiltInFlows.Settings, (_, _) => ran = true);
    plan.OnRegister(SeedPacksMod.Packs, (_, _) => { });
}) }));
if (ran || missing.Phase != ContentPhase.Failed) throw new Exception("Invalid graph ran callbacks.");
var cyclic = new ContentRegistration(new ItemRegistry(), bus);
var key = new ContentFlow<int, int>(ResourceId.Parse("cycle::flow/probe"));
Expect<InvalidOperationException>(() => cyclic.Load(new[] { root, new Mod("cycle", plan =>
    plan.Define(key, () => throw new Exception("Cycle was not detected before execution."))
        .After(BuiltInFlows.Items).Before(BuiltInFlows.Categories)) }));
var wrong = new ContentFlow<int, bool>(SeedPacksMod.Packs.Id);
Expect<ArgumentException>(() => new ContentRegistration(new ItemRegistry(), bus).Load(new ContentMod[] {
    root, provider, new Mod("wrong", plan => plan.OnRegister(wrong, _ => ran = true))
}));
Expect<ArgumentException>(() => new ContentRegistration(new ItemRegistry(), bus).Load(new[] {
    root, new Mod("cycle", plan => {
        plan.Define(key, () => throw new Exception("Started a duplicate flow."));
        plan.Define(key, () => throw new Exception("Started a duplicate flow."));
    })
}));
if (ran) throw new Exception("An invalid plan opened a writer.");
CheckItemEdits(bus);
CheckFailedPublication(bus);
CheckItemWindows(bus);
CheckDefinitionCatalogue(bus);
PrinterLayoutChecks.Run(bus);
{
    var batch = new ContentRegistration(new ItemRegistry(), bus);
    int created = 0;
    var id = new ResourceId("fixture", "text_effect", "reveal");
    var privateEffect = new PrivateReveal();
    _ = ProbablyOverhaul.Presentation.UI.Text("private", privateEffect);
    var definition = new TextEffectDefinition(id, () =>
    {
        created++;
        return privateEffect;
    });
    var replace = new TextEffectDefinition(StandardTextEffects.Typewriter, () => definition.Effect);
    batch.Load(new ContentMod[] { new BaseGameContent(), new Mod("fixture", plan =>
        plan.OnPostRegister(BuiltInFlows.TextEffects, w => { w.Register(definition); w.Register(replace); })) });
    var effects = batch.Results.Get(BuiltInFlows.TextEffects);
    if (created != 0 || effects[id] != definition || effects[StandardTextEffects.Typewriter] != replace ||
        !ReferenceEquals(effects[id].Effect, effects[StandardTextEffects.Typewriter].Effect) || created != 1)
        throw new Exception("Expected independent registration and one shared effect declaration.");
    // Serialized REV13 NegotiationTablet surface and CanvasPaperUI scaler.
    var tablet = new UnityEngine.Vector2(644,818); var offset = new UnityEngine.Vector2(550,0);
    foreach (var viewport in new[] { new UnityEngine.Vector2(1920,1080), new UnityEngine.Vector2(640,360), new UnityEngine.Vector2(640,240) })
        foreach (float zoom in new[] { 1f,.5f,.75f })
        {
            var fit = ProbablyOverhaul.Presentation.PaperWindowLayout.Fit(viewport, tablet,1920,offset,zoom);
            if (System.Math.Abs(fit.Position.x) + tablet.x*fit.Scale/2 > viewport.x/2+.01f ||
                System.Math.Abs(fit.Position.y) + tablet.y*fit.Scale/2 > viewport.y/2+.01f ||
                viewport.x == 1920 && (fit.Scale != zoom || fit.Position.x != offset.x))
                throw new Exception("Trade controls extend beyond the viewport or differ from the authored paper position.");
        }
    var timing = new ProbablyOverhaul.Presentation.TypewriterTiming(.03f,.2f,.6f,true,false,false);
    if (timing.Delay(',', 'x') != .2f || timing.Delay('?', 'x') != .6f || timing.Delay('?', '!') != .03f ||
        timing.Delay('\n', 'x') != 0 || timing.Delay('x', null) != 0) throw new Exception("Incorrect glyph timing.");
    Console.WriteLine("Text effect registration, replacement and glyph timing passed.");
}
Console.WriteLine("Flow checks passed: external plant/animal genes and seed packs, generated entries, final item bindings, scope, ordering and independent batches.");

static void CheckDefinitionCatalogue(EventBus events)
{
    var flow = new ContentFlow<DefinitionWriter<TextEffectDefinition>, IReadOnlyList<TextEffectDefinition>>(
        ResourceId.Parse("effects::flow/optional"));
    var id = ResourceId.Parse("effects::text_effect/reveal");
    var first = new TextEffectDefinition(id, () => new PrivateReveal());
    var replacement = new TextEffectDefinition(id, () => new PrivateReveal());
    DefinitionWriter<TextEffectDefinition> expired = null;
    var provider = new Mod("effects", plan => plan.DefineDefinitions(flow).Before(BuiltInFlows.Items));
    var contributor = new Mod("client", plan =>
    {
        plan.OnRegister(flow, writer => { expired = writer; writer.Register(first); });
        plan.OnPostRegister(flow, writer => writer.Register(replacement));
        plan.OnRegister(BuiltInFlows.Items, (_, results) =>
        {
            var published = results.Get(flow);
            if (published.Count != 1 || published[0] != replacement)
                throw new Exception("Item registration did not receive the final catalogue entry.");
            Expect<InvalidOperationException>(() => expired.Register(first));
        });
    }, null, "effects");
    var populated = new ContentRegistration(new ItemRegistry(), events);
    populated.Load(new[] { new Mod("ps"), contributor, provider });
    var empty = new ContentRegistration(new ItemRegistry(), events);
    empty.Load(new[] { new Mod("ps"), provider });
    if (empty.Results.Get(flow).Count != 0 || populated.Results.Get(flow).Count != 1)
        throw new Exception("Definition catalogues shared entries between loads.");
}

static void CheckItemWindows(EventBus events)
{
    var batch = new ContentRegistration(new ItemRegistry(), events);
    batch.Load(new ContentMod[] { new CounterPanels(), new BaseGameContent() });
    var factory = batch.ItemFactory;
    var printerId = ResourceId.Parse("ps::item/bottle_printer");
    using var printer = factory.Create(printerId);
    using var other = factory.Create(printerId);
    using var cell = factory.Create("ps::item/energy_credit");
    var machine = printer.Get<IItemMachine>();
    if (!machine.TryPutItem(cell, 0)) throw new Exception("Printer did not accept the battery.");
    var view = (ItemInventoryWindow)ItemWindows.Build(printer);
    if (!ReferenceEquals(printer.Get<IItemWindow>(), other.Get<IItemWindow>()) ||
        !ReferenceEquals(view.Layout, printer.Get<IItemInventoryPanel>()) || view.Commands.Label(0) != "Print sample" ||
        !view.Commands.Execute(0) || machine.GetSlot(1).Item?.Definition.Id.Id != "small_bottled_water" ||
        other.Get<IItemMachine>().GetSlot(1).Item != null || cell.Get<IItemPower>().CanSupply(97))
        throw new Exception("The external printer window lost the instance, the tray, or the printing ability.");
    using var restored = factory.Restore(factory.Save(printer));
    var restoredWindow = (ItemInventoryWindow)ItemWindows.Build(restored);
    if (!ReferenceEquals(restoredWindow.Layout, restored.Get<IItemInventoryPanel>()) ||
        !restoredWindow.Commands.Execute(0) || !cell.Get<IItemPower>().CanSupply(96))
        throw new Exception("Restoring the printer did not rebind controls to the restored instance.");

    using var box = factory.Create("counterpanels::item/sample_box");
    using var kit = factory.Create("ps::item/water_test_container");
    using var tablets = factory.Create("ps::item/water_tablet_container");
    using var note = factory.Create("ps::item/handnote");
    using var bag = factory.Create("ps::item/fanny_pack");
    using var cargo = factory.Create("ps::item/zerochew");
    var bagStorage = bag.Get<IItemGridStorage>();
    if (bagStorage.Grid.Width != 4 || bagStorage.Grid.Height != 3 || bagStorage.TryPutItem(note, 0) ||
        !bagStorage.TryPutItem(cargo, 11))
        throw new Exception("External bag dimensions and admission must apply to the built storage.");
    using var loadedBag = factory.Restore(factory.Save(bag));
    if (loadedBag.Get<IItemGridStorage>().GetSlot(11)?.Item?.Definition != cargo.Definition)
        throw new Exception("The registered interior must be used on restore.");
    if (!box.Get<IItemStorageAccess>().TryPutItem(note, 0) ||
        ItemWindows.Build(box) is not ItemInventoryWindow grid || grid.Layout.VisibleWidth(0) != 3 ||
        ItemWindows.Build(kit) is not ItemPanelWindow { Width: 140, Height: 40 } ||
        ItemWindows.Build(box.Get<IItemStorageAccess>().GetSlot(0).Item) is not ItemPageWindow { PageCount: 2 } ||
        ItemWindows.Build(tablets) is not ItemInventoryWindow)
        throw new Exception("The add-on box, custom panel, nested document, or unaffected container lost its view.");

    var stock = new ContentRegistration(new ItemRegistry(), events);
    stock.Load(new ContentMod[] { new BaseGameContent() });
    using var native = stock.ItemFactory.Create(printerId);
    if (((ItemInventoryWindow)ItemWindows.Build(native)).Commands is not IItemPanelCommands ||
        ReferenceEquals(native.Get<IItemWindow>(), printer.Get<IItemWindow>()))
        throw new Exception("The window override leaked into another load.");
    Console.WriteLine("Item windows passed: external registration, printer action, restore, custom box and document, independent batch.");
}

static void CheckItemEdits(EventBus events)
{
    var items = new ItemRegistry();
    var registration = new ContentRegistration(items, events);
    ItemCategoryDefinition a = null, b = null;
    var id = ResourceId.Parse("ps::item/tool");
    var original = new ItemDefinition(id, ShapeGrid.SingleCell);
    var final = new ItemDefinition(id, ShapeGrid.SingleCell);
    var extra = new ItemDefinition(ResourceId.Parse("addon::item/spare"), ShapeGrid.SingleCell);
    var destination = ResourceId.Parse("ps::outside_destination/yard");
    ItemWriter expired = null;
    Setting<int> setting = null;
    int value = -1;

    var vanilla = new Mod("ps", plan => {
        plan.OnRegister(BuiltInFlows.Settings, w => {
            setting = w.RegisterSetting("v", 4);
            Expect<InvalidOperationException>(() => w.Categories.Register(ResourceId.Parse("ps::category/bypass")));
        });
        plan.OnRegister(BuiltInFlows.Categories, w => { a = w.RegisterCategory("a"); b = w.RegisterCategory("b"); });
        plan.OnRegister(BuiltInFlows.Items, w => {
            original.AddCategory(a);
            w.Register(original);
            expired = w;
            if (items.TryGet(id, out _) || !ReferenceEquals(w.Items.Get(id), original))
                throw new Exception("Unpublished definitions escaped into the runtime registry.");
            Task.Run(() => Expect<InvalidOperationException>(() => w.RemoveItem(id))).GetAwaiter().GetResult();
            Expect<InvalidOperationException>(() => items.Remove(id));
            Expect<InvalidOperationException>(() => items.Register(final));
            Expect<InvalidOperationException>(() => items.Clear());
        });
        plan.OnRegister(BuiltInFlows.OutsideDestinations, w => w.Register(new OutsideDestinationDefinition(destination, "first", _ => { })));
    });
    var addon = new Mod("addon", plan => {
        plan.OnPostRegister(BuiltInFlows.Items, w => {
            Expect<InvalidOperationException>(() => expired.RemoveItem(id));
            final.AddCategory(b);
            w.Register(final);
            original.AddCategory(b);
            w.Register(extra);
            extra.AddCategory(a);
            final.AddCategory(a);
            int outer = 0, inner = 0;
            Expect<KeyNotFoundException>(() => w.ForCategories(_ => { }, a.Id, ResourceId.Parse("ps::category/missing")));
            w.ForCategories(d => {
                if (ReferenceEquals(d, original)) throw new Exception("Replaced item is still indexed.");
                outer++;
                w.ForCategories(_ => inner++, a.Id, b.Id);
            }, a.Id, b.Id, a.Id);
            if (outer != 2 || inner != 4 || !w.RemoveItem(extra.Id) || w.RemoveItem(extra.Id))
                throw new Exception("Category deduplication, nested selection or removal failed.");
            final.RemoveCategory(a);
            w.ForCategories(_ => throw new Exception("Removed membership is still indexed."), a.Id);
            int current = 0;
            w.ForCategories(d => { if (ReferenceEquals(d, final)) current++; }, b.Id);
            if (current != 1) throw new Exception("Final membership missing.");
        });
        plan.OnRegister(BuiltInFlows.OutsideDestinations, w => w.Register(new OutsideDestinationDefinition(destination, "second", _ => { })));
        plan.OnPostRegister(BuiltInFlows.OutsideDestinations, w => {
            w.Register(new OutsideDestinationDefinition(destination, "final", _ => { }));
            w.ReplaceHandler(setting, v => value = v);
        });
    });
    registration.Load(new[] { addon, vanilla });
    registration.Settings.ApplyStartup();
    using var actual = registration.ItemFactory.Create(id);
    if (!ReferenceEquals(actual.Definition, final) || actual.Definition.Id.Source != ResourceId.VanillaSource ||
        items.TryGet(extra.Id, out _) || value != 4 || registration.Results.Get(BuiltInFlows.OutsideDestinations)[0].Name != "final" ||
        registration.Conflicts.Count != 1 || !registration.Conflicts[0].TargetId.Equals(destination))
        throw new Exception("Published namespace, store, shop override or late edit is wrong.");
}

static void CheckFailedPublication(EventBus events)
{
    var id = ResourceId.Parse("probe::item/tool");
    var previous = new ItemDefinition(id, ShapeGrid.SingleCell);
    var items = new ItemRegistry();
    items.Register(previous);
    var batch = new ContentRegistration(items, events);
    var key = new ContentFlow<ContentContext, int>(ResourceId.Parse("probe::flow/value"));
    var calls = new List<string>();
    Expect<FormatException>(() => batch.Load(new[] {
        new Mod("ps"), new Mod("probe", plan => {
            plan.Define(key, () => new ProbeHandler(results => {
                if (results.Get(key) != 7 || ReferenceEquals(results.Get(BuiltInFlows.Items).Get(id), previous))
                    throw new Exception("Final binding missed completed results.");
                calls.Add("publish");
                throw new FormatException("Invalid content.");
            }, () => calls.Add("release"))).Before(BuiltInFlows.Items);
            plan.OnRegister(BuiltInFlows.Items, items => items.Register(new ItemDefinition(id, ShapeGrid.SingleCell)));
        }, _ => calls.Add("setup"))
    }));
    if (string.Join(",", calls) != "setup,publish,release" || batch.Phase != ContentPhase.Failed)
        throw new Exception("Failed batch did not close in order.");
    if (!ReferenceEquals(batch.Items.Get(id), previous)) throw new Exception("Failed batch replaced the published definition.");
    Expect<InvalidOperationException>(() => batch.Results.Get(key));
    Expect<InvalidOperationException>(() => batch.ItemFactory.Create(id));
}

static void Expect<T>(Action action) where T : Exception
{
    try { action(); } catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}
sealed class SeedTrait : IItemComponent
{
    internal IPlantGene Gene { get; }
    internal SeedTrait(IPlantGene gene) { Gene = gene; }
}
sealed class Mod : ContentMod
{
    private readonly Action<RegistrationPlan> configure;
    private readonly Action<ContentContext> setup;
    internal Mod(string name, Action<RegistrationPlan> configure = null, Action<ContentContext> setup = null,
        params string[] dependencies) : base(name, dependencies)
    { this.configure = configure; this.setup = setup; }
    public override void ConfigureRegistration(RegistrationPlan plan) => configure?.Invoke(plan);
    public override void PostSetupContent(ContentContext context) => setup?.Invoke(context);
}
sealed class PrivateReveal : ProbablyOverhaul.Presentation.ITextEffect
{
    public ProbablyOverhaul.Presentation.ITextPlayback Start(TMPro.TMP_Text label) =>
        ProbablyOverhaul.Presentation.TextEffect.Typewriter.Start(label);
}
sealed class ProbeHandler : IContentFlowHandler<ContentContext, int>, IContentFlowPublisher, IDisposable
{
    private readonly Action<FlowResults> publish;
    private readonly Action release;
    public ProbeHandler(Action<FlowResults> publish, Action release) { this.publish = publish; this.release = release; }
    public ContentContext OpenWriter(ContentContext context) => context;
    public int Complete() => 7;
    public void Publish(FlowResults results) => publish(results);
    public void Dispose() => release();
}
