using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Orchard;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Nutrition;
using SeedPacks;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Upgrades;
using ProbablyOverhaul.Dialogue;

using var bus = new EventBus(error => throw error);
BetaExtensionChecks.Run(bus);
{
    if (SaveCompatibility.CompareGameVersions("VERSION 100-Rev16", "VERSION 100-Rev13") != VersionRelation.Downgrade ||
        SaveCompatibility.CompareGameVersions("VERSION 100-Rev13", "VERSION 100-Rev16") != VersionRelation.Upgrade ||
        SaveCompatibility.CompareGameVersions("VERSION 100-Rev16", "VERSION 101-Rev2") != VersionRelation.Upgrade ||
        SaveCompatibility.CompareGameVersions("100-Rev13", "VERSION 100-Rev13") != VersionRelation.Equal ||
        SaveCompatibility.CompareGameVersions("1.0.2", "1.0.10") != VersionRelation.Upgrade ||
        SaveCompatibility.CompareGameVersions("1.1.0-rev1", "1.0.0-rev13") != VersionRelation.Downgrade ||
        SaveCompatibility.CompareGameVersions("custom-a", "custom-b") != VersionRelation.Different ||
        SaveCompatibility.CompareGameVersions(null, "VERSION 100-Rev13") != VersionRelation.Unknown)
        throw new Exception("SaveCompatibility.CompareGameVersions failed.");
    if (SaveCompatibility.CompareSemVer("0.1.0+stable.100-rev13", "0.1.0+beta.100-rev16") != VersionRelation.Equal ||
        SaveCompatibility.CompareSemVer("0.2.0", "0.2.0-beta.1") != VersionRelation.Downgrade ||
        SaveCompatibility.CompareSemVer("0.2.0-beta.2", "0.2.0-beta.10") != VersionRelation.Upgrade ||
        SaveCompatibility.CompareSemVer("0.2.0-nightly.20261209", "0.2.0-nightly.20261208") != VersionRelation.Downgrade ||
        SaveCompatibility.CompareSemVer("0.1.2-hotfix.4", "0.1.2-hotfix.5") != VersionRelation.Upgrade ||
        SaveCompatibility.CompareSemVer("", "0.1.0") != VersionRelation.Unknown)
        throw new Exception("SaveCompatibility.CompareSemVer failed.");
    string saveDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "po-save-compat-" + Guid.NewGuid().ToString("N"));
    try
    {
        var lib = new RunSaveLibrary(saveDir);
        var legacySlot = Guid.NewGuid();
        var modernSlot = Guid.NewGuid();
        var scenario = ResourceId.Parse("ps::scenario/apprentice");
        lib.Save(legacySlot, new Newtonsoft.Json.Linq.JObject { ["day"] = 1 }, 1, 100, scenario, "VERSION 100-Rev16", "zh-CN", 2);
        var currentRev16 = new SaveEnvironment("VERSION 100-Rev16", "0.2.0+beta.100-rev16",
            new[] { new SavedModEntry("mod.a", "Mod A", "1.0.0") });
        var legacyRev = lib.ListSlots().Single(s => s.Id == legacySlot).Latest;
        if (legacyRev.Mods != null || SaveCompatibility.Compare(legacyRev.Environment, currentRev16).Severity != SaveCompatibilitySeverity.Compatible)
            throw new Exception("Legacy save without poVersion/mods should remain compatible when game version matches.");
        var currentRev13 = new SaveEnvironment("VERSION 100-Rev13", "0.2.0+stable.100-rev13", Array.Empty<SavedModEntry>());
        if (SaveCompatibility.Compare(legacyRev.Environment, currentRev13).Severity != SaveCompatibilitySeverity.Danger)
            throw new Exception("Game version downgrade on legacy save must report Danger.");
        lib.Save(modernSlot, new Newtonsoft.Json.Linq.JObject { ["day"] = 2 }, 2, 250, scenario, "VERSION 100-Rev16", "zh-CN", 2,
            "0.2.0-beta.1+beta.100-rev16", new[]
            {
                new SavedModEntry("mod.missing", "Missing Mod", "1.0.0"),
                new SavedModEntry("mod.changed", "Old Name", "1.0.0"),
                new SavedModEntry("mod.same", "Same", "2.0.0")
            });
        var modernRev = lib.ListSlots().Single(s => s.Id == modernSlot).Latest;
        var currentModern = new SaveEnvironment("VERSION 101-Rev2", "0.2.0+beta.101-rev2", new[]
        {
            new SavedModEntry("mod.changed", "New Name", "1.1.0"),
            new SavedModEntry("mod.same", "Same", "2.0.0"),
            new SavedModEntry("mod.added", "Added Mod", "0.5.0")
        });
        var diff = SaveCompatibility.Compare(modernRev.Environment, currentModern);
        if (diff.Severity != SaveCompatibilitySeverity.Notice ||
            diff.GameVersion != VersionRelation.Upgrade ||
            diff.FrameworkVersion != VersionRelation.Upgrade ||
            diff.MissingMods.Count != 1 || diff.MissingMods[0].Id != "mod.missing" ||
            diff.AddedMods.Count != 1 || diff.AddedMods[0].Id != "mod.added" ||
            diff.ChangedMods.Count != 1 || diff.ChangedMods[0].DisplayName != "New Name" || diff.ChangedMods[0].Relation != VersionRelation.Upgrade)
            throw new Exception("Modern save environment diff mismatch.");
        var emptyModsSlot = Guid.NewGuid();
        lib.Save(emptyModsSlot, new Newtonsoft.Json.Linq.JObject { ["day"] = 1 }, 1, 0, scenario, "VERSION 101-Rev2", "en", 1,
            "0.2.0", Array.Empty<SavedModEntry>());
        var emptyRev = lib.ListSlots().Single(s => s.Id == emptyModsSlot).Latest;
        if (emptyRev.Mods == null || emptyRev.Mods.Count != 0 ||
            SaveCompatibility.Compare(emptyRev.Environment, currentModern).AddedMods.Count != 3)
            throw new Exception("Recorded empty mod list must stay distinct from missing legacy metadata.");
        var metaA = new SaveEnvironment("VERSION 101-Rev2", "0.2.0", new[] { new SavedModEntry("mod.x", "X", "1.0.0+a") });
        var metaB = new SaveEnvironment("VERSION 101-Rev2", "0.2.0", new[] { new SavedModEntry("mod.x", "X", "1.0.0+b") });
        if (SaveCompatibility.Compare(metaA, metaB).Severity != SaveCompatibilitySeverity.Compatible)
            throw new Exception("Build-metadata-only mod version change must compare as Compatible.");
    }
    finally
    {
        if (System.IO.Directory.Exists(saveDir)) System.IO.Directory.Delete(saveDir, true);
    }
}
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
    int windowsOpened = 0;
    windows.Opened += _ => windowsOpened++;
    var phone = (WindowExtension.Reader)windows.Open(WindowExtension.Phone);
    var item = registration.ItemFactory.Create(WindowExtension.Item);
    var window = (WindowExtension.Reader)((ItemHostedWindow)ItemWindows.Build(item)).Window;
    windows.Mount(window);
    windows.Update(.01);
    if (window.Item != item || !ReferenceEquals(windows.Top, window) || window.Frames != 1 || phone.Frames != 1 || windowsOpened != 2)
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
CheckLootTableExtensions(bus);
CheckFinisherExtensions(bus);
CheckEquipmentSocketExtensions(bus);
CheckInteractionAndEquippableFlows(bus);
CheckTooltipContextAppraisalAndAssets(bus);
CheckWaterTreatmentBottlesRefrigerationAndWorkstations(bus);
CheckAquacultureAndAgricultureHooks(bus);
CheckManufacturingAndMachineHooks(bus);
CheckStoryTradeSecurityAndUiHooks(bus);
CheckPlaytestRestorations(bus);
CheckBatchAndVisitorRestorations(bus);
CheckOpenFrameworkExtensionsBatch5(bus);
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
    var uncategorized = new ItemDefinition(ResourceId.Parse("addon::item/uncategorized"), ShapeGrid.SingleCell);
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
            Expect<InvalidOperationException>(() => w.ForAllItems(_ => { }));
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
            w.Register(uncategorized);
            var visitedAll = new List<ItemDefinition>();
            w.ForAllItems(d => {
                if (ReferenceEquals(d, original)) throw new Exception("Replaced item is still enumerated.");
                visitedAll.Add(d);
            });
            if (visitedAll.Count != 2 || !visitedAll.Contains(final) || !visitedAll.Contains(uncategorized))
                throw new Exception("ForAllItems failed to visit uncategorized or current definitions.");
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

static void CheckLootTableExtensions(EventBus events)
{
    var extraMaterialId = ResourceId.Parse("lootmod::item/extra_scrap");
    var extraMedicalId = ResourceId.Parse("lootmod::item/auto_pipette");
    var customEntryKey = ResourceId.Parse("lootmod::loot_entry/auto_pipette");
    DefinitionWriter<IItemLootTable> expiredWriter = null;
    WeightedItemLootTable materialPool = null;
    CrateLootTable medicalCrate = null;
    double originalMaterialTotal = 0;
    int originalMedicalCount = 0;

    var lootMod = new Mod("lootmod", plan =>
    {
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            w.Register(new ItemDefinition(extraMaterialId, ShapeGrid.SingleCell));
            w.Register(new ItemDefinition(extraMedicalId, ShapeGrid.SingleCell));
        });
        plan.OnPostRegister(ShopLoot.Tables, (writer, results) =>
        {
            expiredWriter = writer;
            var items = results.Get(BuiltInFlows.Items);
            writer.Edit<WeightedItemLootTable>(ShopLoot.Material, pool =>
            {
                materialPool = pool;
                originalMaterialTotal = pool.TotalWeight;
                pool.AddRelative(0.25, WeightedItemLootTable.Item(items.Get(extraMaterialId)));
            });
            writer.Edit<CrateLootTable>(ShopLoot.CrateMedical, crate =>
            {
                medicalCrate = crate;
                originalMedicalCount = crate.Entries.Count;
                var surgeryKey = ResourceId.Parse("ps::item/surgery_tool");
                if (!crate.InsertAfter(surgeryKey, new CrateLootEntry(-1, WeightedItemLootTable.Item(items.Get(extraMedicalId)), key: customEntryKey)))
                    throw new Exception("Expected surgery_tool anchor in medical crate.");
            });
        });
        plan.OnRegister(BuiltInFlows.OutsideDestinations, _ =>
        {
            Expect<InvalidOperationException>(() => expiredWriter.Edit<WeightedItemLootTable>(ShopLoot.Material, _ => { }));
            Expect<InvalidOperationException>(() => materialPool.Add(1, (f, _) => f.Create(extraMaterialId)));
            Expect<InvalidOperationException>(() => medicalCrate.Add(CrateLootEntry.Guaranteed((f, _) => f.Create(extraMedicalId))));
        });
    });

    var registration = new ContentRegistration(new ItemRegistry(), events);
    registration.Load(new ContentMod[] { new BaseGameContent(), lootMod });

    var tables = registration.Results.Get(ShopLoot.Tables);
    foreach (var id in new[] {
        ShopLoot.DumpingGround, ShopLoot.DumpingGroundNonJunk, ShopLoot.Junk, ShopLoot.Material,
        ShopLoot.T1Module, ShopLoot.T2Module, ShopLoot.Tool, ShopLoot.Household,
        ShopLoot.MakeshiftWeapon, ShopLoot.PackedFood, ShopLoot.MedicalSupplies,
        ShopLoot.CrateEvidence, ShopLoot.CrateMedical, ShopLoot.CrateSecurity,
        ShopLoot.CrateService, ShopLoot.CrateEngineering })
    {
        if (!tables.ContainsKey(id)) throw new Exception("Missing registered loot table: " + id);
    }

    if (System.Math.Abs(materialPool.TotalWeight - originalMaterialTotal * 1.25) > 1e-9)
        throw new Exception("AddRelative did not scale against original pool weight.");

    // 0.66 picks material from dumping_ground (junk=0.65, material=0.15); 0.90 picks the +25% appended entry.
    using (var dumpDrop = tables[ShopLoot.DumpingGround].Roll(registration.ItemFactory, new SequenceRandom(0.66, 0.90)))
    {
        if (dumpDrop == null || !dumpDrop.Definition.Id.Equals(extraMaterialId))
            throw new Exception("Extended material pool did not propagate into dumping_ground.");
    }

    int surgeryIndex = medicalCrate.FindIndex(ResourceId.Parse("ps::item/surgery_tool"));
    int insertedIndex = medicalCrate.FindIndex(customEntryKey);
    int chemIndex = medicalCrate.FindIndex(ResourceId.Parse("ps::item/common_chemical"));
    if (medicalCrate.Entries.Count != originalMedicalCount + 1 || surgeryIndex < 0 ||
        insertedIndex != surgeryIndex + 1 || chemIndex != insertedIndex + 1)
        throw new Exception("CrateLootTable.InsertAfter did not place entry in exact sequence.");

    using (var box = tables[ShopLoot.CrateMedical].Roll(registration.ItemFactory, new SequenceRandom(0.5)))
    {
        bool hasAutoPipette = false;
        foreach (var child in box.Components.Contents.PhysicalChildren)
            if (child.Definition.Id.Equals(extraMedicalId)) { hasAutoPipette = true; break; }
        if (!hasAutoPipette) throw new Exception("Inserted medical crate entry did not spawn inside crate.");
    }

    Expect<InvalidOperationException>(() => materialPool.SetWeight(0, 1));
    Expect<InvalidOperationException>(() => medicalCrate.RemoveAt(0));

    var stock = new ContentRegistration(new ItemRegistry(), events);
    stock.Load(new ContentMod[] { new BaseGameContent() });
    var stockMaterial = (WeightedItemLootTable)stock.Results.Get(ShopLoot.Tables)[ShopLoot.Material];
    var stockCrate = (CrateLootTable)stock.Results.Get(ShopLoot.Tables)[ShopLoot.CrateMedical];
    if (stockMaterial.Entries.Count != materialPool.Entries.Count - 1 || stockCrate.FindIndex(customEntryKey) >= 0)
        throw new Exception("Loot table edits leaked into an independent batch.");
    Console.WriteLine("Loot table registration and pre-freeze extension checks passed.");
}

static void CheckEquipmentSocketExtensions(EventBus events) => EquipmentFlowChecks.Run(events);

static void CheckInteractionAndEquippableFlows(EventBus events) => InteractionFlowChecks.Run(events);

static void CheckFinisherExtensions(EventBus events)
{
    var zeroLossId = ResourceId.Parse("finisher::finishing_recipe/zero_loss");
    var defaultWrapId = ResourceId.Parse("finisher::finishing_recipe/wrapped_loss");
    var multiId = ResourceId.Parse("finisher::finishing_recipe/multi_tablet");
    var zeroLossProduct = ResourceId.Parse("finisher::item/pure_pill");
    var tabletProduct = ResourceId.Parse("finisher::item/chlorine_tablet");
    int commits = 0, createdCount = 0;
    ProbablyOverhaul.Chemistry.FinishingRecipe publishedZero = null;
    var registration = new ContentRegistration(new ItemRegistry(), events);
    var customMod = new FinisherExtensionMod(zeroLossId, defaultWrapId, multiId, zeroLossProduct, tabletProduct,
        r => publishedZero = r, itemsCreated => { commits++; createdCount = itemsCreated.Count; });
    registration.Load(new ContentMod[] { new BaseGameContent(), customMod });

    Expect<InvalidOperationException>(() => publishedZero.ApplyExportMachineLoss = null);
    Expect<InvalidOperationException>(() => publishedZero.PrepareBatch = null);

    using var finisherItem = registration.ItemFactory.Create(ResourceId.Parse("ps::item/chem_finisher"));
    var exportMachine = finisherItem.Get<ProbablyOverhaul.Chemistry.IChemicalExportMachine>();
    var finisher = finisherItem.Get<ProbablyOverhaul.Chemistry.IChemicalFinisher>();
    if (!ReferenceEquals(exportMachine, finisher) || exportMachine.Loss != 12)
        throw new Exception("ChemicalFinisher did not expose both IChemicalExportMachine and IChemicalFinisher.");

    var catalog = registration.Chemicals;
    var extract = catalog.Get(ResourceId.Parse("ps::chemical/dream_cap_extract"));
    var water = catalog.Get(ResourceId.Parse("ps::chemical/water"));
    var contaminant = catalog.Get(ResourceId.Parse("ps::chemical/physical_contaminant"));

    using var bottle = registration.ItemFactory.Create(ResourceId.Parse("ps::item/med_bottle_red"));
    var input = bottle.Get<ProbablyOverhaul.Chemistry.ILiquidContainer>();
    var liquid = new ProbablyOverhaul.Chemistry.GameLiquid(catalog, 20, new[] {
        new ProbablyOverhaul.Chemistry.ChemicalAmount(extract, 4000) });
    if (!input.SetContents(liquid) || !finisherItem.Storage.TryPutItem(bottle, 0))
        throw new Exception("Could not load finisher bottle.");

    if (!finisher.Select(zeroLossId) || finisher.Preview.PurityPercent != 100 || finisher.Preview.PurityReduction != 0 ||
        !finisher.TryFinish() || input.Contents.Volume != 2000)
        throw new Exception("Zero-loss ApplyExportMachineLoss failed in preview or finish.");
    var zeroItem = new List<IGameItem>(finisherItem.Get<IItemContents>().PhysicalChildren)
        .Find(it => it.Definition.Id.Equals(zeroLossProduct));
    if (zeroItem == null || zeroItem.Get<ProbablyOverhaul.Chemistry.IFinishedChemical>().Composition.GetAmount(contaminant) != 0 ||
        zeroItem.Get<ProbablyOverhaul.Chemistry.IFinishedChemical>().Composition.GetAmount(extract) != 2000)
        throw new Exception("Zero-loss output did not retain full purity without contaminant.");

    if (!finisher.Select(defaultWrapId) || System.Math.Abs(finisher.Preview.PurityReduction - 12d) >= 0.01 ||
        !finisher.TryFinish() || input.Contents.Volume != 0)
        throw new Exception("Custom ApplyExportMachineLoss could not delegate to IChemicalExportMachine.ApplyMachineLoss.");
    var wrappedItem = new List<IGameItem>(finisherItem.Get<IItemContents>().PhysicalChildren)
        .FindAll(it => it.Definition.Id.Equals(zeroLossProduct)).Find(it => !ReferenceEquals(it, zeroItem));
    if (wrappedItem == null || wrappedItem.Get<ProbablyOverhaul.Chemistry.IFinishedChemical>().Composition.GetAmount(contaminant) != 240)
        throw new Exception("Delegated ApplyMachineLoss did not apply 12% impurity policy.");

    for (int s = 17; s < 41; s++)
        if (finisherItem.Storage.TryExportItem(s, out var exported)) exported.Destroy();

    var noWater = new ProbablyOverhaul.Chemistry.GameLiquid(catalog, 20, new[] {
        new ProbablyOverhaul.Chemistry.ChemicalAmount(extract, 1000) });
    if (!input.SetContents(noWater) || !finisher.Select(multiId) ||
        finisher.Preview.Count != 0 || finisher.Preview.StatusText != "needs_water" ||
        finisher.TryFinish() || commits != 0 || input.Contents.Volume != 1000)
        throw new Exception("Custom PrepareBatch decline leaked side effects or ignored custom reason.");

    var twoBatches = new ProbablyOverhaul.Chemistry.GameLiquid(catalog, 20, new[] {
        new ProbablyOverhaul.Chemistry.ChemicalAmount(extract, 1000),
        new ProbablyOverhaul.Chemistry.ChemicalAmount(water, 1000) });
    if (!input.SetContents(twoBatches)) throw new Exception("Could not refill finisher bottle.");
    for (int i = 0; i < 22; i++)
        if (!finisherItem.Storage.TryPutItem(registration.ItemFactory.Create(tabletProduct), 17 + i))
            throw new Exception("Could not fill tray blocker.");
    if (finisher.Preview.Count != 0 || finisher.Preview.Status != "output_full" ||
        finisher.TryFinish() || commits != 0 || input.Contents.Volume != 2000)
        throw new Exception("Multi-output batch accepted partial output space.");

    if (!finisherItem.Storage.TryExportItem(17 + 21, out var removed)) throw new Exception("Could not free tray slot.");
    removed.Destroy();
    if (finisher.AvailableBatches() != 1 || finisher.Preview.Count != 1 || commits != 0 || input.Contents.Volume != 2000)
        throw new Exception("Preview triggered commit or liquid consumption.");

    if (!finisher.TryFinish() || input.Contents.Volume != 1000 || commits != 1 || createdCount != 3)
        throw new Exception("TryFinish did not atomically produce 3 outputs and run OnCommit once.");
    Console.WriteLine("Chemical finisher export loss, multi-output preview, and atomic commit checks passed.");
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
sealed class SequenceRandom : Random
{
    private readonly double[] samples;
    private int index;
    public SequenceRandom(params double[] samples) => this.samples = samples;
    public override double NextDouble() => index < samples.Length ? samples[index++] : samples[samples.Length - 1];
}
sealed class FinisherExtensionMod : ContentMod
{
    private readonly ResourceId zeroLossId, defaultWrapId, multiId, zeroLossProduct, tabletProduct;
    private readonly Action<ProbablyOverhaul.Chemistry.FinishingRecipe> capture;
    private readonly Action<IReadOnlyList<IGameItem>> onCommit;
    internal FinisherExtensionMod(ResourceId zeroLossId, ResourceId defaultWrapId, ResourceId multiId,
        ResourceId zeroLossProduct, ResourceId tabletProduct,
        Action<ProbablyOverhaul.Chemistry.FinishingRecipe> capture, Action<IReadOnlyList<IGameItem>> onCommit)
        : base("finisher")
    {
        this.zeroLossId = zeroLossId; this.defaultWrapId = defaultWrapId; this.multiId = multiId;
        this.zeroLossProduct = zeroLossProduct; this.tabletProduct = tabletProduct;
        this.capture = capture; this.onCommit = onCommit;
    }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        IReadOnlyList<ItemLabelChoice> grades = null;
        ProbablyOverhaul.I18n.TextRef purityTitle = null;
        ProbablyOverhaul.Chemistry.Chemical extract = null, water = null;
        plan.OnRegister(ProbablyOverhaul.Chemistry.FinishingRecipe.Definitions, writer =>
        {
            var texts = writer.Texts.ForSource(Source);
            grades = Array.AsReadOnly(new[] { new ItemLabelChoice("standard", texts.Bind(zeroLossProduct, "grade", "Standard"), 0) });
            purityTitle = texts.Bind(zeroLossProduct, "title", "Purity");
            extract = writer.Chemicals.Get(ResourceId.Parse("ps::chemical/dream_cap_extract"));
            water = writer.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
            var art = new ShopSpriteReference("Items/itematlas", "dream_dust");
            ProbablyOverhaul.Chemistry.FinishingQuote Quote(ProbablyOverhaul.Chemistry.IItemLiquid _, long value) => new(grades[0].Caption, value);

            var zero = new ProbablyOverhaul.Chemistry.FinishingRecipe(zeroLossId, zeroLossProduct,
                texts.Bind(zeroLossId, "name", "Pure"), 2000, true, extract, art, ShapeGrid.SingleCell, Quote)
            { ApplyExportMachineLoss = static (_, _) => { } };
            var wrap = new ProbablyOverhaul.Chemistry.FinishingRecipe(defaultWrapId, zeroLossProduct,
                texts.Bind(defaultWrapId, "name", "Wrapped"), 2000, true, extract, art, ShapeGrid.SingleCell, Quote)
            {
                ApplyExportMachineLoss = static (dose, machine) =>
                    machine.Get<ProbablyOverhaul.Chemistry.IChemicalExportMachine>().ApplyMachineLoss(dose)
            };
            var needWater = texts.Bind(multiId, "needs_water", "needs_water");
            var multi = new ProbablyOverhaul.Chemistry.FinishingRecipe(multiId, tabletProduct,
                texts.Bind(multiId, "name", "Tablets"), 1000, false, extract, art, ShapeGrid.SingleCell, Quote)
            {
                PrepareBatch = ctx =>
                {
                    if (ctx.Remaining.GetAmount(extract) < 500 || ctx.Remaining.GetAmount(water) < 500)
                        return ProbablyOverhaul.Chemistry.FinishingBatch.Decline(needWater);
                    var dose = ctx.WithdrawDose(1000);
                    return ProbablyOverhaul.Chemistry.FinishingBatch.Produce(Quote(dose.Contents, ctx.BaseValue),
                        dose.Contents, extract, onCommit, ctx.Output(), ctx.Output(), ctx.Output());
                }
            };
            writer.Register(zero);
            writer.Register(wrap);
            writer.Register(multi);
            capture(zero);
        });
        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            writer.Register(new ItemDefinition(zeroLossProduct, ShapeGrid.SingleCell, b =>
                b.Add<ProbablyOverhaul.Chemistry.IFinishedChemical>(
                    new TestFinishedProduct(writer.Chemicals, extract, 2000, grades, purityTitle))) { DefaultUnitValue = 50 });
            writer.Register(new ItemDefinition(tabletProduct, ShapeGrid.SingleCell) { DefaultUnitValue = 15 });
        });
    }
}
sealed class TestFinishedProduct : ItemComponent, ProbablyOverhaul.Chemistry.IFinishedChemical
{
    private readonly ProbablyOverhaul.Chemistry.GameLiquid sample;
    private readonly int expectedVolume;
    public TestFinishedProduct(ProbablyOverhaul.Chemistry.ChemicalCatalog catalog, ProbablyOverhaul.Chemistry.Chemical active,
        int volume, IReadOnlyList<ItemLabelChoice> choices, ProbablyOverhaul.I18n.TextRef title)
    {
        sample = new ProbablyOverhaul.Chemistry.GameLiquid(catalog);
        ActiveIngredient = active;
        expectedVolume = volume;
        Choices = choices;
        Title = title;
    }
    public ProbablyOverhaul.Chemistry.IComposableMatter Composition => sample;
    public ProbablyOverhaul.Chemistry.Chemical ActiveIngredient { get; }
    public int ActualGrade => 0;
    public int LabelGrade => 0;
    public int EffectiveGrade => 0;
    public bool PurityExposed => false;
    public ResourceId LabelId => new("finisher", "label", "grade");
    public ProbablyOverhaul.Dialogue.DialogueText Title { get; }
    public IReadOnlyList<ItemLabelChoice> Choices { get; }
    public string SelectedId => "standard";
    public bool TrySelect(string id) => id == SelectedId;
    public bool TryExposePurity() => false;
    public void SetBatch(ProbablyOverhaul.Chemistry.IItemLiquid batch)
    {
        if (batch.Volume != expectedVolume) throw new ArgumentException("Unexpected batch volume.");
        sample.CopyFrom(batch);
    }
    public bool MatchLabel() => false;
}

internal static class EquipmentFlowChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException("Check failed: " + message); }
    private static void RequireThrew<T>(Action action, string message) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name + ": " + message);
    }

    private sealed class MockEquipmentSprites : ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource
    {
        public readonly List<ResourceId> Prepared = new();
        public void Prepare(ResourceId id) => Prepared.Add(id);
        public ProbablyOverhaul.Unity.Visuals.RenderLayerContent GetLayer(ResourceId id) => default;
    }

    internal static void Run(EventBus events)
    {
        var modGunId = ResourceId.Parse("gunmod::item/neon_pistol");
        var modFrameId = ResourceId.Parse("gunmod::item/neon_pistol_frame");
        var charmId = ResourceId.Parse("gunmod::item/tactical_charm");
        var charmSocket = ResourceId.Parse("gunmod::equipment_socket/charm");
        var charmSprite = ResourceId.Parse("gunmod::sprite/charm_installed");
        var gunBodySprite = ResourceId.Parse("gunmod::sprite/neon_pistol");
        var glockId = ResourceId.Parse("ps::item/glock_receiver");
        var rdsId = ResourceId.Parse("ps::item/rds");
        var silencerId = ResourceId.Parse("ps::item/silencer");
        var partId = ResourceId.Parse("ps::item/gun_part");

        EquipmentSocketLayoutWriter capturedLayoutWriter = null;
        EquipmentSocketLayout capturedLayout = null;
        EquipmentArtworkWriter capturedArtWriter = null;
        EquipmentArtworkCatalog publishedArt = null;
        EquipmentSocketCatalog publishedLayouts = null;
        var sprites = new MockEquipmentSprites();

        var registry = new ItemRegistry();
        var registration = new ContentRegistration(registry, events);
        var baseMod = new BaseGameContent();
        var authorMod = new CustomEquipmentMod(modGunId, modFrameId, charmId, charmSocket, charmSprite, gunBodySprite,
            sprites, w => capturedLayoutWriter = w, l => capturedLayout = l, w => capturedArtWriter = w,
            (l, a) => { publishedLayouts = l; publishedArt = a; });
        var extenderMod = new SocketExtenderMod(glockId, charmId, charmSocket, new UnityEngine.Vector2(44, -8), charmSprite);

        registration.Load(new ContentMod[] { baseMod, authorMod, extenderMod });

        Require(capturedLayout.IsFrozen, "equipment socket layout freezes on publish");
        RequireThrew<InvalidOperationException>(() => capturedLayout.Add(charmSocket), "frozen layout rejects additions");
        RequireThrew<InvalidOperationException>(() => capturedLayoutWriter.Edit(glockId, l => l.Add(charmSocket)), "closed layout writer rejects edits");
        RequireThrew<InvalidOperationException>(() => capturedArtWriter.SetPlacement(charmId, modGunId, charmSprite, default), "closed artwork writer rejects overrides");

        var glockSlots = publishedLayouts.Get(glockId);
        var neonSlots = publishedLayouts.Get(modGunId);
        Require(glockSlots.Count == 9 && glockSlots[8].SocketType.Equals(charmSocket), "extender added a 9th custom socket to vanilla glock");
        Require(neonSlots.Count == 9 && neonSlots[8].SocketType.Equals(charmSocket) && neonSlots[8].Anchor == (10, -14), "new gun keeps 8 vanilla slots plus custom 9th socket");

        var factory = new ItemFactory(registry);
        using var renderProbe = factory.Create(modGunId);
        var gunAssets = renderProbe.Get<ProbablyOverhaul.Unity.Visuals.IRenderAssets>();
        Require(gunAssets != null && gunAssets.Layers.Count == 10 && gunAssets.Layers[0].Id == "socket_0" &&
            gunAssets.Layers[1].Id == "body" && gunAssets.Layers[9].Id == "socket_8",
            "BindGun builds dynamic layers ordered around body including extended slots");
        Require(sprites.Prepared.Contains(gunBodySprite) && sprites.Prepared.Contains(charmSprite),
            "artwork registration prepares both gun body and attachment sprites");

        using var holder = factory.Create(ResourceId.Parse("gunmod::item/test_tray"));
        var bag = holder.Get<IItemGridStorage>();
        using var frame = factory.Create(modFrameId);
        using var spare = factory.Create(partId);
        frame.Get<IPrintedProduct>().FinishPrint(25);
        Require(bag.TryPutItem(frame, 0), "place frame into container");
        frame.Shape.Flip.Flipped = true;
        Require(frame.Get<IItemDropTarget>().OnDropItem.Invoke(spare, ItemDropPhase.Use) == ItemDropResult.Accept, "assemble custom frame with vanilla gun_part");
        var assembled = bag.GetSlot(0).Item;
        Require(assembled != null && assembled.Definition.Id.Equals(modGunId) && assembled.Shape.Flip.Flipped,
            "assembled custom firearm inherits definition and flip state");
        Require(assembled.Get<IEquipmentGrade>().Grade == EquipmentGrade.New &&
            assembled.Get<IEquipmentRatings>().Rating(EquipmentRating.Firepower) == 48,
            "assembled custom firearm carries frame print quality and grade rating formula");

        using var repairable = factory.Create(modGunId);
        repairable.Get<IEquipmentGrade>().Grade = EquipmentGrade.Fair;
        using var spareRepair = factory.Create(partId);
        Require(repairable.Get<IItemDropTarget>().OnDropItem.Invoke(spareRepair, ItemDropPhase.Use) == ItemDropResult.Accept &&
            repairable.Get<IEquipmentGrade>().Grade == EquipmentGrade.Good,
            "shared EquipmentRepair upgrades custom firearm grade");

        using var rds = factory.Create(rdsId);
        using var silencer = factory.Create(silencerId);
        using var charm = factory.Create(charmId);
        var sockets = assembled.Get<IItemSockets>().Sockets;
        Require(sockets[1].TryInstall(rds) && sockets[4].TryInstall(silencer) && sockets[8].TryInstall(charm),
            "custom firearm mounts vanilla rds, vanilla silencer, and custom 9th-slot charm");
        Require(assembled.Shape.Grid.Width == 6, "vanilla silencer Footprint expands custom firearm via IEquipmentMounts");
        var ratings = assembled.Get<IEquipmentRatings>();
        Require(ratings.Suppression == SuppressionLevel.Regular, "custom firearm picks up suppression from vanilla attachment");
        Require(ratings.Rating(EquipmentRating.Accuracy) == 71 && ratings.Rating(EquipmentRating.Style) == 82,
            "ratings compose print quality, grade, vanilla rds/silencer, and custom charm");

        // Verify resolved overlay positioning: vanilla rds on neon_pistol uses neon's Rail anchor; charm uses neon anchor + local offset
        Require(rds.TryGet<IEquipmentAttachmentOverlay>(out var rdsOverlay) &&
            rdsOverlay.TryGetOverlay(assembled, neonSlots[1], out var rdsPlacement) &&
            rdsPlacement.Offset == new UnityEngine.Vector2(28, 6),
            "vanilla attachment automatically overlays onto new gun socket anchor without pair matrix");
        Require(charm.TryGet<IEquipmentAttachmentOverlay>(out var charmOverlay) &&
            charmOverlay.TryGetOverlay(assembled, neonSlots[8], out var charmOnNeon) &&
            charmOnNeon.Offset == new UnityEngine.Vector2(12, -15),
            "custom attachment adds its own local offset to host slot anchor");
        using var glock = factory.Create(glockId);
        var glockSockets = glock.Get<IItemSockets>().Sockets;
        Require(glockSockets[8].TryInstall(factory.Create(charmId)) &&
            publishedArt.TryGetPlacement(charmId, glockId, out var charmOverride) &&
            charmOverride.Offset == new UnityEngine.Vector2(44, -8),
            "vanilla firearm receives 9th custom slot and exact per-pair artwork override");

        // Round-trip save and restore preserves all 9 sockets and computed ratings
        var saved = factory.Save(assembled);
        using var restored = factory.Restore(saved);
        Require(restored.Get<IItemSockets>().Sockets.Count == 9 &&
            restored.Get<IItemSockets>().Sockets[8].Installed?.Definition.Id.Equals(charmId) == true &&
            restored.Get<IEquipmentRatings>().Rating(EquipmentRating.Style) == 82 &&
            restored.Shape.Grid.Width == 6,
            "save and restore preserves extended custom slot and composite state");
        Console.WriteLine("Equipment open socket layout, attachment decoupling, artwork overlay, and save checks passed.");
    }

    private sealed class CustomEquipmentMod : ContentMod
    {
        private readonly ResourceId gunId, frameId, charmId, charmSocket, charmSprite, gunSprite;
        private readonly ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource sprites;
        private readonly Action<EquipmentSocketLayoutWriter> captureWriter;
        private readonly Action<EquipmentSocketLayout> captureLayout;
        private readonly Action<EquipmentArtworkWriter> captureArtWriter;
        private readonly Action<EquipmentSocketCatalog, EquipmentArtworkCatalog> captureCatalogs;

        public CustomEquipmentMod(ResourceId gunId, ResourceId frameId, ResourceId charmId, ResourceId charmSocket,
            ResourceId charmSprite, ResourceId gunSprite, ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource sprites,
            Action<EquipmentSocketLayoutWriter> captureWriter, Action<EquipmentSocketLayout> captureLayout,
            Action<EquipmentArtworkWriter> captureArtWriter, Action<EquipmentSocketCatalog, EquipmentArtworkCatalog> captureCatalogs)
            : base("gunmod")
        {
            this.gunId = gunId; this.frameId = frameId; this.charmId = charmId; this.charmSocket = charmSocket;
            this.charmSprite = charmSprite; this.gunSprite = gunSprite; this.sprites = sprites;
            this.captureWriter = captureWriter; this.captureLayout = captureLayout;
            this.captureArtWriter = captureArtWriter; this.captureCatalogs = captureCatalogs;
        }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(ProbablyOverhaul.Manufacturing.EquipmentSockets.Layouts, w =>
            {
                captureWriter(w);
                var layout = w.DefineVanilla(gunId, l => l
                    .SetAnchor(ProbablyOverhaul.Manufacturing.EquipmentSocketKind.Stock, -24, -4)
                    .SetAnchor(ProbablyOverhaul.Manufacturing.EquipmentSocketKind.Rail, 28, 6)
                    .SetAnchor(ProbablyOverhaul.Manufacturing.EquipmentSocketKind.Barrel, 70, -2)
                    .Add(charmSocket, layerOrder: 60, anchor: (10, -14)));
                captureLayout(layout);
            });
            plan.OnRegister(ProbablyOverhaul.Manufacturing.EquipmentArtwork.Placements, w =>
            {
                captureArtWriter(w);
                w.SetDefault(charmId, charmSprite, new UnityEngine.Vector2(2, -1));
            });
            plan.OnRegister(BuiltInFlows.Items, (w, results) =>
            {
                var layouts = results.Get(ProbablyOverhaul.Manufacturing.EquipmentSockets.Layouts);
                var artCatalog = results.Get(ProbablyOverhaul.Manufacturing.EquipmentArtwork.Placements);
                captureCatalogs(layouts, artCatalog);
                var statTexts = ProbablyOverhaul.Manufacturing.EquipmentStatTexts.Bind(w.Texts);

                w.Register(new ItemDefinition(ResourceId.Parse("gunmod::item/test_tray"), ShapeGrid.SingleCell, b =>
                {
                    var grid = new ItemGridContainer(b.Factory, 10, 8, static _ => true);
                    b.Add<IItemGridStorage>(grid);
                    b.Add<IItemContents>(grid);
                }));
                w.Register(new ItemDefinition(frameId, ShapeGrid.Rectangle(4, 3), b =>
                {
                    var frame = new ProbablyOverhaul.Manufacturing.EquipmentFrame(gunId, b.Factory);
                    b.Add<ProbablyOverhaul.Manufacturing.IEquipmentGrade>(frame);
                    b.Add<ProbablyOverhaul.Manufacturing.IPrintedProduct>(frame);
                    b.Add<IItemDropTarget>(frame);
                }));
                w.Register(new ItemDefinition(gunId, b =>
                {
                    var body = ShapeGrid.Rectangle(4, 3);
                    var layout = layouts.GetOrDefault(gunId);
                    var art = ProbablyOverhaul.Manufacturing.EquipmentArtwork.BindGun(sprites, gunSprite, layout, artCatalog);
                    var gun = ProbablyOverhaul.Manufacturing.EquipmentAssembly.AttachFirearm(b, body,
                        new[] { 30, 30, 30, 30, 30, 30 }, 100, ProbablyOverhaul.Manufacturing.EquipmentGrade.Good,
                        new ProbablyOverhaul.Manufacturing.EquipmentMounts((4, 0), ProbablyOverhaul.Manufacturing.EquipmentMagazineTypes.Heavy10mm, stockMount: true),
                        layout, statTexts, art);
                    b.Add<ProbablyOverhaul.Manufacturing.IFrameProduct>(gun);
                }));
                w.Register(new ItemDefinition(charmId, ShapeGrid.SingleCell, b =>
                {
                    b.Add<ProbablyOverhaul.Manufacturing.IEquipmentAttachment>(new ProbablyOverhaul.Manufacturing.EquipmentAttachment(
                        charmSocket, flat: new[] { 0, 5, 0, 0, 0, 4 }, statTexts: statTexts));
                    b.Add<ProbablyOverhaul.Manufacturing.IEquipmentAttachmentOverlay>(new ProbablyOverhaul.Manufacturing.EquipmentAttachmentArtwork(
                        charmSprite, new UnityEngine.Vector2(2, -1)));
                }));
            });
        }
    }

    private sealed class SocketExtenderMod : ContentMod
    {
        private readonly ResourceId gunId, charmId, charmSocket, charmSprite;
        private readonly UnityEngine.Vector2 overrideOffset;
        public SocketExtenderMod(ResourceId gunId, ResourceId charmId, ResourceId charmSocket, UnityEngine.Vector2 overrideOffset, ResourceId charmSprite)
            : base("addon")
        {
            this.gunId = gunId; this.charmId = charmId; this.charmSocket = charmSocket;
            this.overrideOffset = overrideOffset; this.charmSprite = charmSprite;
        }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnPostRegister(ProbablyOverhaul.Manufacturing.EquipmentSockets.Layouts, w =>
                w.Edit(gunId, l => l.Add(charmSocket, layerOrder: 60, anchor: (40, -10))));
            plan.OnRegister(ProbablyOverhaul.Manufacturing.EquipmentArtwork.Placements, w =>
                w.SetPlacement(charmId, gunId, charmSprite, overrideOffset));
        }
    }
}

internal static class InteractionFlowChecks
{
    private sealed class CustomEquippableTool : EquippableComponent
    {
        public int Previews { get; private set; }
        public int Uses { get; private set; }
        public ToolTarget LastUsedTarget { get; private set; }

        public override EquippablePreview PreviewTarget(ToolTarget target)
        {
            Previews++;
            if (target.Kind == ToolTargetKind.Empty)
                return EquippablePreview.Allow(ProbablyOverhaul.Presentation.UI.Text("Scan ambient air"), opensWindow: true);
            if (target.Kind == ToolTargetKind.Control && target.ControlKey == "shop::area/Counter")
                return EquippablePreview.Allow(ProbablyOverhaul.Presentation.UI.Text("Inspect counter surface"));
            if (target.Kind == ToolTargetKind.Item && target.IsReadOnly)
                return EquippablePreview.Deny(ProbablyOverhaul.Presentation.UI.Text("Read-only preview"));
            if (target.Kind == ToolTargetKind.Item && target.Item.Definition.Id.Id == "owned_target")
                return EquippablePreview.Allow(ProbablyOverhaul.Presentation.UI.Row(
                    ProbablyOverhaul.Presentation.UI.Text("Ready"),
                    ProbablyOverhaul.Presentation.UI.ProgressBar(1, 2)), opensWindow: true);
            return EquippablePreview.Deny();
        }

        public override bool TryUseOnTarget(ToolTarget target)
        {
            if (!PreviewTarget(target).Allowed) return false;
            Uses++;
            LastUsedTarget = target;
            return true;
        }
    }

    private sealed class ExtraInputListener : ItemComponent, IItemInputListener
    {
        public ItemInputHandlers OnInput { get; }
        public ExtraInputListener() => OnInput = new ItemInputHandlers(this);
    }

    internal static void Run(EventBus events)
    {
        var toolId = ResourceId.Parse("interact::item/scanner_wand");
        var ownedId = ResourceId.Parse("interact::item/owned_target");
        var otherId = ResourceId.Parse("interact::item/invalid_target");
        var log = new List<string>();
        bool toggled = false;

        var mod = new Mod("interact", plan => plan.OnRegister(BuiltInFlows.Items, w =>
        {
            w.Register(new ItemDefinition(toolId, ShapeGrid.SingleCell, b =>
            {
                b.Add<IEquippable>(new CustomEquippableTool());
                ItemInputListener.For(b).OnInput.Subscribe(e =>
                {
                    log.Add("first:" + e.KeyName);
                    return e.KeyName == "BlockKey" ? ItemInputResult.Block : ItemInputResult.Pass;
                });
                var second = new ExtraInputListener();
                b.Add<ExtraInputListener>(second);
                second.OnInput.Subscribe(e =>
                {
                    log.Add("second:" + e.KeyName);
                    return ItemInputResult.Pass;
                });
                ItemInteractionListener.For(b).OnInteraction.Subscribe(e =>
                {
                    log.Add("inter:" + e.Kind);
                    return e.Kind == ItemInteractionKind.LongPress || e.Kind == ItemInteractionKind.RightClick
                        ? ItemInteractionResult.Handled
                        : ItemInteractionResult.Pass;
                });
                ItemContextActions.For(b).Add(
                    (_, _) => toggled ? "Mode B" : "Mode A",
                    (_, _) => toggled = !toggled,
                    (item, player) => player.HeldItems.Contains(item));
            }));
            w.Register(new ItemDefinition(ownedId, ShapeGrid.SingleCell));
            w.Register(new ItemDefinition(otherId, ShapeGrid.SingleCell));
        }));

        var reg = new ContentRegistration(new ItemRegistry(), events);
        reg.Load(new ContentMod[] { new BaseGameContent(), mod });
        var factory = reg.ItemFactory;
        var setup = new ProbablyOverhaul.NewGame.NewGameSetup(reg.NewGame, reg.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = ProbablyOverhaul.NewGame.GameRun.Create(setup.CreateRequest(), reg);
        var runtime = new ItemRuntimeContext(events);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.SetShutterOpen(true);
        shop.QueueCustomer(new ShopVisit(ResourceId.Parse("ps::customer/thief")), next: true);
        if (!shop.TryCallNextCustomer())
            throw new InvalidOperationException("Failed to call test seller visit.");
        for (int i = 0; i < 8 && shop.Conversation.IsActive; i++) shop.Conversation.Advance();

        var storage = shop.GetGrid(ShopArea.Storage);
        IGameItem customerGoods = null;
        foreach (var offer in shop.CustomerStock) { customerGoods = offer; break; }
        if (customerGoods == null)
            throw new InvalidOperationException("Expected customer stock on front counter after seller visit.");

        var customerArea = shop.FrontCounter.Contains(customerGoods) ? ShopArea.FrontCounter : ShopArea.Counter;
        using var wand = factory.Create(toolId);
        using var owned = factory.Create(ownedId);
        if (!storage.PlaceInFirstSpace(wand) || !storage.PlaceInFirstSpace(owned))
            throw new InvalidOperationException("Failed to place interaction test items.");

        var wandTarget = new ShopWindowTarget(ShopArea.Storage, wand);
        var ownedTarget = new ShopWindowTarget(ShopArea.Storage, owned);
        var customerTarget = new ShopWindowTarget(customerArea, customerGoods);
        var comp = wand.Get<IEquippable>() as CustomEquippableTool ?? throw new InvalidOperationException("Missing CustomEquippableTool.");

        // 1. Hot-path availability + hover/drag preview without mutating state
        if (!shop.CanSelectTool(wandTarget))
            throw new InvalidOperationException("IEquippable must be selectable as a quick tool.");
        if (!shop.PreviewTool(wandTarget, ToolTarget.ForItem(owned), out var validPreview, ownedTarget) ||
            !validPreview.Allowed || validPreview.Tooltip.IsEmpty || !validPreview.OpensWindow || comp.Uses != 0)
            throw new InvalidOperationException("Equippable item preview failed or mutated state.");

        // 2. Customer stock read-only protection
        if (shop.PreviewTool(wandTarget, ToolTarget.ForItem(customerGoods, readOnly: true), out var roPreview, customerTarget) ||
            roPreview.Allowed || roPreview.Tooltip.IsEmpty || shop.TryUseOn(wandTarget, customerTarget))
            throw new InvalidOperationException("Read-only customer target must be denied while preserving custom preview text.");

        // 3. Empty space and scene control targeting
        bool emptyOpens = false;
        if (!shop.PreviewTool(wandTarget, ToolTarget.Empty, out var emptyPreview) || !emptyPreview.OpensWindow ||
            !shop.TryUseTool(wandTarget, ToolTarget.Empty, out emptyOpens) || !emptyOpens ||
            comp.LastUsedTarget.Kind != ToolTargetKind.Empty)
            throw new InvalidOperationException("Equippable failed empty-space preview or execution.");
        var controlTarget = ToolTarget.ForControl("shop::area/Counter");
        if (!shop.PreviewTool(wandTarget, controlTarget, out var ctrlPreview) || !ctrlPreview.Allowed ||
            !shop.TryUseTool(wandTarget, controlTarget, out _) || comp.LastUsedTarget != controlTarget)
            throw new InvalidOperationException("Equippable failed scene-control preview or execution.");
        if (!shop.TryUseOn(wandTarget, ownedTarget, out bool ownedOpens) || !ownedOpens || comp.Uses != 3)
            throw new InvalidOperationException("Equippable execution on owned item failed.");

        // 4. Version-gated lazy preview cache & Tooltip row composition
        var previewCache = new ShopSession.ToolPreviewCache();
        int beforeCacheCalls = comp.Previews;
        var cachedOwned = shop.ReadToolPreview(previewCache, wandTarget, ToolTarget.ForItem(owned), ownedTarget);
        int rev1 = previewCache.Revision;
        if (!cachedOwned.Allowed || comp.Previews != beforeCacheCalls + 1)
            throw new InvalidOperationException("Initial lazy preview read did not compute once.");
        // Repeated reads with unchanged InformationVersion reuse cache without recomputing PreviewTarget
        _ = shop.ReadToolPreview(previewCache, wandTarget, ToolTarget.ForItem(owned), ownedTarget);
        _ = shop.ReadToolPreview(previewCache, wandTarget, ToolTarget.ForItem(owned), ownedTarget);
        if (comp.Previews != beforeCacheCalls + 1 || previewCache.Revision != rev1)
            throw new InvalidOperationException("ToolPreviewCache recomputed without dirty version change.");
        // External mutation only dirties the version; recompute happens lazily on the next Read
        owned.Components.NotifyInformationChanged();
        if (comp.Previews != beforeCacheCalls + 1)
            throw new InvalidOperationException("NotifyInformationChanged must only mark dirty, not eagerly recompute.");
        _ = shop.ReadToolPreview(previewCache, wandTarget, ToolTarget.ForItem(owned), ownedTarget);
        if (comp.Previews != beforeCacheCalls + 2 || previewCache.Revision != rev1 + 1)
            throw new InvalidOperationException("Lazy read after dirty version did not refresh cache.");

        var rows = new ProbablyOverhaul.Unity.ShopItemInfoRows();
        if (!rows.Read(owned, ItemInfoView.Details, force: true, includeItemText: true, extra: cachedOwned.Tooltip, extraVersion: previewCache.Revision) || rows.Count < 2)
            throw new InvalidOperationException("ShopItemInfoRows failed to append item preview rows.");
        if (rows.Read(owned, ItemInfoView.Details, includeItemText: true, extra: cachedOwned.Tooltip, extraVersion: previewCache.Revision))
            throw new InvalidOperationException("ShopItemInfoRows rebuilt when neither item nor preview version changed.");
        if (!rows.Read(null, ItemInfoView.Details, extra: emptyPreview.Tooltip, extraVersion: previewCache.Revision + 1) || rows.Count != 1)
            throw new InvalidOperationException("ShopItemInfoRows failed to render standalone empty/control preview tooltip.");

        // 5. Raw input + semantic interaction Block/Handled propagation
        log.Clear();
        if (ItemInteractions.DispatchInput(wand, new ItemInputEvent(wand, ItemInputKind.KeyDown, keyName: "PassKey")) != ItemInputResult.Pass ||
            log.Count != 2 || log[0] != "first:PassKey" || log[1] != "second:PassKey")
            throw new InvalidOperationException("Raw input Pass did not invoke all listeners in order.");
        log.Clear();
        if (ItemInteractions.DispatchInput(wand, new ItemInputEvent(wand, ItemInputKind.KeyDown, keyName: "BlockKey")) != ItemInputResult.Block ||
            log.Count != 1)
            throw new InvalidOperationException("Raw input Block failed to stop propagation.");
        log.Clear();
        if (shop.DispatchItemInteraction(wandTarget, new ItemInteractionEvent(wand, ItemInteractionKind.DoubleClick)) != ItemInteractionResult.Pass ||
            shop.DispatchItemInteraction(wandTarget, new ItemInteractionEvent(wand, ItemInteractionKind.LongPress)) != ItemInteractionResult.Handled ||
            shop.DispatchItemInteraction(wandTarget, new ItemInteractionEvent(wand, ItemInteractionKind.RightClick)) != ItemInteractionResult.Handled)
            throw new InvalidOperationException("Semantic interaction dispatch mismatch.");

        // 6. Extensible context-menu slot without adding hardcoded menu interfaces
        var menuActions = new List<ItemContextAction>();
        foreach (var c in wand.Components.Instances)
            if (c is IItemContextActions provider) provider.GetActions(wand, shop.Player, menuActions);
        if (menuActions.Count != 1 || menuActions[0].Available?.Invoke() != true)
            throw new InvalidOperationException("Extensible ItemContextActions entry missing or unavailable.");
        menuActions[0].Execute();
        menuActions.Clear();
        wand.Get<ItemContextActions>().GetActions(wand, shop.Player, menuActions);
        if (!toggled || menuActions[0].Title.ResolveIn(shop.Texts, shop.Text) != "Mode B")
            throw new InvalidOperationException("Extensible ItemContextActions toggle failed to update.");

        Console.WriteLine("Equippable targeting, raw/semantic interaction pipelines, tooltip composition, and extensible context actions checks passed.");
    }
}

partial class Program
{
    private sealed class ContextualMarker : ItemComponent, IItemInfoProvider
    {
        public string Tag { get; }
        public ContextualMarker(string tag) => Tag = tag;
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
            string ownership = context.IsUnpaid ? "unpaid" : context.IsOwnedByViewer ? "owned" : "other";
            string expanded = context.IsExpanded ? "+exp" : "";
            string shopFlag = context.ShopOrNull(out _) ? "+shop" : "";
            output.Add(new ItemInfoEntry($"{Tag}:{ownership}{expanded}{shopFlag}", "Ctx"));
        }
    }

    private sealed class CustomEvidenceMarker : ItemComponent
    {
        public bool SealTampered;
        public bool HologramBad;
    }

    private sealed class TestManufacturer : ItemComponent, ProbablyOverhaul.Trading.IItemManufacturer
    {
        public ResourceId Id { get; }
        public ProbablyOverhaul.I18n.TextRef Name { get; }
        public string DisplayColor { get; }
        public TestManufacturer(ResourceId id, ProbablyOverhaul.I18n.TextRef name, string color) { Id = id; Name = name; DisplayColor = color; }
    }

    static void CheckTooltipContextAppraisalAndAssets(EventBus bus)
    {
        var modSource = "tooltip_appraisal_ext";
        var itemId = new ResourceId(modSource, "item", "inspected_rel");
        var badgeBlockId = new ResourceId(modSource, "tooltip_block", "badge");
        var customAppraisalItemId = new ResourceId(modSource, "item", "plug_appraisal");
        var customSealLayer = new ResourceId(modSource, "inspection_layer", "custom/gold_seal");
        var customHoloLayer = new ResourceId(modSource, "inspection_layer", "custom/hologram");

        var reg = new ContentRegistration(new ItemRegistry(), bus);
        var destId = new ResourceId(modSource, "outside_destination", "ext_depot");
        var destPreview = new ResourceId(modSource, "sprite", "transit/ext_depot_card");
        var destBackdrop = new ResourceId(modSource, "sprite", "stage/ext_depot_scene");
        var buyerId = new ResourceId(modSource, "customer", "quote_buyer");
        OutsideDestinationDefinition registeredDest = null;

        var extMod = new Mod(modSource, plan =>
        {
            plan.OnRegister(BuiltInFlows.Customers, w =>
            {
                var customer = new CustomerDefinition(buyerId, "Quote Buyer", _ => { })
                {
                    Trade = new CustomerTrade(bid: (_, _) => 150, startingBudget: _ => 500)
                };
                w.Register(customer);
            });
            plan.OnRegister(BuiltInFlows.AppraisalProfiles, w =>
            {
                // Generic item using slot-registered AppraisalProfile + ConfigurableItemAppraisal without subclassing
                w.Define(customAppraisalItemId, p =>
                {
                    p.AddBaseLayer(0, new ResourceId("ps", "inspection_layer", "stamp/paper"));
                    p.Add(new ItemAppraisalOption("hologram", new ProbablyOverhaul.Dialogue.DialogueText("UI", "inspection_logo_issues"),
                        checkProblem: item => item.TryGet<CustomEvidenceMarker>(out var m) && m.HologramBad,
                        compose: (item, layers) => layers.Add(15, customHoloLayer, item.TryGet<CustomEvidenceMarker>(out var m) && m.HologramBad ? "scratched" : "clear"),
                        readEvidence: item => item.TryGet<CustomEvidenceMarker>(out var m) && m.HologramBad ? "holo:scratched" : "holo:clear",
                        artwork: customHoloLayer,
                        order: 15,
                        failureState: "counterfeit"));
                });
            });
            plan.OnPostRegister(BuiltInFlows.AppraisalProfiles, w =>
            {
                // Extend vanilla cigarettes with a swapped Option + extra hologram Option
                var cigId = ResourceId.Parse("ps::item/packet_red_cigarette");
                w.Edit(cigId, p =>
                {
                    p.Replace(new ItemAppraisalOption("seal", new ProbablyOverhaul.Dialogue.DialogueText("UI", "inspection_seal_issues"),
                        checkProblem: item => item.TryGet<CustomEvidenceMarker>(out var m) && m.SealTampered,
                        compose: (item, layers) => layers.Add(40, customSealLayer, item.TryGet<CustomEvidenceMarker>(out var m) && m.SealTampered ? "broken-gold" : "intact-gold"),
                        readEvidence: item => item.TryGet<CustomEvidenceMarker>(out var m) && m.SealTampered ? "gold:broken" : "gold:intact",
                        artwork: customSealLayer,
                        order: 40));
                    p.Add(new ItemAppraisalOption("hologram", new ProbablyOverhaul.Dialogue.DialogueText("UI", "inspection_logo_issues"),
                        checkProblem: item => item.TryGet<CustomEvidenceMarker>(out var m) && m.HologramBad,
                        artwork: customHoloLayer,
                        order: 45));
                });
            });
            plan.OnPostRegister(BuiltInFlows.Items, (w, results) =>
            {
                var cigDef = w.Items.Get(ResourceId.Parse("ps::item/packet_red_cigarette"));
                cigDef.Extend(b => b.Add<CustomEvidenceMarker>(new CustomEvidenceMarker()));

                var makerId = new ResourceId(modSource, "manufacturer", "acme");
                var makerName = w.Texts.ForSource(w.Source).Bind(makerId, "name", "Acme Corp");
                var item = new ItemDefinition(itemId, ShapeGrid.SingleCell, b =>
                {
                    b.Add<ProbablyOverhaul.Trading.IItemManufacturer>(new TestManufacturer(makerId, makerName, "#429CBD"));
                    b.Add<IItemInfoProvider>(new ContextualMarker("Probe"));
                }) { DefaultName = "Sample Gadget", DefaultUnitValue = 120 };
                w.Register(item);

                results.Get(BuiltInFlows.AppraisalProfiles).TryGet(customAppraisalItemId, out var plugProfile);
                w.Register(new ItemDefinition(customAppraisalItemId, ShapeGrid.SingleCell, b =>
                {
                    b.Add<CustomEvidenceMarker>(new CustomEvidenceMarker());
                    var appraisal = new ConfigurableItemAppraisal(plugProfile);
                    b.Add<IItemAppraisal>(appraisal);
                    b.Add<IInspectionLayers>(appraisal);
                }) { DefaultName = "Plug Badge", DefaultUnitValue = 90 });
            });
            plan.OnPostRegister(BuiltInFlows.TooltipBlocks, w =>
            {
                // Insert custom block right between Name and Manufacturer via Before/After RID constraints
                var badge = new ProbablyOverhaul.Presentation.TooltipBlockDefinition(badgeBlockId, 999, static (ctx, output) =>
                {
                    if (ctx.IncludeItemText && ctx.Item != null && ctx.Item.Definition.Id.Source == "tooltip_appraisal_ext")
                        output.Add(new ItemInfoEntry("REG-BADGE"));
                });
                badge.After.Add(ProbablyOverhaul.Presentation.TooltipBlocks.Name);
                badge.Before.Add(ProbablyOverhaul.Presentation.TooltipBlocks.Manufacturer);
                w.Register(badge);

                // Replace Name block with inline Name + Manufacturer measurement layout and turn Manufacturer into a no-op
                w.Get(ProbablyOverhaul.Presentation.TooltipBlocks.Name).Write = static (ctx, output) =>
                {
                    if (!ctx.IncludeItemText || ctx.Item == null) return;
                    if (ctx.TryReadTitle(out var t) && ctx.TryReadManufacturer(out _, out _, out var m))
                        ctx.WriteInlineOrStacked(output, t, m);
                    else if (ctx.TryReadTitle(out var onlyTitle))
                        output.Add(new ItemInfoEntry(onlyTitle));
                };
                w.Get(ProbablyOverhaul.Presentation.TooltipBlocks.Manufacturer).Enabled = false;
            });
            plan.OnRegister(BuiltInFlows.OutsideDestinations, w =>
            {
                registeredDest = new OutsideDestinationDefinition(destId, "Ext Depot", _ => { })
                {
                    PreviewSprite = destPreview,
                    StageBackdropSprite = destBackdrop
                };
                w.Register(registeredDest);
            });
        });

        reg.Load(new ContentMod[] { new BaseGameContent(), extMod });

        var setup = new ProbablyOverhaul.NewGame.NewGameSetup(reg.NewGame, reg.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = ProbablyOverhaul.NewGame.GameRun.Create(setup.CreateRequest(), reg);
        var runtime = new ItemRuntimeContext(bus);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.SetShutterOpen(true);

        var visuals = new ProbablyOverhaul.Unity.ShopViewResources(null, 1, null, null, null, null, null, null, null, default, null, null, null, default)
        {
            TooltipBlocks = reg.Results.Get(BuiltInFlows.TooltipBlocks)
        };

        var gadget = reg.ItemFactory.Create(itemId);
        shop.RestoreItem(gadget, ShopArea.Counter);

        // 1. Ordered TooltipBlocks + inline SplitRow when width fits vs stacked when constrained + Before/After ordering
        var rows = new ProbablyOverhaul.Unity.ShopItemInfoRows();
        rows.Read(gadget, ItemInfoView.Details, force: true, includeItemText: true, visuals: visuals, unpaid: false,
            viewer: shop.Player.HeldItems, shop: shop, maxWidth: 600, measureWidth: s => s.Length * 5f,
            modifiers: ItemInfoModifiers.Expand);
        string wideText = rows.FormatText();
        if (!rows[0].Text.Contains("Sample Gadget") || !rows[0].Text.Contains("Acme Corp"))
            throw new InvalidOperationException("Wide inline header did not merge Title + Manufacturer onto row 0: " + rows[0].Text);
        if (rows[1].Text != "REG-BADGE")
            throw new InvalidOperationException("Custom TooltipBlock inserted between Name and Manufacturer was misplaced: " + rows[1].Text);
        if (!wideText.Contains("Probe:owned+exp+shop", StringComparison.Ordinal))
            throw new InvalidOperationException("ItemInfoContext did not deliver Viewer/IsOwnedByViewer/Expand/Shop host: " + wideText);

        // Narrow width falls back cleanly to stacked lines without mutating state
        rows.Read(gadget, ItemInfoView.Details, force: false, includeItemText: true, visuals: visuals, unpaid: false,
            viewer: shop.Player.HeldItems, shop: shop, maxWidth: 20, measureWidth: s => s.Length * 5f,
            modifiers: ItemInfoModifiers.Expand);
        if (!rows[0].Text.Contains("Sample Gadget") || rows[0].Text.Contains("Acme Corp") || !rows[1].Text.Contains("Acme Corp") || rows[2].Text != "REG-BADGE")
            throw new InvalidOperationException("Narrow width fallback ordering mismatch across Name -> Manufacturer -> REG-BADGE.");

        // Flipping only Modifiers marks dirty and updates output; steady state does not rebuild
        if (rows.Read(gadget, ItemInfoView.Details, includeItemText: true, visuals: visuals, unpaid: false,
            viewer: shop.Player.HeldItems, shop: shop, maxWidth: 20, measureWidth: s => s.Length * 5f,
            modifiers: ItemInfoModifiers.Expand))
            throw new InvalidOperationException("ShopItemInfoRows rebuilt when neither item nor modifiers/width changed.");
        if (!rows.Read(gadget, ItemInfoView.Details, includeItemText: true, visuals: visuals, unpaid: false,
            viewer: shop.Player.HeldItems, shop: shop, maxWidth: 20, measureWidth: s => s.Length * 5f,
            modifiers: ItemInfoModifiers.None) || !rows.FormatText().Contains("Probe:owned+shop", StringComparison.Ordinal))
            throw new InvalidOperationException("Modifier flag change did not rebind contextual tooltip.");

        // 2. Option-owned layer compose & problem check on vanilla cigarette + generic ConfigurableItemAppraisal
        var cig = reg.ItemFactory.Create(ResourceId.Parse("ps::item/packet_red_cigarette"));
        cig.Get<CustomEvidenceMarker>().SealTampered = true;
        var cigAppraisal = cig.Get<IItemAppraisal>();
        ItemAppraisalOption cigSeal = null, cigHolo = null;
        foreach (var opt in cigAppraisal.InspectionItems)
        {
            if (opt.Id == "seal") cigSeal = opt;
            else if (opt.Id == "hologram") cigHolo = opt;
        }
        if (cigSeal == null || cigHolo == null || !cigAppraisal.HasProblem(cigSeal) || cigAppraisal.ActualState != "counterfeit")
            throw new InvalidOperationException("Swapped/added appraisal options did not drive vanilla cigarette problem evaluation.");
        var sealLayers = cigSeal.CollectLayers(cig);
        if (sealLayers.Count != 1 || !sealLayers[0].Artwork.Equals(customSealLayer) || cigSeal.Describe(cig) != "gold:broken")
            throw new InvalidOperationException("Replaced ItemAppraisalOption did not own overlay RID and evidence reading.");

        var plug = reg.ItemFactory.Create(customAppraisalItemId);
        plug.Get<CustomEvidenceMarker>().HologramBad = true;
        var plugLayers = ItemInspection.Compose(plug);
        if (plugLayers.Count != 2 || !plugLayers[1].Artwork.Equals(customHoloLayer) ||
            plug.Get<IItemAppraisal>().ActualState != "counterfeit")
            throw new InvalidOperationException("Generic ConfigurableItemAppraisal failed to compose and evaluate option layers.");
        cig.Destroy();
        plug.Destroy();

        // 3. Read-only TradeValue & ShopSession.TryExplainCounterPrice & AppraisalClient preview
        var priceLines = new List<ProbablyOverhaul.Trading.TradePriceLine>();
        var (estVal, estBasis) = ProbablyOverhaul.Trading.TradeValue.Estimate(gadget);
        ProbablyOverhaul.Trading.TradeValue.ExplainIntrinsic(gadget, priceLines.Add);
        if (estVal <= 0 || estBasis <= 0)
            throw new InvalidOperationException("Public TradeValue.Estimate failed.");

        shop.QueueCustomer(new ShopVisit(buyerId), next: true);
        if (!shop.TryCallNextCustomer())
            throw new InvalidOperationException("Failed to call trade customer for quote check.");
        shop.TryExplainCounterPrice(gadget, out var dir, out var quotedPrice, priceLines.Add);
        if (dir != TradeDirection.PlayerSells || !quotedPrice.HasValue || priceLines.Count == 0)
            throw new InvalidOperationException("Public ShopSession.TryExplainCounterPrice failed to emit read-only quote lines.");

        shop.TryDismissCustomer();
        shop.QueueCustomer(new ShopVisit(ResourceId.Parse("ps::customer/scavAppraisal")), next: true);
        if (!shop.TryCallNextCustomer())
            throw new InvalidOperationException("Failed to call appraisal visitor.");
        for (int i = 0; i < 8 && shop.Conversation.IsActive; i++) shop.Conversation.Advance();
        IGameItem commission = null;
        foreach (var item in shop.CustomerStock) { commission = item; break; }
        if (commission == null || !commission.TryGet<IAppraisalValue>(out var appraisalVal))
            throw new InvalidOperationException("Appraisal visitor did not supply an inspectable commission item.");
        if (!shop.Get<ShopAppraisal>().TryPreviewEstimate(commission, appraisalVal.TrueValue, out var preview) ||
            !preview.Accepted || preview.Grade != 0 || preview.TotalPayout <= 0)
            throw new InvalidOperationException("ShopAppraisal.TryPreviewEstimate did not match valid appraisal evaluation.");
        if (shop.CurrentVisit.Data["appraisal.impatience"] != null)
            throw new InvalidOperationException("TryPreviewEstimate mutated customer impatience state.");

        // 4. Destination & ShopArtwork canonical RID checks
        if (!Equals(registeredDest.PreviewSprite, destPreview) || !Equals(registeredDest.StageBackdropSprite, destBackdrop) ||
            !ShopArtwork.WantedBulletinPaper.Equals(ResourceId.Parse("ps::sprite/wanted_bulletin/paper")) ||
            !ShopArtwork.DocumentPage(ResourceId.Parse("ps::document/aug_id_guide"), 0, "zh")
                .Equals(ResourceId.Parse("ps::sprite/document/aug_id_guide/page_0/zh")))
            throw new InvalidOperationException("Destination or ShopArtwork canonical RID helper mismatch.");

        // 5. TooltipSections RID validation on TooltipBlockDefinition
        var sectionedBlock = new ProbablyOverhaul.Presentation.TooltipBlockDefinition(new ResourceId("testmod", "tooltip_block", "sec"), 500, static (_, _) => { })
        {
            Section = ProbablyOverhaul.Presentation.TooltipSections.Progress
        };
        if (!Equals(sectionedBlock.Section, ResourceId.Parse("ps::tooltip_section/progress")) ||
            !ProbablyOverhaul.Presentation.TooltipSections.Custom("testmod", "culture").Equals(ResourceId.Parse("testmod::tooltip_section/culture")))
            throw new InvalidOperationException("TooltipSections canonical RID mismatch.");
        bool rejectedWrongKind = false;
        try { sectionedBlock.Section = new ResourceId("testmod", "item", "not_a_section"); }
        catch (ArgumentException) { rejectedWrongKind = true; }
        if (!rejectedWrongKind)
            throw new InvalidOperationException("TooltipBlockDefinition.Section must reject non-tooltip_section RIDs.");

        Console.WriteLine("Tooltip block ordering/inline layout, viewer/ownership context, read-only quotes, slot appraisal options, and artwork RID checks passed.");
    }

    private sealed class CustomSectionedBench : ProcessingWorkstation
    {
        public CustomSectionedBench(WorkstationDefinition def, IItemFactory factory,
            ProbablyOverhaul.I18n.TextRef ready, ProbablyOverhaul.I18n.TextRef work)
            : base(def, factory, 38, (item, slot) => slot == 0 ? item.TryGet<IItemPower>(out _) :
                slot == 36 ? !item.TryGet<IItemPower>(out _) : Modules.ContainsIndex(slot) && item.TryGet<IMachineModule>(out _),
                ready, work, observeContents: true, Modules)
        {
            PreferredOutput = FarmPanel.Socket(37);
        }

        public override int PowerDraw => 2;
        public override bool ProcessOnce(ItemProcessTrigger trigger)
        {
            if (trigger != ItemProcessTrigger.Overnight || At(36) == null || !Draw(PowerDraw)) return false;
            Progress++;
            Required = 1;
            return true;
        }
    }

    private static void CheckWaterTreatmentBottlesRefrigerationAndWorkstations(EventBus bus)
    {
        var registry = new ItemRegistry();
        var reg = new ContentRegistration(registry, bus);
        var quartzId = new ResourceId("testmod", "chemical", "quartz");
        var quartzRuleId = new ResourceId("testmod", "water_treatment", "quartz");
        var customBottleId = new ResourceId("testmod", "item", "quartz_flask");
        var customPitcherId = new ResourceId("testmod", "item", "custom_pitcher");
        var customCartridgeId = new ResourceId("testmod", "item", "custom_cartridge");
        var alienSodaId = new ResourceId("testmod", "item", "alien_soda");
        var benchId = new ResourceId("testmod", "item", "sectioned_bench");
        var deniedWidgetId = new ResourceId("testmod", "item", "denied_widget");
        var acceptedWidgetId = new ResourceId("testmod", "item", "accepted_widget");
        var testBatteryId = new ResourceId("testmod", "item", "test_battery");

        int cartridgeHookCalls = 0, filterPrepareHooks = 0, afterPourHooks = 0, purifierCycleHooks = 0, workstationInputHooks = 0;

        var mod = new Mod("testmod", plan =>
        {
            plan.OnRegister(BuiltInFlows.Chemicals, w => w.RegisterChemical(quartzId));
            plan.OnRegister(BuiltInFlows.WaterTreatments, w =>
            {
                var rule = new WaterTreatmentRule(quartzRuleId, quartzId, particleSize: 80,
                    purifierFloorBasisPoints: 10, removeLast: true, cartridgeStep: 1000, cartridgeCost: 1);
                w.Register(rule);
                w.Edit(rule.CartridgeStepHandler).RegAfter((ref FunctionCall<WaterCartridgeStepContext, WaterCartridgeStepResult> call) =>
                    cartridgeHookCalls++);
            });
            plan.OnRegister(BuiltInFlows.RefrigeratedGoods, w =>
            {
                w.Register(new RefrigeratedProductRule(
                    new ResourceId("testmod", "refrigerated_product", "alien_soda"),
                    targetItemId: alienSodaId,
                    chillCondition: ColdCondition.Chilled,
                    freezeCondition: ColdCondition.IceCold,
                    priceBonus: state => state == ColdCondition.IceCold ? 40 : state == ColdCondition.Chilled ? 15 : 0));
            });
            plan.OnRegister(BuiltInFlows.Items, w =>
            {
                var cartridge = WaterFilterContent.Cartridge(w, customCartridgeId, height: 2, durability: 200,
                    rechargeable: false, minimumParticleSize: 60, priceByWear: true);
                cartridge.DefaultName = "Custom Cartridge";
                cartridge.DefaultUnitValue = 40;
                w.Register(cartridge);
                w.Edit(cartridge.PrepareHandler).RegAfter((ref FunctionCall<WaterFilterPrepareContext, Action> call) =>
                    filterPrepareHooks++);

                var flask = LiquidContainerContent.DefineBottle(w,
                    new WaterBottleOptions(customBottleId, ShapeGrid.Rectangle(1, 3), 1000, "Items/water_container3", "normal")
                    {
                        Name = "Quartz Flask",
                        UnitValue = 10,
                        UseLiquidLayers = false,
                        PlasticHandlingSound = true
                    });
                w.Register(flask);

                var pitcher = LiquidContainerContent.DefineBottle(w,
                    new WaterBottleOptions(customPitcherId, ShapeGrid.Rectangle(2, 3), 2000, "Items/water_container4", "pitcher")
                    {
                        Name = "Custom Pitcher",
                        UnitValue = 30,
                        UseLiquidLayers = false,
                        FilterSocket = true
                    });
                w.Register(pitcher);
                w.Edit(pitcher.AfterPourHandler).RegAfter((ref FunctionCall<LiquidPourCommitContext, ValueTuple> call) =>
                    afterPourHooks++);

                var soda = new ItemDefinition(alienSodaId, ShapeGrid.SingleCell, b =>
                    b.Add<IItemUnitValue>(new SimpleUnitValue(100)));
                soda.DefaultName = "Alien Soda";
                soda.DefaultUnitValue = 100;
                w.Register(soda);

                w.Register(new ItemDefinition(deniedWidgetId, ShapeGrid.SingleCell));
                w.Register(new ItemDefinition(acceptedWidgetId, ShapeGrid.SingleCell));
                w.Register(new ItemDefinition(testBatteryId, ShapeGrid.SingleCell, b => b.Add<IItemPower>(new StoredItemPower(100, 100))));

                var texts = w.Texts.ForSource("testmod");
                var ready = texts.Bind(benchId, "ready", "Ready");
                var work = texts.Bind(benchId, "work", "Progress {0}/{1}");
                var bench = new WorkstationDefinition(benchId, ShapeGrid.Rectangle(2, 2), (b, def) =>
                {
                    var machine = new CustomSectionedBench(def, b.Factory, ready, work);
                    machine.Bind(b,
                        new FarmPanel.Section(FarmPanel.Socket(0), backdrop: FarmPanel.Battery, icon: FarmPanel.Power),
                        new FarmPanel.Section(ProcessingWorkstation.Modules, "Modules"),
                        new FarmPanel.Section(FarmPanel.Socket(36), "Input"),
                        new FarmPanel.Section(FarmPanel.Socket(37), "Output"));
                });
                ProcessingWorkstation.Register(w, bench, "Sectioned Bench", 200, "Items/items_tool2", "purifier");
                w.Edit(bench.AcceptsInputHandler).RegBefore((ref FunctionCall<WorkstationInputCheck, bool> call) =>
                {
                    workstationInputHooks++;
                    if (call.Arguments.Item.Definition.Id.Equals(deniedWidgetId))
                        call.Return(false);
                });
            });
            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                var purifierDef = (PurifierDefinition)w.Items.Get(PurifierRules.PurifierId);
                w.Edit(purifierDef.ProcessCycleHandler).RegAfter((ref FunctionCall<PurifierCycleContext, ProcessCheck> call) =>
                    purifierCycleHooks++);
            });
        });

        reg.Load(new ContentMod[] { new BaseGameContent(), mod });

        // 1. Particle size query & Treatment catalog parity
        var treatments = reg.Results.Get(BuiltInFlows.WaterTreatments);
        if (treatments.GetParticleSize(quartzId) != 80 || treatments.GetParticleSize(ResourceId.Parse("ps::chemical/microbe")) != 50)
            throw new InvalidOperationException("WaterTreatmentCatalog did not publish particle sizes.");

        // 2. WaterBottleOptions + WaterFilterDefinition + Prepare/Pour hooks
        var chemCatalog = reg.Chemicals;
        var waterChem = chemCatalog.Get(ResourceId.Parse("ps::chemical/water"));
        var quartzChem = chemCatalog.Get(quartzId);
        var physChem = chemCatalog.Get(ResourceId.Parse("ps::chemical/physical_contaminant"));
        var microChem = chemCatalog.Get(ResourceId.Parse("ps::chemical/microplastic"));

        using var flaskItem = reg.ItemFactory.Create(customBottleId);
        using var pitcherItem = reg.ItemFactory.Create(customPitcherId);
        using var filterItem = reg.ItemFactory.Create(customCartridgeId);
        if (!filterItem.TryGet<IWaterFilterRules>(out var filterRules) ||
            filterRules.MinimumParticleSize != 60 ||
            filterRules.Rules is WaterFilterRule[] ||
            !filterRules.Rules.Any(r => r.Matter == quartzChem) ||
            !filterRules.Rules.Any(r => r.Matter == physChem) ||
            filterRules.Rules.Any(r => r.Matter == microChem))
            throw new InvalidOperationException("IWaterFilterRules did not expose expected read-only pore size and cartridge rules.");
        var callerRules = new[] { new WaterFilterRule(physChem, 1500, 2, 0.0016) };
        var isolatedFilter = new WaterFilterContent.WaterFilter(callerRules, 100);
        callerRules[0] = new WaterFilterRule(microChem, 1000, 1, 0);
        if (isolatedFilter.MinimumParticleSize != null || isolatedFilter.Rules.Count != 1 || isolatedFilter.Rules[0].Matter != physChem)
            throw new InvalidOperationException("WaterFilter must defensively copy caller-supplied rule arrays.");

        if (!pitcherItem.Get<IItemSocket>().TryInstall(filterItem))
            throw new InvalidOperationException("Custom pitcher rejected custom WaterFilterDefinition cartridge.");

        var dirty = new GameLiquid(chemCatalog, 20, new[]
        {
            new ChemicalAmount(waterChem, 900_000),
            new ChemicalAmount(physChem, 10_000),
            new ChemicalAmount(quartzChem, 10_000),
            new ChemicalAmount(microChem, 10_000)
        });
        flaskItem.Get<ILiquidContainer>().SetContents(dirty);
        int poured = LiquidTransfer.Pour(flaskItem, pitcherItem);
        var filtered = pitcherItem.Get<ILiquidContainer>().Contents;
        if (poured <= 0 || filtered.GetAmount(quartzChem) != 0 || filtered.GetAmount(physChem) != 16 ||
            filtered.GetAmount(microChem) != 10_000 || cartridgeHookCalls == 0 || filterPrepareHooks == 0 || afterPourHooks == 0)
            throw new InvalidOperationException("Custom bottle/cartridge pour and Treatment rule filtering failed.");

        // 3. Vanilla purifier picks up modded WaterTreatmentRule and ProcessCycleHandler fires
        using var purifierItem = reg.ItemFactory.Create(PurifierRules.PurifierId);
        using var batteryItem = reg.ItemFactory.Create(testBatteryId);
        var quartzDirty = new GameLiquid(chemCatalog, 20, new[]
        {
            new ChemicalAmount(waterChem, 900_000),
            new ChemicalAmount(quartzChem, 50_000)
        });
        flaskItem.Get<ILiquidContainer>().SetContents(quartzDirty);
        var purifierSlots = purifierItem.Get<IItemMachine>();
        if (!purifierSlots.TryPutItem(batteryItem, PurifierDefinition.BatteryIndex) ||
            !purifierSlots.TryPutItem(flaskItem, PurifierDefinition.ContainerIndex) ||
            purifierItem.Get<IPurifierMachine>().RunNightlyCycle() <= 0 || purifierCycleHooks == 0 ||
            flaskItem.Get<ILiquidContainer>().Contents.GetAmount(quartzChem) >= 50_000)
            throw new InvalidOperationException("Vanilla purifier did not treat modded chemical or fire ProcessCycleHandler.");

        // 4. Open RefrigeratedGoods attaches to non-vanilla item and Fridge applies custom PriceBonusHandler
        using var fridgeItem = reg.ItemFactory.Create(ResourceId.Parse("ps::item/fridge"));
        using var fridgeBattery = reg.ItemFactory.Create(testBatteryId);
        using var sodaItem = reg.ItemFactory.Create(alienSodaId);
        if (!sodaItem.TryGet<IRefrigeratedProduct>(out var refrigerable))
            throw new InvalidOperationException("Open RefrigeratedGoods failed to attach to modded item.");
        var fridgeSlots = fridgeItem.Get<IItemMachine>();
        int freezeStart = fridgeItem.Get<IRefrigerator>().Zone(RefrigeratorZone.Freeze).Start;
        if (!fridgeSlots.TryPutItem(fridgeBattery, 0) || !fridgeSlots.TryPutItem(sodaItem, freezeStart) ||
            !fridgeItem.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) ||
            refrigerable.Condition != ColdCondition.IceCold || sodaItem.UnitValue != 140)
            throw new InvalidOperationException("Fridge cooling or custom PriceBonusHandler on modded item failed.");

        // 5. Public ProcessingWorkstation + WorkstationDefinition + FarmPanel + AcceptsInputHandler
        using var benchItem = reg.ItemFactory.Create(benchId);
        using var benchBattery = reg.ItemFactory.Create(testBatteryId);
        using var deniedItem = reg.ItemFactory.Create(deniedWidgetId);
        using var acceptedItem = reg.ItemFactory.Create(acceptedWidgetId);
        var benchAccess = benchItem.Get<IWorkstationAccess>();
        if (benchItem.Get<IItemInventoryPanel>().SectionCount != 4 ||
            !benchAccess.TryPutItem(benchBattery, 0) ||
            benchAccess.CanPutItem(deniedItem, 36) ||
            !benchAccess.TryPutItem(acceptedItem, 36) ||
            !benchItem.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) ||
            benchItem.Get<IMachineWorkProgress>().Progress != 1 || workstationInputHooks == 0)
            throw new InvalidOperationException("Public ProcessingWorkstation/WorkstationDefinition/AcceptsInputHandler check failed.");

        Console.WriteLine("Open WaterTreatments, custom WaterBottle/Filter hooks, RefrigeratedGoods flow, and public ProcessingWorkstation checks passed.");
    }

    private static void CheckAquacultureAndAgricultureHooks(EventBus bus)
    {
        var registry = new ItemRegistry();
        var reg = new ContentRegistration(registry, bus);
        var speciesId = new ResourceId("testmod", "item", "sea_cucumber");
        var ammoniaChemId = new ResourceId("testmod", "chemical", "ammonia");
        var ammoniaRuleId = new ResourceId("testmod", "ras_remediation", "ammonia");
        var batteryId = new ResourceId("testmod", "item", "ras_battery");

        int tankTreatCalls = 0, feedHooks = 0, growHooks = 0, rasProcessHooks = 0, rasTreatHooks = 0, hydroWaterHooks = 0;

        var mod = new Mod("testmod", plan =>
        {
            plan.OnRegister(BuiltInFlows.Chemicals, w => w.RegisterChemical(ammoniaChemId));
            plan.OnRegister(AgricultureFlows.RasRemediations, w =>
                w.Register(new RasRemediationRule(ammoniaRuleId, ammoniaChemId, floorBasisPoints: 10, priority: 20)));
            plan.OnRegister(AgricultureFlows.FishSpecies, w =>
            {
                var species = new FishSpeciesDefinition(speciesId, null, null,
                    new[] { 0, 0, 0, 4, 8, 15 },
                    new[] { 0, 0, 80, 200, 400, 700 },
                    new[] { 0, 0, 100, 200, 300, 400 })
                {
                    OldAge = 30,
                    GroupCount = 0,
                    MaxHunger = 600,
                    Waste = 0f,
                    Remediation = 2f,
                    IgnoresWaste = true,
                    UsesStandardRemediation = false,
                    AllowsFeedDispenser = false,
                    AllowsPelletFeed = false,
                    AllowsIndustrialFeed = false,
                    AllowsTankForage = true,
                    Diet = FishDiet.Herbivore,
                    FishShapes = new[] { null, null, ShapeGrid.SingleCell, ShapeGrid.SingleCell, ShapeGrid.Rectangle(2, 1), ShapeGrid.Rectangle(2, 1) }
                };
                w.Register(species);
                w.Edit(species.FeedHandler).RegAfter((ref FunctionCall<FishFeedContext, ValueTuple> call) => feedHooks++);
                w.Edit(species.GrowHandler).RegAfter((ref FunctionCall<FishGrowContext, ValueTuple> call) => growHooks++);
                w.Edit(species.TankTreatHandler).RegAfter((ref FunctionCall<FishTankTreatmentContext, ValueTuple> call) =>
                {
                    tankTreatCalls++;
                    var ctx = call.Arguments;
                    if (!ctx.Powered || !ctx.Sample.Catalog.TryGet(RasWaterCycle.WasteId, out var wasteChem) ||
                        !ctx.Sample.Catalog.TryGet(RasWaterCycle.WaterId, out var waterChem))
                        return;
                    ctx.Convert(wasteChem, waterChem, 3_000);
                });
            });
            plan.OnRegister(BuiltInFlows.Items, (w, results) =>
            {
                var fishCategory = w.Categories.Get(new ResourceId(ResourceId.VanillaSource, "category", "fish"));
                var species = results.Get(AgricultureFlows.FishSpecies)[speciesId];
                var def = FishItems.Define(species, FishForm.Fish, fishCategory);
                def.DefaultName = "Sea Cucumber";
                def.DefaultUnitValue = 60;
                w.Register(def);
                var batDef = new ItemDefinition(batteryId, ShapeGrid.SingleCell, b => b.Add<IItemPower>(new StoredItemPower(100, 100)));
                batDef.AddCategory(w.Categories.Get(new ResourceId(ResourceId.VanillaSource, "category", "power_source")));
                w.Register(batDef);
            });
            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                var ras = (RasDefinition)w.Items.Get(RasRules.RasId);
                w.Edit(ras.ProcessTankHandler).RegAfter((ref FunctionCall<RasProcessContext, ProcessCheck> call) => rasProcessHooks++);
                w.Edit(ras.TreatWaterHandler).RegAfter((ref FunctionCall<RasTreatmentContext, float> call) => rasTreatHooks++);
                var hydro = (HydroponicDefinition)w.Items.Get(HydroponicRules.HydroponicId);
                w.Edit(hydro.PrepareWaterCycleHandler).RegAfter((ref FunctionCall<HydroponicWaterCycleContext, int> call) => hydroWaterHooks++);
            });
        });

        reg.Load(new ContentMod[] { new BaseGameContent(), mod });

        using var rasItem = reg.ItemFactory.Create(RasRules.RasId);
        using var battery = reg.ItemFactory.Create(batteryId);
        using var tank = reg.ItemFactory.Create(ResourceId.Parse("ps::item/ras_water_tank"));
        using var dispenserItem = reg.ItemFactory.Create(ResourceId.Parse("ps::item/livestock_feed_dispenser"));
        using var loadedFeed = reg.ItemFactory.Create(ResourceId.Parse("ps::item/industrial_fish_feed"));
        using var pellet = reg.ItemFactory.Create(ResourceId.Parse("ps::item/gutterflow_pellet"));
        using var cucumber = reg.ItemFactory.Create(speciesId);

        var waterChem = reg.Chemicals.Get(RasWaterCycle.WaterId);
        var wasteChem = reg.Chemicals.Get(RasWaterCycle.WasteId);
        var sample = new GameLiquid(reg.Chemicals, 20, new[]
        {
            new ChemicalAmount(waterChem, 980_000),
            new ChemicalAmount(wasteChem, 20_000)
        });
        tank.Get<ILiquidContainer>().SetContents(sample);
        if (!dispenserItem.Get<LivestockFeedDispenser>().TryLoad(loadedFeed))
            throw new InvalidOperationException("Failed to load test dispenser with industrial feed.");
        int storedBefore = dispenserItem.Get<IFeedDispenser>().StoredCalories;

        var rasAccess = rasItem.Get<IRasMachine>();
        int dispenserSlot = rasAccess.SlotsDefinition.DispenserIndex;
        int tankStart = rasAccess.SlotsDefinition.Tank.Start;
        var cucumberStock = cucumber.Get<FishStock>();
        cucumberStock.State.Hunger = 100f;

        if (!rasAccess.TryPutItem(battery, 0) ||
            !rasAccess.TryPutItem(tank, 1) ||
            !rasAccess.TryPutItem(dispenserItem, dispenserSlot) ||
            !rasAccess.TryPutItem(pellet, tankStart) ||
            !rasAccess.TryPutItem(cucumber, tankStart + 2))
            throw new InvalidOperationException("Failed to stock RAS tank for aquaculture hook check.");

        var check = rasItem.Get<ICheckedItemProcessor>().TryProcess(ItemProcessTrigger.Overnight);
        if (!check.CanRun || rasProcessHooks == 0 || rasTreatHooks == 0 || tankTreatCalls == 0 || feedHooks == 0 || growHooks == 0)
            throw new InvalidOperationException("RAS or FishSpeciesDefinition lifecycle hooks did not fire.");
        if (dispenserItem.Get<IFeedDispenser>().StoredCalories != storedBefore ||
            pellet.Lifecycle != ItemLifecycle.Alive || cucumberStock.State.Hunger >= 100f)
            throw new InvalidOperationException("Anti-feed rules failed to block dispenser/pellet consumption for sea cucumber.");
        if (tank.Get<ILiquidContainer>().Contents.GetAmount(wasteChem) != 17_000)
            throw new InvalidOperationException("Per-species TankTreatHandler did not remediate organic waste cleanly.");

        // Check HydroponicDefinition.PrepareWaterCycleHandler & RasRemediationRule flow presence
        if (!((RasDefinition)rasItem.Definition).RemediationRules.Any(r => r.Id.Equals(ammoniaRuleId)))
            throw new InvalidOperationException("Modded RasRemediationRule missing from published RasDefinition.");
        using var hydroItem = reg.ItemFactory.Create(HydroponicRules.HydroponicId);
        using var hydroBattery = reg.ItemFactory.Create(batteryId);
        using var hydroWater = reg.ItemFactory.Create(ResourceId.Parse("ps::item/bottled_water"));
        using var hydroSeed = reg.ItemFactory.Create(ResourceId.Parse("ps::item/bloomberry_seed"));
        hydroWater.Get<ILiquidContainer>().SetContents(new GameLiquid(reg.Chemicals, 20, new[] { new ChemicalAmount(waterChem, 750_000) }));
        var hydroAccess = hydroItem.Get<IItemMachine>();
        if (!hydroAccess.TryPutItem(hydroBattery, HydroponicDefinition.BatterySlot) ||
            !hydroAccess.TryPutItem(hydroWater, HydroponicDefinition.WaterSlot) ||
            !hydroAccess.TryPutItem(hydroSeed, HydroponicDefinition.SeedSlot) ||
            hydroItem.Get<IHydroponicMachine>().AdvanceNight() == HydroponicNightResult.NoSeed ||
            hydroWaterHooks == 0)
            throw new InvalidOperationException("HydroponicDefinition.PrepareWaterCycleHandler hook did not fire.");

        _ = HydroponicWater.Damage(50);
        _ = AnimalGenome.Mutate(10f, 10f);
        Console.WriteLine("Aquaculture species treatment/anti-feed hooks, open RasRemediations, and hydroponic/husbandry extensibility checks passed.");
    }

    private static void CheckManufacturingAndMachineHooks(EventBus bus)
    {
        var registry = new ItemRegistry();
        var reg = new ContentRegistration(registry, bus);

        var customMachineId = new ResourceId("testmod", "item", "custom_machine");
        var customManualId = new ResourceId("testmod", "machine_manual", "custom_machine");
        var customWidgetId = new ResourceId("testmod", "item", "custom_widget");
        var vipProgramId = new ResourceId("testmod", "keycard_program", "vip");
        var printProgId = new ResourceId("testmod", "print_program", "widget_batch");
        var batteryId = new ResourceId("testmod", "item", "bench_battery");

        int manualInstallHooks = 0, keycardProducedHooks = 0, desequencerSpeedHooks = 0;
        int printBatchHooks = 0, printerQualityHooks = 0, bottleCreateHooks = 0, bottlePrintHooks = 0;
        int furnaceOutcomeHooks = 0, lastPrintedQuality = -1;

        var mod = new Mod("testmod", plan =>
        {
            plan.OnRegister(BuiltInFlows.MachineManuals, w =>
            {
                var texts = w.Texts.ForSource(w.Source);
                texts.Register("en", new Dictionary<string, string>
                {
                    ["machine_manual/custom_machine:title"] = "Custom Machine Manual",
                    ["machine_manual/custom_machine:flavor"] = "Custom operating note."
                });
                var manual = new MachineManualDefinition(
                    customManualId, customMachineId,
                    texts.Bind(customManualId, "title"),
                    texts.Bind(customManualId, "flavor"));
                w.Register(manual);
                w.Edit(manual.InstallNoteHandler).RegAfter((ref FunctionCall<IGameItem, ValueTuple> call) =>
                {
                    manualInstallHooks++;
                    call.Arguments.CustomDescription = "Hooked note";
                });
            });

            plan.OnRegister(BuiltInFlows.KeycardPrograms, w =>
            {
                var vip = new KeycardProgramDefinition(vipProgramId, "vip", null, "sec_keycard", 50, 120, 20, 0, 0);
                w.Register(vip);
                w.Edit(vip.OnProducedHandler).RegAfter((ref FunctionCall<KeycardProducedContext, ValueTuple> call) =>
                {
                    keycardProducedHooks++;
                    call.Arguments.ProducedCard.CustomName = "VIP Cleared";
                });
            });

            plan.OnRegister(BuiltInFlows.PrintPrograms, w =>
            {
                var widgetProg = new PrintProgramDefinition(
                    printProgId, customWidgetId,
                    new ResourceId("testmod", "item", "widget_chip"),
                    "Widget Chip", 1, 100, 10, "printer_chip2", PrintKind.Standard, false,
                    new PrintMaterialSpec(StockItem.Item("scrap_metal"), 1));
                w.Register(widgetProg);
                w.Edit(widgetProg.MakeBatchHandler).RegAfter((ref FunctionCall<PrintProgramBatchContext, PrintBatch> call) =>
                {
                    printBatchHooks++;
                    var b = call.Result;
                    call.Result = new PrintBatch(b.Product, b.Count, b.Quality + 15);
                });
            });

            plan.OnPostRegister(BuiltInFlows.BottlePrinterRecipes, w =>
            {
                var small = w.Get(ResourceId.Parse("ps::bottle_recipe/small"));
                w.Edit(small.CreateBottleHandler).RegAfter((ref FunctionCall<BottlePrintRecipeContext, IGameItem> call) =>
                    bottleCreateHooks++);
            });

            plan.OnRegister(BuiltInFlows.Items, w =>
            {
                var widgetDef = new ItemDefinition(customWidgetId, ShapeGrid.SingleCell, b =>
                {
                    b.Add<IPrintedProduct>(new CapturePrintedQuality(q => lastPrintedQuality = q));
                }) { DefaultName = "Custom Widget" };
                w.Register(widgetDef);

                var batDef = new ItemDefinition(batteryId, ShapeGrid.SingleCell, b => b.Add<IItemPower>(new StoredItemPower(200, 200)));
                batDef.AddCategory(w.Categories.Get(new ResourceId(ResourceId.VanillaSource, "category", "power_source")));
                w.Register(batDef);

                var machineDef = new WorkstationDefinition(customMachineId, ShapeGrid.SingleCell, (b, d) =>
                {
                    var ws = new Workstation(d, b.Factory, 1, (item, _) => item.Definition.Id.Equals(StockItem.Item("postit")));
                    b.Add<IItemMachine>(ws);
                    b.Add<IWorkstationAccess>(ws);
                    b.Add<IItemContents>(ws);
                });
                w.Register(machineDef);
            });

            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                var desequencer = (DesequencerDefinition)w.Items.Get(StockItem.Item("desequencer"));
                w.Edit(desequencer.SpeedHandler).RegAfter((ref FunctionCall<ModuleStats, int> call) =>
                {
                    desequencerSpeedHooks++;
                    call.Result += 10;
                });

                var printer = (PrinterDefinition)w.Items.Get(StockItem.Item("printer"));
                w.Edit(printer.CompletedQualityHandler).RegAfter((ref FunctionCall<PrinterQualityContext, int> call) =>
                {
                    printerQualityHooks++;
                    call.Result += 5;
                });

                var bottlePrinter = (BottlePrinterDefinition)w.Items.Get(StockItem.Item("bottle_printer"));
                w.Edit(bottlePrinter.PrintHandler).RegAfter((ref FunctionCall<BottlePrinterPrintCheck, bool> call) =>
                    bottlePrintHooks++);

                var furnace = (FurnaceDefinition)w.Items.Get(StockItem.Item("furnace"));
                w.Edit(furnace.SmeltOutcomeHandler).RegAfter((ref FunctionCall<FurnaceSmeltContext, FurnaceSmeltOutcome> call) =>
                {
                    furnaceOutcomeHooks++;
                    var o = call.Result;
                    if (o.CanRun && o.IsSmelt)
                        call.Result = new FurnaceSmeltOutcome(o.CanRun, o.IsSmelt, o.ProductId, o.Count, (int)MetalPurity.Perfect, o.ConsumeFlux, o.ConsumedInputCount);
                });

                var toolbox = (ToolboxDefinition)w.Items.Get(StockItem.Item("toolbox"));
                toolbox.AcceptedItems.Add(customWidgetId);
            });
        });

        reg.Load(new ContentMod[] { new BaseGameContent(), mod });

        // 1. MachineManuals + MachineInstructions.Install
        using var customMachine = reg.ItemFactory.Create(customMachineId);
        MachineInstructions.Install(reg.ItemFactory, customMachine);
        var installedNote = customMachine.Get<IWorkstationAccess>().GetSlot(0).Item;
        if (manualInstallHooks != 1 || installedNote == null || installedNote.DisplayName != "Custom Machine Manual" ||
            installedNote.CustomDescription != "Hooked note")
            throw new InvalidOperationException("Open MachineManuals flow or InstallNoteHandler failed.");

        // 2. KeycardPrograms + DesequencerDefinition hooks
        using var desequencerItem = reg.ItemFactory.Create(StockItem.Item("desequencer"));
        using var deseqBattery = reg.ItemFactory.Create(batteryId);
        using var vipChip = reg.ItemFactory.Create(new ResourceId("testmod", "item", "crypto_module_vip"));
        using var blankCard = reg.ItemFactory.Create(StockItem.Item("blank_keycard"));
        var deseqAccess = desequencerItem.Get<IWorkstationAccess>();
        if (!deseqAccess.TryPutItem(deseqBattery, 0) ||
            !deseqAccess.TryPutItem(vipChip, Desequencer.Chip) ||
            !deseqAccess.TryPutItem(blankCard, Desequencer.Input) ||
            !desequencerItem.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight))
            throw new InvalidOperationException("Desequencer failed to run modded VIP keycard program.");
        var producedCard = deseqAccess.GetSlot(Desequencer.Output).Item;
        if (keycardProducedHooks != 1 || desequencerSpeedHooks == 0 || producedCard == null || producedCard.CustomName != "VIP Cleared")
            throw new InvalidOperationException("KeycardProgramDefinition.OnProducedHandler or DesequencerDefinition.SpeedHandler failed.");

        // 3. PrintPrograms + PrinterDefinition hooks
        using var printerItem = reg.ItemFactory.Create(StockItem.Item("printer"));
        using var printerBattery = reg.ItemFactory.Create(batteryId);
        using var widgetChip = reg.ItemFactory.Create(new ResourceId("testmod", "item", "widget_chip"));
        using var scrapForPrint = reg.ItemFactory.Create(StockItem.Item("scrap_metal"));
        var printAccess = printerItem.Get<IWorkstationAccess>();
        if (!printAccess.TryPutItem(printerBattery, PrinterSlots.Battery) ||
            !printAccess.TryPutItem(widgetChip, PrinterSlots.Chip) ||
            !printAccess.TryPutItem(scrapForPrint, PrinterSlots.Input.Start) ||
            !printerItem.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight))
            throw new InvalidOperationException("Printer failed to run modded PrintProgramDefinition.");
        if (printBatchHooks != 1 || printerQualityHooks != 1 || lastPrintedQuality != 20)
            throw new InvalidOperationException("PrintProgramDefinition.MakeBatchHandler or PrinterDefinition.CompletedQualityHandler failed.");

        // 4. BottlePrinterRecipes + BottlePrinterDefinition hooks
        using var bpItem = reg.ItemFactory.Create(StockItem.Item("bottle_printer"));
        using var bpBattery = reg.ItemFactory.Create(batteryId);
        if (!bpItem.Get<IWorkstationAccess>().TryPutItem(bpBattery, 0) ||
            !bpItem.Get<IBottlePrinter>().Print(BottleSize.Small) ||
            bottleCreateHooks != 1 || bottlePrintHooks != 1)
            throw new InvalidOperationException("BottlePrinterRecipeDefinition or BottlePrinterDefinition hooks failed.");

        // 5. FurnaceDefinition hooks
        using var furnaceItem = reg.ItemFactory.Create(StockItem.Item("furnace"));
        using var furnaceBattery = reg.ItemFactory.Create(batteryId);
        using var scrap1 = reg.ItemFactory.Create(StockItem.Item("scrap_metal"));
        using var scrap2 = reg.ItemFactory.Create(StockItem.Item("scrap_metal"));
        var furnaceAccess = furnaceItem.Get<IWorkstationAccess>();
        if (!furnaceAccess.TryPutItem(furnaceBattery, 0) ||
            !furnaceAccess.TryPutItem(scrap1, furnaceAccess.FindInput(scrap1)) ||
            !furnaceAccess.TryPutItem(scrap2, furnaceAccess.FindInput(scrap2)) ||
            !furnaceItem.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight))
            throw new InvalidOperationException("Furnace failed to process with SmeltOutcomeHandler hook.");
        var ingot = furnaceAccess.GetSlot(Furnace.Output.Start).Item;
        if (furnaceOutcomeHooks != 1 || ingot == null || ingot.Get<IMetalMaterial>().Purity != MetalPurity.Perfect)
            throw new InvalidOperationException("FurnaceDefinition.SmeltOutcomeHandler hook did not apply Perfect purity.");

        // 6. ToolboxDefinition AcceptedItems extension
        using var toolboxItem = reg.ItemFactory.Create(StockItem.Item("toolbox"));
        using var widgetItem = reg.ItemFactory.Create(customWidgetId);
        if (!toolboxItem.Get<IWorkstationAccess>().CanPutItem(widgetItem, 0))
            throw new InvalidOperationException("ToolboxDefinition.AcceptedItems failed to admit custom widget.");

        Console.WriteLine("Open MachineManuals, KeycardPrograms, PrintPrograms, BottlePrinterRecipes, FurnaceDefinition, and ToolboxDefinition checks passed.");
    }

    private static void CheckStoryTradeSecurityAndUiHooks(EventBus bus)
    {
        var reg = new ContentRegistration(new ItemRegistry(), bus);

        var makerId = new ResourceId("testmod", "manufacturer", "acme");
        var acmeItemId = new ResourceId("testmod", "item", "acme_gadget");
        var customCustomerId = new ResourceId("testmod", "customer", "mod_visitor");
        var customArcId = new ResourceId("testmod", "character_calendar", "mod_arc");
        var customStoryId = new ResourceId("testmod", "story", "mod_listener");

        int storyMountHooks = 0, calendarResolveHooks = 0, profileAssembleHooks = 0;
        int budgetHooks = 0, bargainOddsHooks = 0, securityEvaluateHooks = 0, securitySettleHooks = 0;
        int appraisalPreviewHooks = 0, appraisalSubmittedHooks = 0;

        var mod = new Mod("testmod", plan =>
        {
            plan.OnRegister(BuiltInFlows.Manufacturers, w =>
                w.Register(new ManufacturerDefinition(makerId, "#123456", acmeItemId)));

            plan.OnRegister(BuiltInFlows.Items, w =>
                w.Register(new ItemDefinition(acmeItemId, ShapeGrid.SingleCell) { DefaultName = "Acme Gadget", DefaultUnitValue = 50 }));

            plan.OnRegister(BuiltInFlows.StoryCalendar, w =>
            {
                var georgio = w.Get(ResourceId.Parse("ps::character_calendar/georgio"));
                w.Edit(georgio.ResolveDayHandler).RegAfter((ref FunctionCall<CharacterCalendarContext, int> call) =>
                {
                    calendarResolveHooks++;
                    call.Result = 9;
                });
                w.Register(new CharacterCalendarEntry(customArcId, "mod_arc", 14));
            });

            plan.OnPostRegister(BuiltInFlows.CustomerProfiles, w =>
            {
                var lun = w.Get(OpeningSchedule.Customer("officerLunVisit"));
                w.Edit(lun.AssembleHandler).RegAfter((ref FunctionCall<CustomerReceptionAssembleContext, ValueTuple> call) =>
                    profileAssembleHooks++);
                w.Register(new CustomerReceptionProfileDefinition(customCustomerId, new CustomerReceptionProfile
                {
                    Buys = true,
                    Required = false,
                    ReportFactionChange = -12
                }));
            });

            plan.OnRegister(BuiltInFlows.BargainingRules, w =>
            {
                var rules = w.Get(BargainingRulesDefinition.DefaultId);
                w.Edit(rules.OddsHandler).RegAfter((ref FunctionCall<BargainOddsContext, (int Accept, int Leave)> call) =>
                {
                    bargainOddsHooks++;
                    call.Result = (100, 0);
                });
            });

            plan.OnRegister(BuiltInFlows.CounterSecurityPolicies, w =>
            {
                var sec = w.Get(CounterSecurityPolicyDefinition.DefaultId);
                w.Edit(sec.EvaluateEvidenceHandler).RegAfter((ref FunctionCall<CounterEvidenceContext, CounterReportEvidence> call) =>
                {
                    securityEvaluateHooks++;
                    call.Result = new CounterReportEvidence(true, call.Result.Reward + 25, call.Result.Severity);
                });
                w.Edit(sec.SettleHandler).RegAfter((ref FunctionCall<CounterInteraction, ValueTuple> call) =>
                    securitySettleHooks++);
            });

            plan.OnRegister(BuiltInFlows.AppraisalPolicies, w =>
            {
                var policy = w.Get(AppraisalPolicyDefinition.DefaultId);
                w.Edit(policy.PreviewHandler).RegAfter((ref FunctionCall<AppraisalPreviewContext, AppraisalEstimatePreview> call) =>
                {
                    appraisalPreviewHooks++;
                    return;
                });
                w.Edit(policy.SubmittedHandler).RegAfter((ref FunctionCall<AppraisalSubmittedContext, ValueTuple> call) =>
                    appraisalSubmittedHooks++);
            });

            plan.OnRegister(BuiltInFlows.StoryEvents, w =>
            {
                var story = StoryEventDefinition.Listen(customStoryId, ShopSession.StoreScene,
                    _ => { }, initiallyActive: true);
                w.Register(story);
                w.Edit(story.MountHandler).RegAfter((ref FunctionCall<StoryMountContext, ValueTuple> call) =>
                    storyMountHooks++);
            });

            plan.OnRegister(BuiltInFlows.Customers, w =>
            {
                w.Edit(w.Shop.CustomerBudgetAdjustment).RegAfter((ref FunctionCall<CustomerBudgetContext, long> call) =>
                {
                    budgetHooks++;
                    call.Result *= 2;
                });

                var visitor = new CustomerDefinition(customCustomerId, "Mod Visitor", _ => { })
                {
                    Trade = new CustomerTrade((_, item) => TradeValue.Of(item), _ => 100)
                };
                CustomerReception.Configure(visitor);
                w.Register(visitor);
            });
        });

        reg.Load(new ContentMod[] { new BaseGameContent(), mod });

        // 1. Open Manufacturers flow
        using var acmeItem = reg.ItemFactory.Create(acmeItemId);
        if (!acmeItem.TryGet<IItemManufacturer>(out var maker) || !maker.Id.Equals(makerId) || maker.DisplayColor != "#123456")
            throw new InvalidOperationException("BuiltInFlows.Manufacturers failed to bind modded manufacturer.");

        // 2. StoryEventDefinition.MountHandler + StoryCalendar + CharacterCalendar
        var runtime = new ItemRuntimeContext(bus);
        var setup = new NewGameSetup(reg.NewGame, reg.Perks, false);
        if (!setup.TrySelectScenario(ResourceId.Parse("ps::scenario/gunsmith")))
            throw new InvalidOperationException("Failed to select gunsmith scenario.");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), reg);
        var shop = run.Shop;
        run.Mount(runtime);
        shop.Mount(runtime);
        try
        {
            if (storyMountHooks != 1 || calendarResolveHooks == 0 ||
                shop.Player.Get<StoryFlags>().Get<int>("character_calendar.georgio") != 9 ||
                shop.Player.Get<StoryFlags>().Get<int>("character_calendar.mod_arc") != 14)
                throw new InvalidOperationException("Open StoryCalendar or StoryEventDefinition.MountHandler check failed.");

            // 3. CustomerProfiles + CustomerBudgetAdjustment + BargainingRules + CounterSecurityPolicies
            shop.SetShutterOpen(true);
            shop.Player.Get<StoryFlags>().Set("tutorial.bargainingIntroduced", true);
            shop.QueueCustomer(new ShopVisit(customCustomerId), next: true);
            if (!shop.TryCallNextCustomer() || shop.CurrentVisit == null || budgetHooks == 0 || shop.CurrentVisit.Budget < 200)
                throw new InvalidOperationException("CustomerBudgetAdjustment or custom CustomerReception profile failed.");
            var visit = shop.CurrentVisit;
            if (visit.Get<ICounterSecuritySubject>().Profile.ReportFactionChange != -12)
                throw new InvalidOperationException("CustomerReceptionProfileDefinition failed to configure ReportFactionChange.");

            if (!shop.ActiveTrade.TryBargain(visit, BargainOffer.Markup, 25) || bargainOddsHooks == 0)
                throw new InvalidOperationException("BargainingRulesDefinition.OddsHandler check failed.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();

            var evidence = shop.Get<CounterSecuritySession>().SecurityRulesFor(visit).EvaluateEvidence(shop, visit);
            if (securityEvaluateHooks == 0 || !evidence.Illegal || evidence.Reward < 75)
                throw new InvalidOperationException("CounterSecurityPolicyDefinition.EvaluateEvidenceHandler check failed.");

            if (!shop.Get<CounterSecuritySession>().TryAct(shop.Player, visit, CounterAction.Report))
                throw new InvalidOperationException("Failed to trigger counter security report.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            if (securitySettleHooks != 1)
                throw new InvalidOperationException("CounterSecurityPolicyDefinition.SettleHandler check failed.");

            // 4. CustomerProfiles AssembleHandler hook on vanilla visitor (officerLunVisit)
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("officerLunVisit")), next: true);
            if (!shop.TryCallNextCustomer() || profileAssembleHooks != 1)
                throw new InvalidOperationException("CustomerReceptionProfileDefinition.AssembleHandler check failed.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            shop.TryDismissCustomer();

            // 5. AppraisalPolicies
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("scavAppraisal")), next: true);
            if (!shop.TryCallNextCustomer() || shop.CurrentVisit == null)
                throw new InvalidOperationException("Failed to admit scavAppraisal for AppraisalPolicy check.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            using var hand = reg.ItemFactory.Create(StockItem.Item("hand"));
            if (!shop.PlaceCustomerProperty(hand))
                throw new InvalidOperationException("Failed to place hand on counter for AppraisalPolicy check.");
            int trueVal = hand.Get<IAppraisalValue>().TrueValue;
            if (!shop.CurrentVisit.Get<IAppraisalClient>().Submit(shop, hand, trueVal) ||
                appraisalPreviewHooks == 0 || appraisalSubmittedHooks != 1)
                throw new InvalidOperationException("AppraisalPolicyDefinition Preview/Submitted handlers check failed.");
        }
        finally
        {
            run.Unmount();
        }

        _ = FactionRanks.Security;
        Console.WriteLine("Open Manufacturers, StoryCalendar, StoryEventDefinition, CustomerProfiles, BargainingRules, CounterSecurityPolicies, and AppraisalPolicies checks passed.");
    }

    private static void CheckPlaytestRestorations(EventBus bus)
    {
        // 1. Budget 0 selling + bonus rep, and TradeFeedbackPolicies (vanilla ChemicalFeedbackHelper, SoldItem, SecData parity)
        int handnoteChance = 100;
        var reg = new ContentRegistration(new ItemRegistry(), bus);
        reg.Load(new ContentMod[]
        {
            new BaseGameContent(),
            new Mod("trade_feedback_probe", plan =>
                plan.OnPostRegister(BuiltInFlows.TradeFeedbackPolicies, w =>
                {
                    var policy = w.Get(TradeFeedbackPolicyDefinition.DefaultId);
                    policy.GhostwaterNoteThresholdMl = 2500;
                    policy.SetAlwaysFeedback(OpeningSchedule.Customer("spacerMedical"), true);
                    policy.SetAlwaysFeedback(OpeningSchedule.Customer("generic_water_buyer"), true);
                    policy.SetAlwaysFeedback(OpeningSchedule.Customer("waterSpace2"), true);
                    w.Edit(policy.DispatchReactionHandler).RegBefore((ref FunctionCall<TradeFeedbackDispatchContext, ValueTuple> call) =>
                        policy.HandnoteChancePercent = handnoteChance);
                }))
        });

        var runtime = new ItemRuntimeContext(bus, 50);
        var setup = new NewGameSetup(reg.NewGame, reg.Perks, false);
        if (!setup.TrySelectScenario(ResourceId.Parse("ps::scenario/gunsmith")))
            throw new InvalidOperationException("Failed to select scenario.");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), reg);
        var shop = run.Shop;
        run.Mount(runtime);
        shop.Mount(runtime);
        try
        {
            shop.SetShutterOpen(true);

            // 1a. Selling at budget 0 grants faction reputation and completes trade.
            // Also verify hospitalAdmin (IsPersonalUse == false) still reports chem crime on lethal/mislabeled chem but does NOT generate a handnote/return visit,
            // and Unusable Immunivax does NOT trigger ChemicalFeedback (matches vanilla REV13).
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("hospitalAdmin")), next: true);
            if (!shop.TryCallNextCustomer() || shop.CurrentVisit == null)
                throw new InvalidOperationException("Failed to call hospitalAdmin.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            shop.CurrentVisit.Budget = 0;
            double upperRepBefore = shop.Player.Reputation.ForFaction(FactionRanks.Upper).Amount;
            using var freePill = reg.ItemFactory.Create(StockItem.Item("caffeine_pill"));
            if (!shop.Counter.PlaceInFirstSpace(freePill) ||
                !shop.ActiveTrade.TryTrade(shop.CurrentVisit, freePill, null, true) ||
                shop.Player.Reputation.ForFaction(FactionRanks.Upper).Amount <= upperRepBefore)
                throw new InvalidOperationException("Budget == 0 sale failed or granted no reputation.");

            using var brokenVax = reg.ItemFactory.Create(StockItem.Item("large_purple_injector"));
            brokenVax.Get<IImmunivax>().SetCondition(InjectorCondition.Unusable);
            brokenVax.Get<IEditableItemLabel>().TrySelect("genuine");
            shop.CurrentVisit.Budget = 1000;
            if (!shop.Counter.PlaceInFirstSpace(brokenVax) ||
                !shop.ActiveTrade.TryTrade(shop.CurrentVisit, brokenVax, null, true))
                throw new InvalidOperationException("Failed to sell unusable Immunivax.");
            shop.TryDismissCustomer();

            // 1b. Selling ghostwater (band 3: 97% water) claimed as pure_water (band 0 -> 4x weight = 3000 mL >= 2500) -> ghostwater threat note + Endangerment
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("corporateBuyer")), next: true);
            if (!shop.TryCallNextCustomer() || shop.CurrentVisit == null)
                throw new InvalidOperationException("Failed to call corporateBuyer.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            using var ghostBottle = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            var ghostContainer = ghostBottle.Get<ILiquidContainer>();
            var waterChem = ghostContainer.Contents.Catalog.Get(new ResourceId("ps", "chemical", "water"));
            var heavyMetal = ghostContainer.Contents.Catalog.Get(new ResourceId("ps", "chemical", "heavy_metal"));
            var ghostMix = new GameLiquid(ghostContainer.Contents.Catalog);
            ghostMix.SetAmount(waterChem, 727_500);
            ghostMix.SetAmount(heavyMetal, 22_500);
            ghostContainer.SetContents(ghostMix);
            ghostBottle.Get<IWaterQualityLabel>().SetLabel(9990, exposed: false);
            if (!shop.Counter.PlaceInFirstSpace(ghostBottle) ||
                !shop.ActiveTrade.TryTrade(shop.CurrentVisit, ghostBottle, null, true))
                throw new InvalidOperationException("Failed to sell mislabeled ghostwater.");
            shop.TryDismissCustomer();

            // 1c. Selling lethal zyanide-spiked drink to personal-use customer -> next-day Handnote + rep loss + crime
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("generic_water_buyer")), next: true);
            if (!shop.TryCallNextCustomer() || shop.CurrentVisit == null)
                throw new InvalidOperationException("Failed to call generic_water_buyer for lethal drink test.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            shop.CurrentVisit.Budget = 1000;
            using var lethalBottle = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            var lethalContainer = lethalBottle.Get<ILiquidContainer>();
            var zyanide = lethalContainer.Contents.Catalog.Get(new ResourceId("ps", "chemical", "zyanide"));
            var lethalMix = new GameLiquid(lethalContainer.Contents.Catalog);
            lethalMix.SetAmount(waterChem, 499_300);
            lethalMix.SetAmount(zyanide, 700); // 700 * 1.66 = 1162 >= 1000 (lethal)
            lethalContainer.SetContents(lethalMix);
            lethalBottle.Get<IWaterQualityLabel>().SetLabel(9900, exposed: false);
            if (!shop.Counter.PlaceInFirstSpace(lethalBottle) ||
                !shop.ActiveTrade.TryTrade(shop.CurrentVisit, lethalBottle, null, true))
                throw new InvalidOperationException("Failed to sell lethal zyanide-spiked bottle.");
            shop.TryDismissCustomer();

            void NextBusinessDay()
            {
                for (int i = 0; i < 96 && !shop.CanCloseShutter && !shop.ClosedForDay; i++)
                {
                    if (shop.CurrentVisit == null) { if (!shop.TryCallNextCustomer()) break; }
                    else if (!shop.TryDismissCustomer())
                    {
                        if (!shop.Conversation.IsActive) break;
                        if (shop.Conversation.Current.Choices.Count > 0) shop.Conversation.Choose(0);
                        else shop.Conversation.Advance();
                    }
                }
                shop.SetShutterOpen(false);
                shop.EndDay();
                shop.SetShutterOpen(true);
            }

            double lowerBeforeReview = shop.Player.Reputation.ForFaction(FactionRanks.Lower).Amount;
            long crimeBeforeReview = shop.Get<ShopInvestigation>().Outstanding;
            NextBusinessDay();

            int noteCount = shop.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Equals(ShopStoryContent.PaperNote));
            if (noteCount != 2 || shop.Player.Reputation.ForFaction(FactionRanks.Lower).Amount > lowerBeforeReview - 15 ||
                shop.Get<ShopInvestigation>().Outstanding <= crimeBeforeReview)
                throw new InvalidOperationException($"Expected 2 handnotes (lethal + ghostwater), >= 15 rep drop, and Endangerment crime; notes={noteCount}, repDelta={shop.Player.Reputation.ForFaction(FactionRanks.Lower).Amount - lowerBeforeReview}, crimeDelta={shop.Get<ShopInvestigation>().Outstanding - crimeBeforeReview}.");
            foreach (var placed in shop.FrontCounter.Placed.ToArray())
                if (placed.Item.Definition.Id.Equals(ShopStoryContent.PaperNote)) placed.Item.Destroy();

            // 1d. Selling mislabeled Caffeine Pill with HandnoteChancePercent = 0 -> Returning refund visitor in customer queue
            handnoteChance = 0;
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("spacerMedical")), next: true);
            if (!shop.TryCallNextCustomer() || shop.CurrentVisit == null)
                throw new InvalidOperationException("Failed to call spacerMedical for mislabel refund test.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            shop.CurrentVisit.Budget = 1000;
            using var mislabeledPill = reg.ItemFactory.Create(StockItem.Item("caffeine_pill"));
            mislabeledPill.Get<IEditableItemLabel>().TrySelect("lab_pure");
            if (!shop.Counter.PlaceInFirstSpace(mislabeledPill) ||
                !shop.ActiveTrade.TryTrade(shop.CurrentVisit, mislabeledPill, null, true))
                throw new InvalidOperationException("Failed to sell mislabeled caffeine pill.");
            shop.TryDismissCustomer();

            NextBusinessDay();
            while (shop.CurrentVisit == null || !shop.CurrentVisit.Customer.Equals(TradeFeedback.FeedbackCustomerId))
            {
                if (shop.CurrentVisit != null) shop.TryDismissCustomer();
                if (!shop.TryCallNextCustomer())
                    throw new InvalidOperationException("Returning chemical_feedback visitor was not inserted into customer queue.");
            }
            while (shop.Conversation.IsActive && shop.Conversation.Current.Choices.Count == 0)
                shop.Conversation.Advance();
            if (!shop.Conversation.IsActive || shop.Conversation.Current.Choices.Count < 2)
                throw new InvalidOperationException("Returning refund visitor did not present accept/refuse choices.");
            long cashBeforeRefund = shop.Player.Credits;
            shop.Conversation.Choose(0);
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            if (shop.Player.Credits >= cashBeforeRefund)
                throw new InvalidOperationException("Accepting refund did not deduct customer refund credits.");

            // 1e. Selling non-toxic euphoric drink (euphoria >= Mild) to personal-use buyer -> returns as FeedbackBuyerCustomerId with 3x budget
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("waterSpace2")), next: true);
            if (!shop.TryCallNextCustomer() || shop.CurrentVisit == null)
                throw new InvalidOperationException("Failed to call waterSpace2 for returning buyer test.");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            shop.CurrentVisit.Budget = 1000;
            using var euphoricBottle = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            var eContainer = euphoricBottle.Get<ILiquidContainer>();
            var eExtract = eContainer.Contents.Catalog.Get(new ResourceId("ps", "chemical", "dream_cap_extract"));
            var eMix = new GameLiquid(eContainer.Contents.Catalog);
            eMix.SetAmount(waterChem, 490_000);
            eMix.SetAmount(eExtract, 2_000); // euphoria = 2000 (>= Mild 1000, not toxic)
            eContainer.SetContents(eMix);
            euphoricBottle.Get<IWaterQualityLabel>().SetLabel(9800, exposed: false);
            if (!shop.Counter.PlaceInFirstSpace(euphoricBottle) ||
                !shop.ActiveTrade.TryTrade(shop.CurrentVisit, euphoricBottle, null, true))
                throw new InvalidOperationException("Failed to sell euphoric bottled_water.");
            shop.TryDismissCustomer();

            NextBusinessDay();
            while (shop.CurrentVisit == null || !shop.CurrentVisit.Customer.Equals(TradeFeedback.FeedbackBuyerCustomerId))
            {
                if (shop.CurrentVisit != null) shop.TryDismissCustomer();
                if (!shop.TryCallNextCustomer())
                    throw new InvalidOperationException("Returning euphoric chemical_returning_buyer was not inserted into customer queue.");
            }
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            if (!shop.CustomerBudget.HasValue || shop.CustomerBudget.Value < 50)
                throw new InvalidOperationException("Returning euphoric buyer has no valid budget.");
            // H9: chemical_returning_buyer must award faction reputation on purchase.
            double repBeforeReturningBuy = shop.Player.Reputation.ForFaction(FactionRanks.Lower).Amount;
            using var returnBuy = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            if (!shop.Counter.PlaceInFirstSpace(returnBuy) ||
                !shop.ActiveTrade.TryTrade(shop.CurrentVisit, returnBuy, null, true))
                throw new InvalidOperationException("Returning euphoric buyer refused to purchase bottled_water.");
            if (shop.Player.Reputation.ForFaction(FactionRanks.Lower).Amount <= repBeforeReturningBuy)
                throw new InvalidOperationException("Returning euphoric buyer did not award faction reputation (H9).");
            shop.TryDismissCustomer();

            // 2. Bloomberry (wine_berry) Magnifier inspection
            using var berry = reg.ItemFactory.Create(StockItem.Item("wine_berry"));
            using var magnifier = reg.ItemFactory.Create(StockItem.Item("magnifier"));
            if (!berry.TryGet<IInspectionLayers>(out _) || !magnifier.Get<IItemTargetTool>().TryUseOn(berry))
                throw new InvalidOperationException("Magnifier failed to inspect wine_berry.");

            // 3. Slot lock (IItemExportPolicy) & Progress gauge on HydroponicMachine
            using var hydro = reg.ItemFactory.Create(StockItem.Item("hydroponic"));
            using var seed = reg.ItemFactory.Create(StockItem.Item("nutrifruit_seed"));
            using var hydroMod = reg.ItemFactory.Create(StockItem.Item("farm_module_nutrifruit"));
            using var hydroWater = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            using var hydroBat = reg.ItemFactory.Create(StockItem.Item("energy_credit"));
            var hMix = new GameLiquid(hydroWater.Get<ILiquidContainer>().Contents.Catalog);
            hMix.SetAmount(waterChem, 450_000);
            hMix.SetAmount(hMix.Catalog.Get(new ResourceId("ps", "chemical", "mineral")), 4_500);
            if (!hydroWater.Get<ILiquidContainer>().SetContents(hMix))
                throw new InvalidOperationException("Failed to fill hydro water bottle.");
            var hydroAccess = hydro.Get<IWorkstationAccess>();
            if (!hydroAccess.TryPutItem(hydroBat, HydroponicDefinition.BatterySlot))
                throw new InvalidOperationException("Failed to insert hydro battery.");
            if (!hydroAccess.TryPutItem(hydroWater, HydroponicDefinition.WaterSlot))
                throw new InvalidOperationException("Failed to insert hydro water.");
            int modSlot = hydroAccess.FindInput(hydroMod);
            if (modSlot < 0 || !hydroAccess.TryPutItem(hydroMod, modSlot))
                throw new InvalidOperationException("Failed to insert hydro module.");
            if (!hydroAccess.TryPutItem(seed, HydroponicDefinition.SeedSlot))
                throw new InvalidOperationException("Failed to insert hydro seed.");
            var hydroNight = hydro.Get<IHydroponicMachine>().AdvanceNight();
            if (hydroNight != HydroponicNightResult.Growing)
                throw new InvalidOperationException("Failed to start hydroponic growth: " + hydroNight);
            var exportPolicy = (IItemExportPolicy)hydro.Storage;
            if (exportPolicy.CanExportItem(seed) || exportPolicy.CanExportItem(hydroMod))
                throw new InvalidOperationException("Hydroponic IItemExportPolicy allowed exporting locked growing seed or module.");

            // 4. Latent heat boiling clamp at 100 C + superheated climb + custom phase products
            using var beaker = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            var bContainer = beaker.Get<ILiquidContainer>();
            var bMix = new GameLiquid(bContainer.Contents.Catalog);
            bMix.SetAmount(waterChem, 10_000);
            bMix.SetAmount(bContainer.Contents.Catalog.Get(new ResourceId("ps", "chemical", "mineral")), 1_000);
            bMix.SetTemperature(95);
            bContainer.SetContents(bMix);
            var previousEnv = shop.EnvironmentTemperature;
            shop.EnvironmentTemperature = new AmbientTemperature(140);
            if (!shop.Counter.PlaceInFirstSpace(beaker))
                throw new InvalidOperationException("Failed to place liquid bottle on counter for boiling test.");
            double maxTempWhileWet = double.NegativeInfinity;
            for (int step = 0; step < 5000; step++)
            {
                beaker.OnFixedUpdate(1.0);
                if (bContainer.Contents.GetAmount(waterChem) > 0)
                    maxTempWhileWet = Math.Max(maxTempWhileWet, bContainer.Contents.Temperature);
            }
            shop.EnvironmentTemperature = previousEnv;
            if (maxTempWhileWet > 100.01 || bContainer.Contents.GetAmount(waterChem) != 0 || bContainer.Contents.Temperature <= 105)
                throw new InvalidOperationException($"Latent heat boiling clamp failed: maxTempWhileWet={maxTempWhileWet:F2}, remainingWater={bContainer.Contents.GetAmount(waterChem)}, finalTemp={bContainer.Contents.Temperature:F2}.");

            // 4b. Custom chemical with BoilingProduct and FreezingProduct phase conversions via LiquidContainer + AmbientTemperature
            var synth = new ChemicalCatalog();
            var steam = synth.Register(new ResourceId("testmod", "chemical", "steam"), specificHeatCapacity: 1);
            var ice = synth.Register(new ResourceId("testmod", "chemical", "ice"), specificHeatCapacity: 1);
            var meltFluid = synth.Register(new ResourceId("testmod", "chemical", "melt_fluid"),
                boilingPoint: 80, freezingPoint: 0, specificHeatCapacity: 1);
            meltFluid.BoilingProduct = steam;
            meltFluid.FreezingProduct = ice;
            synth.CompleteRegistration();
            var synthScheduler = new ChemicalScheduler(synth);
            synthScheduler.CompleteRegistration();
            var synthDef = new ItemDefinition(new ResourceId("testmod", "item", "synth_flask"), ShapeGrid.SingleCell, b =>
                new LiquidContainer(synthScheduler, new GameLiquid(synth, 75,
                    new[] { new ChemicalAmount(meltFluid, 1000) })).Register(b));
            using var synthItem = reg.ItemFactory.Create(synthDef);
            var synthContainer = synthItem.Get<ILiquidContainer>();
            shop.Counter.PlaceInFirstSpace(synthItem);
            shop.EnvironmentTemperature = new AmbientTemperature(140);
            for (int step = 0; step < 300; step++) synthItem.OnFixedUpdate(1.0);
            if (synthContainer.Contents.GetAmount(steam) <= 0 || synthContainer.Contents.GetAmount(meltFluid) >= 1000 ||
                synthContainer.Contents.Temperature > 140.01)
                throw new InvalidOperationException($"BoilingProduct phase transition failed: steam={synthContainer.Contents.GetAmount(steam)}, temp={synthContainer.Contents.Temperature:F2}.");

            var coolDef = new ItemDefinition(new ResourceId("testmod", "item", "cool_flask"), ShapeGrid.SingleCell, b =>
                new LiquidContainer(synthScheduler, new GameLiquid(synth, 5,
                    new[] { new ChemicalAmount(meltFluid, 1000) })).Register(b));
            using var coolItem = reg.ItemFactory.Create(coolDef);
            var coolContainer = coolItem.Get<ILiquidContainer>();
            shop.Counter.PlaceInFirstSpace(coolItem);
            shop.EnvironmentTemperature = new AmbientTemperature(-20);
            for (int step = 0; step < 200; step++) coolItem.OnFixedUpdate(1.0);
            if (coolContainer.Contents.GetAmount(ice) <= 0 || coolContainer.Contents.GetAmount(meltFluid) >= 1000)
                throw new InvalidOperationException($"FreezingProduct phase transition failed: ice={coolContainer.Contents.GetAmount(ice)}, temp={coolContainer.Contents.Temperature:F2}.");
            shop.EnvironmentTemperature = previousEnv;

            // 5. TPS scaling speedup on RuntimeLoop (200 TPS vs 50 TPS on identical heated item exchange)
            beaker.Destroy();
            synthItem.Destroy();
            coolItem.Destroy();
            using var bottleSlow = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            using var bottleFast = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            var warmWater = new GameLiquid(waterChem.Catalog, 80, new[] { new ChemicalAmount(waterChem, 100_000) });
            bottleSlow.Get<ILiquidContainer>().SetContents(warmWater);
            bottleFast.Get<ILiquidContainer>().SetContents(warmWater);
            if (!shop.Counter.PlaceInFirstSpace(bottleSlow) || !shop.Counter.PlaceInFirstSpace(bottleFast))
                throw new InvalidOperationException("Failed to place bottles on counter for TPS test.");
            double AdvanceTemp(IGameItem item, double tps)
            {
                var rt = new ItemRuntimeContext(bus, 50);
                var container = item.Get<ILiquidContainer>();
                var probe = new SingleItemUpdateProxy(item);
                rt.Loop.Bind(probe, null);
                rt.Loop.SetTickRate(tps);
                for (int i = 0; i < 100; i++) rt.Loop.Update(.02, .02, true);
                return container.Contents.Temperature;
            }
            double t50 = AdvanceTemp(bottleSlow, 50);
            double t200 = AdvanceTemp(bottleFast, 200);
            if (!(80 - t200 > (80 - t50) * 3.0) || !(t50 < 80))
                throw new InvalidOperationException($"TPS speed scaling did not speed up cooling (~4x expected): 50TPS->{t50:F2}, 200TPS->{t200:F2}.");
        }
        finally
        {
            run.Unmount();
        }
        Console.WriteLine("Playtest restoration checks passed (budget-0 trade, trade feedback notes & returning client, wine_berry magnifier, export lock, latent heat clamp, TPS speedup).");
    }

    private static void CheckBatchAndVisitorRestorations(EventBus bus)
    {
        var reg = new ContentRegistration(new ItemRegistry(), bus);
        reg.Load(new ContentMod[] { new BaseGameContent() });
        var runtime = new ItemRuntimeContext(bus, 50);

        List<ItemInfoEntry> ReadEntries(IGameItem item, ItemInfoView view = ItemInfoView.Details)
        {
            var collector = new InfoCollector();
            ItemInformation.Write(item, view, collector);
            return collector.Rows;
        }

        // 1. MoistureFarm shared air desc, Blender content loss & action label, CurrentConverter connected draw, FishStock info
        using (var farm = reg.ItemFactory.Create(StockItem.Item("moisture_farm")))
        {
            if (string.IsNullOrEmpty(farm.Description) || !farm.Description.Contains("decreases the output", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("MoistureFarm description missing shared_air_desc: " + farm.Description);
        }

        using (var blender = reg.ItemFactory.Create(StockItem.Item("blender")))
        {
            var modAccess = blender.Get<IWorkstationAccess>();
            var loss0 = ReadEntries(blender);
            if (!loss0.Any(e => e.Text.Contains("35%")))
                throw new InvalidOperationException("Blender missing 35% content loss tooltip.");
            using var m1 = reg.ItemFactory.Create(StockItem.Item("chem_module"));
            if (!modAccess.TryPutItem(m1, 17))
                throw new InvalidOperationException("Failed to place chem_module into blender module slot 17.");
            if (!ReadEntries(blender).Any(e => e.Text.Contains("20%")))
                throw new InvalidOperationException("Blender did not update content loss to 20% after 1 module.");
            var actions = (IItemPanelCommands)blender.Get<IBlender>();
            if (string.IsNullOrEmpty(actions.Label(0)))
                throw new InvalidOperationException("Blender start action label missing.");
        }

        using (var converter = reg.ItemFactory.Create(StockItem.Item("current_converter")))
        using (var furnace = reg.ItemFactory.Create(StockItem.Item("furnace")))
        {
            var slot = furnace.Get<IWorkstationAccess>();
            if (!slot.TryPutItem(converter, 0))
                throw new InvalidOperationException("Failed to socket CurrentConverter into furnace.");
            if (!ReadEntries(converter).Any(e => e.Text.Contains("Connected") || e.Text.Contains("Electric Furnace")))
                throw new InvalidOperationException("CurrentConverter connected nightly cost tooltip missing.");
        }

        using (var roe = reg.ItemFactory.Create(StockItem.Item("tilapia_roe")))
        using (var fry = reg.ItemFactory.Create(StockItem.Item("tilapia_fry")))
        using (var fish = reg.ItemFactory.Create(StockItem.Item("electric_eel")))
        using (var sturgeon = reg.ItemFactory.Create(StockItem.Item("sturgeon")))
        {
            roe.Get<FishStock>().State.Fertilized = true;
            var roeEntries = ReadEntries(roe);
            if (!roeEntries.Any(e => e.Text.Contains("Fertilized")) ||
                roeEntries.Any(e => e.Text.Contains("Suffocating")) ||
                !roeEntries.Any(e => e.Text.Contains("Health:")))
                throw new InvalidOperationException("Roe FishStock tooltip verification failed.");

            var fryEntries = ReadEntries(fry);
            if (!fryEntries.Any(e => e.Text.Contains("Suffocating")) ||
                fryEntries.Any(e => e.Text.Contains("Raise only")))
                throw new InvalidOperationException("Fry FishStock tooltip verification failed (H6).");

            var eelStock = fish.Get<FishStock>();
            eelStock.State.Age = eelStock.Species.Days[2]; // Stage 2 juvenile eel outputs 1 kJ/night
            var eelEntries = ReadEntries(fish);
            if (!eelEntries.Any(e => e.Text.Contains("Age:")) ||
                !eelEntries.Any(e => e.Text.Contains("Power 1 kJ")) ||
                !eelEntries.Any(e => e.Text.Contains("Suffocating")))
                throw new InvalidOperationException("Juvenile electric_eel tooltip verification failed (H6).");

            var stStock = sturgeon.Get<FishStock>();
            stStock.State.Age = stStock.Species.Days[4]; // adult
            stStock.State.Health = stStock.Species.MaxHealth * 0.5f;
            var injuredSturgeon = ReadEntries(sturgeon);
            if (!injuredSturgeon.Any(e => e.Text.Contains("Recovering")) ||
                !injuredSturgeon.Any(e => e.Text.Contains("paused until healed")))
                throw new InvalidOperationException("Injured adult sturgeon tooltip missing Recovering/paused state (H6).");
            stStock.State.EggGrams = stStock.Species.Weights[4];
            var gravidSturgeon = ReadEntries(sturgeon);
            if (!gravidSturgeon.Any(e => e.Text.Contains("Gravid")) ||
                !gravidSturgeon.Any(e => e.Text.Contains("full")))
                throw new InvalidOperationException("Gravid sturgeon tooltip must show Gravid and EggsFull before paused (H6).");

            stStock.State.Dead = true;
            stStock.State.CarcassKcal = 120;
            var deadEntries = ReadEntries(sturgeon);
            if (!deadEntries.Any(e => e.Text.Contains("Dead")) ||
                !deadEntries.Any(e => e.Text.Contains("Age:")) ||
                !deadEntries.Any(e => e.Text.Contains("120")))
                throw new InvalidOperationException("Carcass FishStock tooltip verification failed.");
        }

        // 2. Water luxury refusal (dialogue_no_luxury), PortablePurifier failure feedback, Sentinel Scalper, Ret. Water Merchant, Foodie, CaseEnjoyer, Nellis, Hitman, PoisonBuyer
        var setup = new NewGameSetup(reg.NewGame, reg.Perks, false);
        if (!setup.TrySelectScenario(ResourceId.Parse("ps::scenario/water_merchant")))
            throw new InvalidOperationException("Failed to select water_merchant scenario.");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/hard"));
        if (!setup.TryTogglePerk(ResourceId.Parse("ps::perk/sentinel")))
            throw new InvalidOperationException("Failed to toggle sentinel perk.");
        using var run = GameRun.Create(setup.CreateRequest(), reg);
        var shop = run.Shop;
        run.Mount(runtime);
        shop.Mount(runtime);
        try
        {
            // PortablePurifier clean/low-charge warnings via Shop.Feedback without breaking CanUseOn == false
            string lastFeedback = null;
            shop.Feedback += (msg, _, _) => lastFeedback = msg.Fallback ?? msg.Key;
            var waterChem = shop.Catalog.Results.Get(BuiltInFlows.Chemicals).Get(ResourceId.Parse("ps::chemical/water"));
            using var cleanBottle = reg.ItemFactory.Create(StockItem.Item("bottled_water"));
            WaterStock.Fill(cleanBottle, 0);
            var purifier = shop.Storage.Placed.First(p => p.Item.Definition.Id.Id == "portable_water_purifier").Item;
            if (!shop.Counter.PlaceInFirstSpace(cleanBottle)) throw new InvalidOperationException("Place clean bottle failed.");
            var purifierTarget = new ShopWindowTarget(ShopArea.Storage, purifier);
            var cleanTarget = new ShopWindowTarget(ShopArea.Counter, cleanBottle);
            if (shop.TryUseOn(purifierTarget, cleanTarget))
                throw new InvalidOperationException("PortablePurifier should still return false on already-clean water.");
            if (string.IsNullOrEmpty(lastFeedback) || !lastFeedback.Contains("Basewater", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Expected PortablePurifier already-clean feedback, got: " + lastFeedback);

            using var dirtyBottle = reg.ItemFactory.Create(StockItem.Item("water_jug"));
            WaterStock.Fill(dirtyBottle, 4, startingRust: true);
            purifier.Get<IPortablePurifier>().SetRemaining(1);
            if (!shop.Counter.PlaceInFirstSpace(dirtyBottle)) throw new InvalidOperationException("Place dirty jug failed.");
            lastFeedback = null;
            if (shop.TryUseOn(purifierTarget, new ShopWindowTarget(ShopArea.Counter, dirtyBottle)))
                throw new InvalidOperationException("PortablePurifier should fail when charge is insufficient.");
            if (string.IsNullOrEmpty(lastFeedback) || !lastFeedback.Contains("charge", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Expected PortablePurifier low-charge feedback, got: " + lastFeedback);

            shop.SetShutterOpen(true);

            // Water luxury refusal: thirstySpacer vs waterStockpiler vs cluelessTouristBuyer
            using var luxuryWater = reg.ItemFactory.Create(StockItem.Item("bottled_water_premium"));
            if (!shop.Counter.PlaceInFirstSpace(luxuryWater))
                throw new InvalidOperationException("Place premium water failed.");

            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("thirstySpacer")), next: true);
            shop.TryCallNextCustomer();
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            if (shop.TryQuoteTrade(luxuryWater, out _, out _, true))
                throw new InvalidOperationException("Lower-level water buyer must refuse luxury_item.");
            shop.ActiveTrade.UpdateItem(shop.Player, luxuryWater);
            if (!shop.Conversation.IsActive || shop.Conversation.Current.Text.Key != "dialogue_no_luxury" || !shop.Conversation.Current.AllowsTrade)
                throw new InvalidOperationException("Expected dialogue_no_luxury with AllowsTrade=true on counter luxury item.");
            shop.Conversation.Close();
            shop.TryDismissCustomer();

            foreach (var allowedWaterGuest in new[] { "waterStockpiler", "cluelessTouristBuyer" })
            {
                shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer(allowedWaterGuest)), next: true);
                shop.TryCallNextCustomer();
                while (shop.Conversation.IsActive) shop.Conversation.Advance();
                shop.ActiveTrade.UpdateItem(shop.Player, luxuryWater);
                if (shop.Conversation.IsActive && shop.Conversation.Current.Text.Key == "dialogue_no_luxury")
                    throw new InvalidOperationException(allowedWaterGuest + " should not trigger dialogue_no_luxury.");
                if (!shop.TryQuoteTrade(luxuryWater, out _, out _, true))
                    throw new InvalidOperationException(allowedWaterGuest + " must accept luxury water.");
                shop.TryDismissCustomer();
            }

            // poisonBuyer
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("poisonBuyer")), next: true);
            shop.TryCallNextCustomer();
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            using var poison = reg.ItemFactory.Create(StockItem.Item("zyanide_pill"));
            using var reagent = reg.ItemFactory.Create(StockItem.Item("common_chemical"));
            if (!shop.Counter.PlaceInFirstSpace(poison) || !shop.Counter.PlaceInFirstSpace(reagent) ||
                !shop.TryQuoteTrade(poison, out _, out _, true) || !shop.TryQuoteTrade(reagent, out _, out _, true) ||
                shop.TryQuoteTrade(luxuryWater, out _, out _, true))
                throw new InvalidOperationException("poisonBuyer interest checks failed.");
            shop.TryDismissCustomer();
            foreach (var p in shop.Counter.Placed.ToArray()) p.Item.Destroy();
            shop.Player.AddCredits(50000);

            void FinishDialogue()
            {
                for (int step = 0; step < 64 && shop.Conversation.IsActive; step++)
                {
                    if (shop.Conversation.Advance()) continue;
                    var current = shop.Conversation.Current;
                    if (current?.Choices.Count > 0)
                    {
                        bool picked = false;
                        for (int c = 0; c < current.Choices.Count; c++)
                            if (shop.Conversation.Choose(c)) { picked = true; break; }
                        if (!picked) { shop.Conversation.Close(); break; }
                    }
                    else { shop.Conversation.Close(); break; }
                }
            }

            // Helper to advance shop day cleanly
            void AdvanceToDay(int targetDay)
            {
                while (shop.Day < targetDay)
                {
                    shop.Player.Properties.Set(ShopPlayerProperties.DaysSinceInjection, 0);
                    int guard = 0;
                    while (shop.TryCallNextCustomer() && guard++ < 64)
                    {
                        FinishDialogue();
                        shop.TryDismissCustomer();
                    }
                    if (shop.CurrentVisit != null)
                    {
                        FinishDialogue();
                        if (shop.CurrentVisit != null && !shop.TryDismissCustomer())
                            throw new InvalidOperationException($"Customer {shop.CurrentVisit?.Customer.Id} could not be dismissed on day {shop.Day} (conv={shop.Conversation.IsActive}, allowsDismiss={shop.Conversation.AllowsDismiss}, hasMerchants={shop.HasMerchantCounters}).");
                    }
                    shop.SetShutterOpen(false);
                    shop.SetConsoleDay(shop.Day + 1);
                    shop.SetShutterOpen(true);
                }
            }

            // Day 2: CaseEnjoyer trigger (requires >= 2 access_card / supply_crate)
            using var c1 = reg.ItemFactory.Create(StockItem.Item("sec_keycard"));
            using var c2 = reg.ItemFactory.Create(StockItem.Item("eng_keycard"));
            shop.Storage.PlaceInFirstSpace(c1);
            shop.Storage.PlaceInFirstSpace(c2);
            AdvanceToDay(2);
            bool sawCaseEnjoyer = false;
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "caseEnjoyer") sawCaseEnjoyer = true;
                FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawCaseEnjoyer) throw new InvalidOperationException("caseEnjoyer did not appear on Day 2 with 2 keycards.");

            // Day 3: retired_water_merchant (3 % 7 == 3, water_merchant start)
            AdvanceToDay(3);
            foreach (var clutter in shop.FrontCounter.Placed.ToArray()) clutter.Item.Destroy();
            bool sawRetiredWater = false;
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "retired_water_merchant")
                {
                    sawRetiredWater = true;
                    FinishDialogue();
                    if (!shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "water_purifier") ||
                        !shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "moisture_farm"))
                        throw new InvalidOperationException($"retired_water_merchant missing purifiers/moisture farm. Placed=[{string.Join(",", shop.FrontCounter.Placed.Select(p => p.Item.Definition.Id.Id))}] Pending={shop.FrontCounter.PendingCount}");
                }
                else FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawRetiredWater) throw new InvalidOperationException("retired_water_merchant did not appear on Day 3.");

            // Day 6: scalper (Sentinel + 6 % 7 == 6, Genuine large_purple_injector)
            AdvanceToDay(6);
            bool sawScalper = false;
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "scalper")
                {
                    sawScalper = true;
                    FinishDialogue();
                    var vaxPos = shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Id == "large_purple_injector");
                    var vax = vaxPos.Item;
                    bool moved = shop.TryMove(ShopArea.FrontCounter, vaxPos.OriginIndex % shop.FrontCounter.Width, vaxPos.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0);
                    bool quoted = shop.TryQuoteTrade(vax, out _, out long scalperPrice, true);
                    if (!moved || vax.Get<IImmunivax>().Condition != InjectorCondition.Genuine || !quoted || scalperPrice < 160 * 125 / 100)
                        throw new InvalidOperationException($"scalper check failed: moved={moved}, cond={vax.Get<IImmunivax>().Condition}, quoted={quoted}, price={scalperPrice}");
                }
                else FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawScalper) throw new InvalidOperationException("scalper did not appear on Day 6 for Sentinel.");

            // Day 9 (returnDay for caseEnjoyer = 2 + 7): caseEnjoyerReturning opening scene & glass_shard_shiv
            AdvanceToDay(9);
            foreach (var clutter in shop.FrontCounter.Placed.ToArray()) clutter.Item.Destroy();
            bool sawCaseReturn = false;
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "caseEnjoyerReturning")
                {
                    sawCaseReturn = true;
                    FinishDialogue();
                    shop.TryDismissCustomer(); // triggers CaseOpeningScene
                    FinishDialogue();
                    if (!shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "glass_shard_shiv") &&
                        !shop.Counter.Placed.Any(p => p.Item.Definition.Id.Id == "glass_shard_shiv"))
                        throw new InvalidOperationException("caseEnjoyerReturning did not leave glass_shard_shiv.");
                }
                else
                {
                    FinishDialogue();
                    shop.TryDismissCustomer();
                }
            }
            if (!sawCaseReturn) throw new InvalidOperationException("caseEnjoyerReturning did not appear on Day 9.");

            // Day 13 -> Day 15: foodieTourist -> foodieTouristReturning
            AdvanceToDay(13);
            bool sawFoodie = false;
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "foodieTourist") sawFoodie = true;
                FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawFoodie) throw new InvalidOperationException("foodieTourist did not appear on Day 13.");

            AdvanceToDay(15);
            bool sawFoodieReturn = false;
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "foodieTouristReturning") sawFoodieReturn = true;
                FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (!sawFoodieReturn) throw new InvalidOperationException("foodieTouristReturning did not appear on Day 15.");

            // Nellis storyline is unreachable in REV13 (CheckStoryLineNellis never called) and must remain unscheduled.
            AdvanceToDay(21);
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "nellis1")
                    throw new InvalidOperationException("nellis1 should stay disabled for REV13 parity.");
                FinishDialogue();
                shop.TryDismissCustomer();
            }

            // UL_HITMAN is unreachable in REV13 (omitted from CreatePerks("FACTION_UPPER_LEVEL")) and must remain disabled.
            shop.Player.Reputation.ForFaction(FactionRanks.Upper).ChangeRaw(-200);
            AdvanceToDay(22);
            while (shop.TryCallNextCustomer())
            {
                if (shop.CurrentVisit.Customer.Id == "morningULHitman")
                    throw new InvalidOperationException("morningULHitman should stay disabled for REV13 parity.");
                FinishDialogue();
                shop.TryDismissCustomer();
            }
            if (shop.Ending == "hitman")
                throw new InvalidOperationException("hitman ending should stay disabled for REV13 parity.");
        }
        finally
        {
            run.Unmount();
        }
        Console.WriteLine("Batch tooltip, luxury water, portable purifier feedback, and Category 4 visitor checks passed.");
    }

    private sealed class CustomExpandableTank : ExpandableWaterTank
    {
        public CustomExpandableTank(LiquidPourTarget pour) : base(pour, 10_000_000, 80_000_000) { }
        public override int MaxMicrolitres => 90_000_000;
    }

    private sealed class CustomSocketsSubclass : EquipmentSockets
    {
        public CustomSocketsSubclass(IItemFactory factory, ShapeGrid body, IReadOnlyList<EquipmentSlotSpec> slots)
            : base(factory, body, slots) { }
        protected override bool FitsSlot(SlotStorage slots, int index, IGameItem item) =>
            base.FitsSlot(slots, index, item);
    }

    private static void CheckOpenFrameworkExtensionsBatch5(EventBus bus)
    {
        var registry = new ItemRegistry();
        var reg = new ContentRegistration(registry, bus);
        var modChemId = new ResourceId("batch5", "chemical", "reagent");
        var modJuiceId = new ResourceId("batch5", "chemical", "juice");
        var modRecipeId = new ResourceId("batch5", "chemical_recipe", "fridge_check");
        var finishRecipeId = new ResourceId("batch5", "finishing_recipe", "check_bottle");
        var customTankId = new ResourceId("batch5", "item", "custom_tank");
        var plainAddonCat = new ResourceId("batch5", "category", "addon_cat");
        var customHostId = new ResourceId("batch5", "item", "custom_socket_host");
        var customPartId = new ResourceId("batch5", "item", "custom_category_part");
        var specialYeastId = new ResourceId("batch5", "item", "special_yeast");
        var finishBottleId = new ResourceId("batch5", "item", "finish_bottle");
        var finishProductId = new ResourceId("batch5", "item", "finish_product");
        var batteryId = new ResourceId("batch5", "item", "small_battery");
        var outingDestId = new ResourceId("batch5", "outside_destination", "multi_outing");
        var replaceVisitorId = new ResourceId("batch5", "customer", "replacement_visitor");
        var customerTipId = new ResourceId("batch5", "customer_tooltip_block", "visitor_badge");
        var controlCalTipId = new ResourceId("batch5", "control_tooltip_block", "calendar_card");
        var controlFacTipId = new ResourceId("batch5", "control_tooltip_block", "faucet_info");

        bool sawContainerContext = false, sawFridgeZone = false, sawFinishBottle = false;
        int yeastCommits = 0, enclosureHooks = 0, outingsEntered = 0;

        var ext = new Mod("batch5", plan =>
        {
            plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("addon_cat"));
            plan.OnRegister(BuiltInFlows.Chemicals, w =>
            {
                var reagent = w.RegisterChemical(modChemId, boilingPoint: 80, freezingPoint: -5, density: 1, specificHeatCapacity: 1);
                reagent.ParticleSize = 42;
                reagent.DisappearOnBoiling = true;
                w.RegisterChemical(modJuiceId, density: 1, specificHeatCapacity: 1);
            });
            plan.OnPostRegister(BuiltInFlows.Items, (w, results) =>
            {
                var waterTankDef = (WaterTankDefinition)w.Items.Get(StockItem.Item("water_tank"));
                waterTankDef.MaxMicrolitres = 100_000_000;

                w.Register(new ItemDefinition(customTankId, ShapeGrid.Rectangle(2, 2), b =>
                {
                    var pour = new LiquidPourTarget();
                    var tank = new CustomExpandableTank(pour);
                    b.Add<ILiquidCapacity>(tank);
                    b.Add<IMaterialUpgradeTarget>(tank);
                    b.Add<ILiquidPourTarget>(pour);
                    b.Add<IItemDropTarget>(pour);
                    new LiquidContainer(w.Chemistry, maximumVolume: long.MaxValue).Register(b);
                }) { DefaultUnitValue = 100 });

                var slotSpecs = new[]
                {
                    new EquipmentSlotSpec(EquipmentSocketTypes.Special).WithCategories(plainAddonCat)
                };
                w.Register(new ItemDefinition(customHostId, ShapeGrid.Rectangle(2, 1), b =>
                    b.Add<IItemSockets>(new CustomSocketsSubclass(b.Factory, ShapeGrid.Rectangle(2, 1), slotSpecs))));

                var partDef = new ItemDefinition(customPartId, ShapeGrid.SingleCell, _ => { });
                partDef.AddCategory(w.Categories.Get(plainAddonCat));
                w.Register(partDef);

                w.Register(new ItemDefinition(specialYeastId, ShapeGrid.SingleCell, b =>
                    b.Add<IWineYeast>(new WineYeast(2, onCommit: bottle =>
                    {
                        yeastCommits++;
                        bottle.SetQualityTier(5);
                        bottle.SetScore(9);
                        bottle.SetBaseValue(250);
                    }))));

                w.Register(new ItemDefinition(batteryId, ShapeGrid.SingleCell, b =>
                    b.Add<IItemPower>(new ItemPower(10, 10))));

                w.Register(new ItemDefinition(finishProductId, ShapeGrid.SingleCell, _ => { }));

                w.Register(new ItemDefinition(finishBottleId, ShapeGrid.SingleCell, b =>
                    new LiquidContainer(w.Chemistry, maximumVolume: 100_000).Register(b)));
            });
            plan.OnRegister(BuiltInFlows.ChemicalRecipes, w =>
            {
                var reagent = w.Chemicals.Get(modChemId);
                w.RegisterChemicalRecipe("fridge_check", 0, new[] { reagent }, sample =>
                {
                    if (sample.Container != null) sawContainerContext = true;
                    if (sample.EnvironmentZone.Equals(ThermalZones.FridgeFreeze)) sawFridgeZone = true;
                });
            });
            plan.OnRegister(FinishingRecipe.Definitions, (w, results) =>
            {
                var reagent = w.Chemicals.Get(modChemId);
                var texts = w.Texts.ForSource("batch5");
                var labelText = texts.Bind(finishRecipeId, "name", "Custom");
                var gradeText = texts.Bind(finishRecipeId, "grade", "A");
                w.Register(new FinishingRecipe(finishRecipeId, finishProductId, labelText,
                    10_000, false, reagent, new ShopSpriteReference(ResourceId.Parse("ps::sprite/Items/items_tool/bottle")), ShapeGrid.SingleCell,
                    (liq, baseVal) => new FinishingQuote(gradeText, baseVal))
                {
                    PrepareBatch = ctx =>
                    {
                        if (ctx.Bottle != null && ctx.Bottle.Definition.Id.Equals(finishBottleId)) sawFinishBottle = true;
                        var dose = ctx.WithdrawDose(ctx.Recipe.Volume);
                        return FinishingBatch.Produce(ctx.Recipe.Quote(dose.Contents, ctx.BaseValue), dose.Contents, ctx.Recipe.ActiveIngredient, ctx.Output());
                    }
                });
            });
            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                w.Edit(AgricultureFlows.EnclosureGrowOrMove).RegBefore((ref FunctionCall<AnimalEnclosureMoveContext, ValueTuple> call) =>
                    enclosureHooks++);
            });
            plan.OnRegister(BuiltInFlows.Customers, w =>
            {
                var rep = CustomerDefinition.Invited(replaceVisitorId, "Replacement Visitor", _ => { });
                var hiText = w.Texts.ForSource("batch5").Bind(replaceVisitorId, "hi", "Hi");
                rep.Extend((shop, visit) => visit.Set<IConversation>(new Conversation("hi", _ => new DialogueLine(null, hiText))));
                w.Register(rep);
            });
            plan.OnRegister(BuiltInFlows.OutsideDestinations, w =>
            {
                w.Register(new OutsideDestinationDefinition(outingDestId, "Multi Outing", _ => outingsEntered++));
                w.Edit(w.Shop.OpenTransit).RegAfter((ref FunctionCall<ShopSession, bool> call) =>
                {
                    if (call.Arguments.OutingRestNightsLeft == 0) call.Result = true;
                });
            });
            plan.OnRegister(BuiltInFlows.CustomerTooltipBlocks, w =>
            {
                w.Register(new ProbablyOverhaul.Presentation.CustomerTooltipBlockDefinition(customerTipId, 10, (ctx, writer) =>
                {
                    writer.Add(new ItemInfoEntry("Visit: " + ctx.Visit.Customer.Id));
                    ((ItemInfo)ProbablyOverhaul.Presentation.UI.Row(
                        ProbablyOverhaul.Presentation.UI.Icon(ResourceId.Parse("ps::sprite/Items/items_tool/bottle"), 12, 12),
                        ProbablyOverhaul.Presentation.UI.Text(ctx.IsExpanded ? "expanded" : "compact")))
                        .Write(ItemInfoView.Details, writer);
                }));
            });
            plan.OnPostRegister(BuiltInFlows.ControlTooltipBlocks, w =>
            {
                w.Register(new ProbablyOverhaul.Presentation.ControlTooltipBlockDefinition(controlCalTipId, 200, (ctx, writer) =>
                {
                    if (!ctx.ControlId.Equals(ProbablyOverhaul.Presentation.ShopControls.Calendar)) return;
                    ctx.FollowPointer = true;
                    ctx.PointerOffset = new UnityEngine.Vector2(32, 0);
                    int page = ctx.ScrollDelta > 0 ? 2 : 1;
                    if (ctx.ScrollDelta != 0) ctx.ConsumeScroll();
                    ctx.Version = page;
                    writer.Add(new ItemInfoEntry($"Calendar day {ctx.Shop.Day} page {page}"));
                }));
                w.Register(new ProbablyOverhaul.Presentation.ControlTooltipBlockDefinition(controlFacTipId, 210, (ctx, writer) =>
                {
                    if (!ctx.ControlId.Equals(ProbablyOverhaul.Presentation.ShopControls.Faucet) || ctx.FacilityItem == null) return;
                    writer.Add(new ItemInfoEntry("Facility: " + ctx.FacilityItem.Definition.Id.FullId));
                }));
            });
            plan.OnRegister(BuiltInFlows.MachineSectionTypes, w =>
            {
                w.Register(new MachineSectionType(MachineSectionTypes.Custom("batch5", "catalyst"), isService: true));
            });
            plan.OnRegister(BuiltInFlows.Settings, w =>
            {
                w.RegisterSetting("test_int_slot", 10, new ProbablyOverhaul.Settings.IntSetting
                {
                    Min = 0,
                    Max = 50,
                    HasProgressBarSlider = true,
                    HasTextInput = true,
                    SliderStep = 5
                });
                w.RegisterSetting("test_float_slot", 1.5f, new ProbablyOverhaul.Settings.FloatSetting
                {
                    Min = 0.5f,
                    Max = 4.0f,
                    Step = 0.1f,
                    HasProgressBarSlider = true,
                    HasTextInput = true
                });
            });
        });

        var baseContent = new BaseGameContent();
        reg.Load(new ContentMod[] { baseContent, ext });
        var factory = reg.ItemFactory;
        var chemicals = reg.Chemicals;
        var waterTreatments = reg.Results.Get(BuiltInFlows.WaterTreatments);
        var waterChem = chemicals.Get(new ResourceId("ps", "chemical", "water"));

        // 1. Chemical.ParticleSize fallback
        if (waterTreatments.GetParticleSize(chemicals.Get(modChemId)) != 42)
            throw new InvalidOperationException("WaterTreatmentCatalog did not fall back to Chemical.ParticleSize.");

        // 2. WaterTankDefinition + ExpandableWaterTank subclass + TryExpandLimit + save/load
        using (var tankItem = factory.Create(StockItem.Item("water_tank")))
        {
            var custom = (ExpandableWaterTank)tankItem.Get<ILiquidCapacity>();
            if (custom.MaxMicrolitres != 100_000_000 || !custom.TryExpandLimit(120_000_000, 60_000_000))
                throw new InvalidOperationException("WaterTankDefinition / TryExpandLimit failed.");
            var saved = factory.Save(tankItem);
            using var restored = factory.Restore(saved);
            var rTank = (ExpandableWaterTank)restored.Get<ILiquidCapacity>();
            if (rTank.Microlitres != 60_000_000 || rTank.MaxMicrolitres != 120_000_000)
                throw new InvalidOperationException("Restored WaterTank lost expanded limit or capacity.");
        }
        using (var subTank = factory.Create(customTankId))
            if (((ExpandableWaterTank)subTank.Get<ILiquidCapacity>()).MaxMicrolitres != 90_000_000)
                throw new InvalidOperationException("ExpandableWaterTank subclass MaxMicrolitres override failed.");

        // 3. EquipmentSlotSpec.WithCategories + EquipmentSockets subclass + non-attachment item
        using (var eqHost = factory.Create(customHostId))
        using (var eqPart = factory.Create(customPartId))
        {
            var socket = eqHost.Get<IItemSockets>().Sockets[0];
            if (!socket.CanInstall(eqPart) || !socket.TryInstall(eqPart) || !ReferenceEquals(socket.Installed, eqPart))
                throw new InvalidOperationException("Category-whitelisted EquipmentSlotSpec install failed.");
            ((EquipmentSockets)eqHost.Get<IItemSockets>()).Modifiers(EquipmentRating.Accuracy, out _, out _);
        }

        // 4. LiquidContainer environment context (FridgeFreeze) + ILiquidPhaseEvents (Boil + Freeze)
        var reagentChem = chemicals.Get(modChemId);
        var phaseEvents = new List<LiquidPhaseChangeEvent>();
        using (var fridge = factory.Create(StockItem.Item("fridge")))
        using (var fridgeBat = factory.Create(batteryId))
        using (var flask = factory.Create(finishBottleId))
        {
            var flaskPhase = flask.Get<ILiquidPhaseEvents>();
            flaskPhase.PhaseChanged += (_, ev) => phaseEvents.Add(ev);
            var flaskLiq = flask.Get<ILiquidContainer>();
            var initSample = new GameLiquid(chemicals, 95, new[] { new ChemicalAmount(reagentChem, 20_000) });
            flaskLiq.SetContents(initSample);
            ((LiquidContainer)flaskLiq).ReactToEnd(1); // settles superheated boiling (>80 C) and fires Boil PhaseChanged
            if (!phaseEvents.Any(e => e.Transition == LiquidPhaseTransition.Boil && e.Chemical == reagentChem && e.ConsumedMicrolitres > 0))
                throw new InvalidOperationException("Superheated boiling did not emit ILiquidPhaseEvents.PhaseChanged.");

            var fSlots = fridge.Get<IWorkstationAccess>();
            fSlots.TryPutItem(fridgeBat, 0);
            int freezeIdx = fridge.Get<IRefrigerator>().Zone(RefrigeratorZone.Freeze).Start;
            fSlots.TryPutItem(flask, freezeIdx);
            var scope = new ItemRuntimeContext(bus);
            fridge.Mount(scope);
            for (int i = 0; i < 4; i++) fridge.OnFixedUpdate(1.0);
            if (!sawContainerContext || !sawFridgeZone)
                throw new InvalidOperationException("ChemicalRecipe did not observe LiquidReaction Container and ThermalZones.FridgeFreeze.");
            fridge.Unmount();
        }

        // 5. FinishingContext.Bottle check via ChemicalFinisher
        using (var finisherItem = factory.Create(StockItem.Item("chem_finisher")))
        using (var bottleItem = factory.Create(finishBottleId))
        {
            bottleItem.Get<ILiquidContainer>().SetContents(new GameLiquid(chemicals, 20, new[] { new ChemicalAmount(reagentChem, 20_000) }));
            finisherItem.Get<IWorkstationAccess>().TryPutItem(bottleItem, 0);
            var finisher = finisherItem.Get<IChemicalFinisher>();
            var recipe = finisher.Choices.First(r => r.Id.Equals(finishRecipeId));
            finisher.Select(recipe.Id);
            if (!finisher.TryFinish() || !sawFinishBottle)
                throw new InvalidOperationException("FinishingContext.Bottle was not exposed inside PrepareBatch.");
        }

        // 6. IItemPower partial draw & PowerSupply.TrySupplyAcross
        using (var b1Item = factory.Create(batteryId))
        using (var b2Item = factory.Create(batteryId))
        {
            var b1 = b1Item.Get<IItemPower>();
            var b2 = b2Item.Get<IItemPower>();
            b1.TrySupply(3); b2.TrySupply(5); // 7 and 5 left
            var pool = new[] { b1, b2 };
            if (PowerSupply.TrySupplyAcross(pool, 15) || b1.Available != 7 || b2.Available != 5)
                throw new InvalidOperationException("TrySupplyAcross leaked charge on insufficient total.");
            if (!PowerSupply.TrySupplyAcross(pool, 10) || b1.Available != 0 || b2.Available != 2)
                throw new InvalidOperationException("TrySupplyAcross partial draw across multiple batteries failed.");
        }

        // 7. Wine: IWineYeast.OnFermentationCommit, SetQualityTier/SetScore/SetBaseValue, ulong AgeDays + persistence
        using (var wBottle = factory.Create(StockItem.Item("wine_bottle")))
        using (var wBerry = factory.Create(WineRecipes.Berry))
        using (var wYeast = factory.Create(specialYeastId))
        {
            var wine = wBottle.Get<IWineBottle>();
            wine.TryPutIngredient(wBerry, 0, 0);
            wine.TryPutIngredient(wYeast, 2, 0);
            var ret = new List<IGameItem>();
            if (wine.TryStartFermentation(ret) != WineStartResult.InsufficientLiquid || yeastCommits != 0)
                throw new InvalidOperationException("IWineYeast.OnFermentationCommit fired when fermentation failed to start.");
            wBottle.Get<ILiquidContainer>().SetContents(new GameLiquid(chemicals, 20, new[] { new ChemicalAmount(waterChem, 750_000) }));
            if (wine.TryStartFermentation(ret) != WineStartResult.Started || yeastCommits != 1 || wine.QualityTier != 5 || wine.Score != 9)
                throw new InvalidOperationException("IWineYeast.OnFermentationCommit or wine tier/score update failed.");
            for (int d = 0; d < 4; d++) wine.AdvanceNight();
            wine.AdvanceAge(3_000_000_000UL);
            var savedWine = factory.Save(wBottle);
            using var restoredWine = factory.Restore(savedWine);
            var rw = restoredWine.Get<IWineBottle>();
            if (rw.AgeDays != 3_000_000_002UL || rw.QualityTier != 5 || restoredWine.UnitValue <= 250)
                throw new InvalidOperationException($"Wine ulong AgeDays or QualityTier failed to persist: age={rw.AgeDays}, tier={rw.QualityTier}, val={restoredWine.UnitValue}.");
        }

        // 8. Agriculture: PlantGenome.SetInitialRank, IHarvestBaseComposition.ModifyBaseComposition, ItemHydroponicSeed.SetBaseCrop, EnclosureGrowOrMove
        using (var seedItem = factory.Create(BloomberryContent.SeedId))
        using (var fruitItem = factory.Create(WineRecipes.Berry))
        using (var tankItem = factory.Create(RasRules.RasId))
        using (var fishItem = factory.Create(ResourceId.Parse("ps::item/tilapia")))
        {
            var genome = seedItem.Get<IPlantGeneHost>();
            var traitsCatalog = reg.Results.Get(AgricultureFlows.PlantGenes);
            var fastGrow = traitsCatalog[ResourceId.Parse("ps::plant_gene/fast_grower")];
            genome.SetInitialRank(fastGrow, 2);
            if (!genome.InitialTraits.Any(t => ReferenceEquals(t.Gene, fastGrow) && t.Rank == 2))
                throw new InvalidOperationException("PlantGenome.SetInitialRank failed.");
            var seedComp = (ItemHydroponicSeed)seedItem.Get<IItemHydroponicSeed>();
            seedComp.SetBaseCrop(new HydroponicCrop(WineRecipes.Berry, 12, 4, 50));
            if (seedComp.BaseCrop.GrowthRequired != 12)
                throw new InvalidOperationException("ItemHydroponicSeed.SetBaseCrop failed.");

            var harvestComp = fruitItem.Get<IHarvestBaseComposition>();
            harvestComp.ModifyBaseComposition(g => g.SetAmount(chemicals.Get(modJuiceId), 1234));
            if (fruitItem.Get<IBlendableIngredient>().Composition.GetAmount(chemicals.Get(modJuiceId)) != 1234)
                throw new InvalidOperationException("IHarvestBaseComposition.ModifyBaseComposition did not affect IBlendableIngredient.");

            var enclosure = tankItem.Get<IAquaticHabitat>().Enclosure;
            if (enclosure.TryPlace(fishItem)) enclosure.GrowOrMove(fishItem, fishItem.Get<FishStock>().Stage, 0);
            if (enclosureHooks == 0)
                throw new InvalidOperationException("AgricultureFlows.EnclosureGrowOrMove HandlerSlot did not run.");
        }

        // 9. Shop: GenerateShopCustomers.TryReplace/TryRemoveAt, OpenTransit multi-outing, TryUseOn(IGameItem,IGameItem), ShopKeyInput, UI.Icon, CustomerTooltipBlocks
        var runtime = new ItemRuntimeContext(bus, 50);
        var setup = new NewGameSetup(reg.NewGame, reg.Perks, false);
        if (!setup.TrySelectScenario(ResourceId.Parse("ps::scenario/gunsmith")))
            throw new InvalidOperationException("Failed to select scenario.");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), reg);
        var shop = run.Shop;
        run.Mount(runtime);
        shop.Mount(runtime);
        try
        {
            shop.Events.Subscribe<GenerateShopCustomers>(q =>
            {
                if (q.PendingCount > 0)
                {
                    int before = q.PendingCount;
                    var replacement = new ShopVisit(replaceVisitorId);
                    if (!q.TryReplace(0, replacement, disposeReplaced: true) || q.PendingCount != before || !q[0].Customer.Equals(replaceVisitorId))
                        throw new InvalidOperationException("GenerateShopCustomers.TryReplace failed.");
                    if (before > 1 && !q.TryRemoveAt(1, disposeRemoved: true))
                        throw new InvalidOperationException("GenerateShopCustomers.TryRemoveAt failed.");
                }
            });
            shop.SetShutterOpen(true);
            if (!shop.TryCallNextCustomer() || !shop.CurrentVisit.Customer.Equals(replaceVisitorId))
                throw new InvalidOperationException("Replaced customer did not arrive.");
            var cInfo = ProbablyOverhaul.Presentation.CustomerTooltipBlocks.Build(shop, shop.CurrentVisit,
                modifiers: ItemInfoModifiers.Expand);
            if (cInfo.IsEmpty)
                throw new InvalidOperationException("CustomerTooltipBlocks.Build produced empty info.");
            shop.TryDismissCustomer();
            for (int i = 0; i < 64 && !shop.CanCloseShutter && !shop.ClosedForDay; i++)
            {
                if (shop.CurrentVisit == null) { if (!shop.TryCallNextCustomer()) break; }
                else if (!shop.TryDismissCustomer())
                {
                    if (!shop.Conversation.IsActive) break;
                    if (shop.Conversation.Current.Choices.Count > 0) shop.Conversation.Choose(0);
                    else shop.Conversation.Advance();
                }
            }
            shop.SetShutterOpen(false);

            // Multiple outings same night via OpenTransit override (while respecting tutorial/injury gates)
            shop.Player.Get<StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
            if (!shop.ClosedForDay || !shop.TryTravelTo(outingDestId) || !shop.TryReturnFromOutside() ||
                shop.LastOutingDay != shop.Day ||
                !shop.TryTravelTo(outingDestId) || !shop.TryReturnFromOutside() || outingsEntered != 2)
                throw new InvalidOperationException($"OpenTransit override did not allow multiple outings on the same night: closed={shop.ClosedForDay}, canTransit={shop.CanOpenTransit}, entered={outingsEntered}.");

            // Public CanUseOn / TryUseOn + owned WaterTank material upgrade beyond 50 L
            var tankItem = factory.Create(StockItem.Item("water_tank"));
            var scrap = factory.Create(StockItem.Item("scrap_metal"));
            var expandTank = (ExpandableWaterTank)tankItem.Get<ILiquidCapacity>();
            if (!shop.Storage.PlaceInFirstSpace(tankItem) || !shop.Storage.PlaceInFirstSpace(scrap) ||
                !expandTank.TryExpandLimit(120_000_000, 60_000_000) ||
                tankItem.Get<IMaterialUpgradeTarget>().UseMaterial(scrap, ItemDropPhase.Use) != ItemDropResult.Accept ||
                expandTank.Microlitres != 62_000_000)
                throw new InvalidOperationException("Owned WaterTank upgrade beyond 50 L failed.");

            var scanner = factory.Create(StockItem.Item("aquascan"));
            var flask = factory.Create(finishBottleId);
            flask.Get<ILiquidContainer>().SetContents(new GameLiquid(chemicals, 20, new[] { new ChemicalAmount(waterChem, 10_000) }));
            if (!shop.Counter.PlaceInFirstSpace(scanner) || !shop.Counter.PlaceInFirstSpace(flask) ||
                !shop.CanUseOn(scanner, flask) || !shop.TryUseOn(scanner, flask))
                throw new InvalidOperationException("Public ShopSession.CanUseOn/TryUseOn(IGameItem, IGameItem) failed.");

            // EventBus universal input event dispatch (keyboard, middle mouse button, scroll)
            bool gotKey = false, gotMiddleClick = false, gotScroll = false;
            using var keySub = shop.Events.Subscribe<ShopInputEvent>(e =>
            {
                if (e.Kind == ShopInputKind.KeyDown && e.Key == UnityEngine.KeyCode.F7) { gotKey = true; e.Consume(); }
                else if (e.Kind == ShopInputKind.PointerDown && e.PointerButton == 2 && e.Key == UnityEngine.KeyCode.Mouse2) { gotMiddleClick = true; e.Consume(); }
                else if (e.Kind == ShopInputKind.Scroll && e.ScrollDelta > 0) { gotScroll = true; e.Consume(); }
            });
            var inputEv = new ShopInputEvent(shop);
            inputEv.Reset(UnityEngine.KeyCode.F7, ItemInfoModifiers.None);
            shop.Events.Publish(inputEv);
            if (!gotKey || !inputEv.Consumed)
                throw new InvalidOperationException("ShopInputEvent KeyDown dispatch failed.");
            inputEv.Reset(UnityEngine.KeyCode.Mouse2, ItemInfoModifiers.None);
            shop.Events.Publish(inputEv);
            if (!gotMiddleClick || !inputEv.Consumed)
                throw new InvalidOperationException("ShopInputEvent Mouse2 PointerDown dispatch failed.");
            inputEv.Reset(ShopInputKind.Scroll, scrollDelta: 1f);
            shop.Events.Publish(inputEv);
            if (!gotScroll || !inputEv.Consumed)
                throw new InvalidOperationException("ShopInputEvent Scroll dispatch failed.");

            // ControlTooltipBlocks: scene control hover tooltip (calendar follow-pointer + scroll, facility item lookup)
            var calResult = ProbablyOverhaul.Presentation.ControlTooltipBlocks.Build(shop, ProbablyOverhaul.Presentation.ShopControls.Calendar,
                "Calendar default", scrollDelta: 1f);
            if (calResult.Info.IsEmpty || !calResult.FollowPointer || calResult.PointerOffset != new UnityEngine.Vector2(32, 0) ||
                !calResult.ScrollConsumed || calResult.Version != 2)
                throw new InvalidOperationException("ControlTooltipBlocks.Build failed for calendar control.");
            var faucetResult = ProbablyOverhaul.Presentation.ControlTooltipBlocks.Build(shop, ProbablyOverhaul.Presentation.ShopControls.Faucet, "Tap");
            if (faucetResult.Info.IsEmpty || faucetResult.FollowPointer)
                throw new InvalidOperationException("ControlTooltipBlocks.Build failed for faucet facility control.");

            // MachineSectionTypes & SlotsHandler (physical GridSlotsHandler + virtual non-SlotStorage buffer)
            var sectionTypes = reg.Results.Get(BuiltInFlows.MachineSectionTypes);
            var chemBufferId = MachineSectionTypes.Custom("batch5", "catalyst");
            if (!sectionTypes.TryGet(MachineSectionTypes.PowerId, out _) || !sectionTypes.TryGet(chemBufferId, out var chemType))
                throw new InvalidOperationException("MachineSectionTypes flow did not publish defaults and custom section.");
            using (var blender = factory.Create(StockItem.Item("blender")))
            {
                if (!blender.TryGetSectionLayout(out var secLayout) ||
                    !secLayout.TryGetSection(MachineSectionTypes.Input, out var inputSlice) ||
                    !(inputSlice is GridSlotsHandler) || inputSlice.PhysicalRegion == null ||
                    !secLayout.TryGetSection(MachineSectionTypes.Modules, out _))
                    throw new InvalidOperationException("Blender did not expose IMachineSectionLayout GridSlotsHandler sections.");
                using var berry = factory.Create(StockItem.Item("wine_berry"));
                if (!inputSlice.TryPut(berry) || !inputSlice.Items.Any() ||
                    !inputSlice.TryPull(out var pulledBerry) || !ReferenceEquals(pulledBerry, berry))
                    throw new InvalidOperationException("GridSlotsHandler TryPut/TryPull failed.");
            }
            var virtualBuffer = new VirtualChemicalBufferHandler(chemType, 50_000);
            if (virtualBuffer.PhysicalRegion != null || virtualBuffer.SlotCount != 0)
                throw new InvalidOperationException("Virtual buffer SlotsHandler must not require a physical SlotGrid.");
            if (!virtualBuffer.TryPut(new ChemicalAmount(waterChem, 12_000)) || virtualBuffer.Stored != 12_000)
                throw new InvalidOperationException("Virtual SlotsHandler.TryPut<ChemicalAmount> failed.");
            if (!virtualBuffer.TryPull(5_000, out ChemicalAmount pulledChem) || pulledChem.Amount != 5_000 || virtualBuffer.Stored != 7_000)
                throw new InvalidOperationException("Virtual SlotsHandler.TryPull<int, ChemicalAmount> failed.");
            if (!virtualBuffer.CanPut(flask) || !virtualBuffer.TryPut(flask) || virtualBuffer.Stored != 17_000 ||
                flask.Get<ILiquidContainer>().Contents.Volume != 0)
                throw new InvalidOperationException("Virtual SlotsHandler.TryPut(IGameItem liquid container) failed.");

            // SettingSlot<IntSetting> & SettingSlot<FloatSetting>
            var intSlotSetting = reg.Settings.Get<int>(ResourceId.Parse("batch5::setting/test_int_slot"));
            if (!(intSlotSetting.Slot is ProbablyOverhaul.Settings.SettingSlot<ProbablyOverhaul.Settings.IntSetting> intDesc) ||
                intDesc.Data.Max != 50 || !intDesc.Data.HasProgressBarSlider ||
                !intSlotSetting.TrySetBoxedValue(25) || (int)intSlotSetting.BoxedConfiguredValue != 25 ||
                !intSlotSetting.TryResetToDefault() || intSlotSetting.ConfiguredValue != 10)
                throw new InvalidOperationException("SettingSlot<IntSetting> boxed/reset checks failed.");

            // TooltipPresenters flow & ShopAnchors
            var presenters = reg.Results.Get(BuiltInFlows.TooltipPresenters);
            if (!presenters.TryGet(ProbablyOverhaul.Presentation.ShopTooltipPresenters.Default, out _))
                throw new InvalidOperationException("Default TooltipPresenter was not registered.");
            var glassAnchor = new ProbablyOverhaul.Presentation.SceneAnchorEntry(ProbablyOverhaul.Presentation.ShopAnchors.StoreGlass);
            var vendingAnchor = new ProbablyOverhaul.Presentation.SceneAnchorEntry(ProbablyOverhaul.Presentation.ShopAnchors.VendingMachine);
            var fountainAnchor = new ProbablyOverhaul.Presentation.SceneAnchorEntry(ProbablyOverhaul.Presentation.ShopAnchors.VendingFountain);
            if (!glassAnchor.Id.Equals(ProbablyOverhaul.Presentation.ShopAnchors.StoreGlass) ||
                !vendingAnchor.Id.Equals(ProbablyOverhaul.Presentation.ShopAnchors.VendingMachine) ||
                !fountainAnchor.Id.Equals(ProbablyOverhaul.Presentation.ShopAnchors.VendingFountain))
                throw new InvalidOperationException("SceneAnchorEntry StoreGlass/VendingMachine/VendingFountain failed.");

            using (var hand = factory.Create(StockItem.Item("hand")))
            {
                int handChanges = 0;
                hand.Components.InformationChanged += () => handChanges++;
                var appraisalVal = hand.Get<IAppraisalValue>();
                int nextEstimate = appraisalVal.Estimate + 25;
                appraisalVal.Estimate = nextEstimate;
                if (handChanges != 1 || appraisalVal.Estimate != nextEstimate)
                    throw new InvalidOperationException("IAppraisalValue.Estimate setter did not fire InformationChanged.");
            }
            var visualBuilder = ProbablyOverhaul.Unity.Visuals.ItemVisualBuilder.From(null);
            if (visualBuilder.Build().Layers.Count != 0)
                throw new InvalidOperationException("ItemVisualBuilder.From failed.");
        }
        finally
        {
            run.Unmount();
        }

        Console.WriteLine("Open framework Batch 5 checks passed (tank, sockets, particle fallback, fridge zone, phase events, finisher bottle, multi-battery draw, wine hooks/age64, plant/enclosure hooks, customer queue, multi-outing, TryUseOn, ShopKeyInput, UI.Icon, CustomerTooltipBlocks, ControlTooltipBlocks).");
    }

    private class VirtualChemicalBufferHandler : SlotsHandler,
        ISlotContentSink<ChemicalAmount>, ISlotContentQuerySource<int, ChemicalAmount>
    {
        private readonly int capacity;
        private Chemical storedChemical;
        private int revision;
        public int Stored { get; private set; }
        public override int Revision => revision;

        public VirtualChemicalBufferHandler(MachineSectionType type, int capacity) : base(type) => this.capacity = capacity;

        public bool CanPut(ChemicalAmount content, string side = null) =>
            content.Chemical != null && content.Amount > 0 &&
            (storedChemical == null || ReferenceEquals(storedChemical, content.Chemical)) &&
            Stored + content.Amount <= capacity;

        public bool TryPut(ChemicalAmount content, string side = null)
        {
            if (!CanPut(content, side)) return false;
            storedChemical = content.Chemical;
            Stored += content.Amount;
            revision++;
            return true;
        }

        public bool TryPull(int amount, out ChemicalAmount content, string side = null)
        {
            if (amount <= 0 || storedChemical == null || Stored <= 0) { content = default; return false; }
            int taken = Math.Min(amount, Stored);
            Stored -= taken;
            content = new ChemicalAmount(storedChemical, taken);
            if (Stored == 0) storedChemical = null;
            revision++;
            return true;
        }

        private static bool TryReadSinglePart(ILiquidContainer liquid, out ChemicalAmount part)
        {
            part = default;
            if (liquid == null || liquid.Contents.Volume <= 0) return false;
            var catalog = liquid.Contents.Catalog;
            for (int i = 0; i < catalog.Count; i++)
            {
                var chem = catalog.GetAt(i);
                int amt = liquid.Contents.GetAmount(chem);
                if (amt <= 0) continue;
                if (part.Chemical != null) return false;
                part = new ChemicalAmount(chem, amt);
            }
            return part.Chemical != null;
        }

        public override bool CanPut(IGameItem item, string side = null) =>
            item != null && item.TryGet<ILiquidContainer>(out var liquid) && TryReadSinglePart(liquid, out var part) &&
            CanPut(part, side);

        public override bool TryPut(IGameItem item, string side = null)
        {
            if (item == null || !item.TryGet<ILiquidContainer>(out var liquid) || !TryReadSinglePart(liquid, out var part)) return false;
            if (!TryPut(part, side)) return false;
            liquid.SetAmount(part.Chemical, 0);
            return true;
        }
    }

    private sealed class InfoCollector : IItemInfoWriter
    {
        public readonly List<ItemInfoEntry> Rows = new();
        public void Add(ItemInfoEntry entry) => Rows.Add(entry);
    }

    private sealed class SingleItemUpdateProxy : IRuntimeUpdates
    {
        private readonly IGameItem target;
        public SingleItemUpdateProxy(IGameItem target) => this.target = target;
        public void OnFixedUpdate(double elapsed) => target.OnFixedUpdate(elapsed);
        public void OnUpdate(double elapsed) { }
        public void OnLateUpdate(double elapsed) { }
    }

    private sealed class CapturePrintedQuality : IPrintedProduct, ISharableComponent
    {
        private readonly Action<int> capture;
        public CapturePrintedQuality(Action<int> capture) => this.capture = capture;
        public void FinishPrint(int quality) => capture(quality);
    }
}

sealed class SimpleUnitValue : ItemComponent, IItemUnitValue
{
    private readonly long basis;
    public SimpleUnitValue(long basis) => this.basis = basis;
    public long UnitValue => Owner.Definition.DefaultUnitValue;
}

static class ContextCheckHelper
{
    public static bool ShopOrNull(this in ItemInfoContext ctx, out ShopSession shop)
    {
        shop = ctx.Host as ShopSession;
        return shop != null;
    }
}
