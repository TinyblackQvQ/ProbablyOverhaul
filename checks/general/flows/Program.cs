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
CheckLootTableExtensions(bus);
CheckFinisherExtensions(bus);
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
