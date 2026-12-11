using System;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Recycling;

/// <summary>Registers U24 material compactors + 6 compacted stacks, U25 glass cullet + bottle chips + recycler, and U27 deconstructor.</summary>
public static class RecyclingContent
{
    public static ResourceId ScrapCompactorId { get; } = StockItem.Item("scrap_compactor");
    public static ResourceId PartsOrganizerId { get; } = StockItem.Item("parts_organizer");
    public static ResourceId WireSpoolerId { get; } = StockItem.Item("wire_spooler");

    public static ResourceId CompactedScrapMetalId { get; } = StockItem.Item("compacted_scrap_metal");
    public static ResourceId ElectronicTrayId { get; } = StockItem.Item("common_electronic_tray");
    public static ResourceId WireSpoolId { get; } = StockItem.Item("wire_spool");
    public static ResourceId CompactedJunkId { get; } = StockItem.Item("compacted_junk");
    public static ResourceId ScrewBoxId { get; } = StockItem.Item("screw_box");
    public static ResourceId FilamentSpoolId { get; } = StockItem.Item("filament_spool");

    public static ResourceId GlassCulletId { get; } = StockItem.Item("glass_cullet");
    public static ResourceId BeerBottleChipId { get; } = StockItem.Item("printer_chip_empty_beer_bottle");
    public static ResourceId WineBottleChipId { get; } = StockItem.Item("printer_chip_wine_bottle");
    public static ResourceId RecyclerId { get; } = StockItem.Item("recycler");
    public static ResourceId DeconstructorId { get; } = StockItem.Item("deconstructor");

    public static ResourceId RecyclerManualId { get; } = new(ResourceId.VanillaSource, "machine_manual", "recycler");
    public static ResourceId DeconstructorManualId { get; } = new(ResourceId.VanillaSource, "machine_manual", "deconstructor");

    public static IReadOnlyList<ResourceId> CompactorToolIds { get; } = Array.AsReadOnly(new[]
    {
        ScrapCompactorId,
        PartsOrganizerId,
        WireSpoolerId
    });

    public static IReadOnlyList<ResourceId> GlassChipIds { get; } = Array.AsReadOnly(new[]
    {
        BeerBottleChipId,
        WineBottleChipId
    });

    public static int CompactorToolValue => 300;
    public static int GlassCulletValue => 15;
    public static int RecyclerValue => 225;
    public static int DeconstructorValue => 1000;

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        plan.OnRegister(BuiltInFlows.MaterialCompactorKinds, static w =>
        {
            void Add(string key, string tool, string toolSprite, string material, long value,
                string compacted, string compactedSprite, bool canAddByHand, bool usableOnTargets, int order,
                params string[] extraCategories)
            {
                var extras = extraCategories.Length == 0
                    ? Array.Empty<ResourceId>()
                    : Array.ConvertAll(extraCategories, StockItem.Category);
                w.Register(new MaterialCompactorKindDefinition(
                    new ResourceId(ResourceId.VanillaSource, "material_compactor_kind", key),
                    StockItem.Item(tool), toolSprite,
                    StockItem.Item(material), value,
                    StockItem.Item(compacted), compactedSprite,
                    MaterialCompactorKindDefinition.DefaultMaxStack,
                    canAddByHand, usableOnTargets, MaterialCompactorKindDefinition.DefaultAtlas, order, extras));
            }

            Add("scrap_metal", "scrap_compactor", "scrap_compactor", "scrap_metal", 10,
                "compacted_scrap_metal", "compacted_scrap_metal", canAddByHand: false, usableOnTargets: true, order: 10);
            Add("common_electronic", "parts_organizer", "part_organizer", "common_electronic", 33,
                "common_electronic_tray", "common_electronic_tray", canAddByHand: true, usableOnTargets: true, order: 20);
            Add("wire", "wire_spooler", "wire_spooler", "wire", 16,
                "wire_spool", "wire_spool", canAddByHand: true, usableOnTargets: false, order: 30);
            Add("junk", "scrap_compactor", "scrap_compactor", "junk", 3,
                "compacted_junk", "compacted_junk", canAddByHand: false, usableOnTargets: true, order: 40);
            Add("nuts_metal", "parts_organizer", "part_organizer", "nuts_metal", 14,
                "screw_box", "screw_box", canAddByHand: true, usableOnTargets: false, order: 50);
            Add("printer_plastic", "wire_spooler", "wire_spooler", "printer_plastic", 12,
                "filament_spool", "fillament_spool", canAddByHand: true, usableOnTargets: false, order: 60,
                "gunsmith_supply");
        });

        plan.OnRegister(BuiltInFlows.RecycleRecipes, static w =>
        {
            var shardId = StockItem.Item("glass_shard");
            var shivId = StockItem.Item("glass_shard_shiv");
            var junkId = StockItem.Item("junk");
            w.Register(new RecycleRecipeDefinition(
                new ResourceId(ResourceId.VanillaSource, "recycle_recipe", "glass_shard"),
                item => item.Definition.Id.Equals(shardId) || item.Definition.Id.Equals(shivId),
                new[] { new RecycleYieldSpec(GlassCulletId, 10, 15) },
                order: 10));
            w.Register(new RecycleRecipeDefinition(
                new ResourceId(ResourceId.VanillaSource, "recycle_recipe", "junk"),
                item => item.Definition.Id.Equals(junkId),
                new[]
                {
                    new RecycleYieldSpec(StockItem.Item("scrap_metal"), 26, 78),
                    new RecycleYieldSpec(StockItem.Item("printer_plastic"), 18, 54),
                    new RecycleYieldSpec(GlassCulletId, 8, 24)
                },
                order: 20));
        });

        plan.OnRegister(BuiltInFlows.RecycleRecoveryRules, static w =>
        {
            void Rule(string key, string input, string output, int progress, bool reloadOnly = false) =>
                w.Register(new RecycleRecoveryRuleDefinition(
                    new ResourceId(ResourceId.VanillaSource, "recycle_recovery_rule", key),
                    StockItem.Item(input), StockItem.Item(output), progress, reloadOnly));

            Rule("scrap_metal", "scrap_metal", "scrap_metal", 100);
            Rule("printer_plastic", "printer_plastic", "printer_plastic", 100);
            Rule("glass_cullet", "glass_cullet", "glass_cullet", 100);
            Rule("common_electronic", "common_electronic", "common_electronic", 100);
            Rule("metal_ingot", "metal_ingot", "scrap_metal", 150, reloadOnly: true);
        });

        plan.OnRegister(BuiltInFlows.MachineManuals, static w =>
        {
            var texts = w.Texts.ForSource(ResourceId.VanillaSource);
            w.Register(new MachineManualDefinition(
                RecyclerManualId,
                RecyclerId,
                texts.Bind(RecyclerManualId, "title", "Recycler Instructions"),
                texts.Bind(RecyclerManualId, "flavor", "[Module Impact]: \n  Efficiency: Power Consumption\n  Performance: Items Recycled per Night\n  Quality: Material Yield"),
                texts.Bind(RecyclerManualId, "description", "This machine breaks items down into basic materials, and gives back part of what they were made of. Insert Junk, Glass Shards, empty bottles, ammunition or 3D printed items. Small items can take several to make one material. Requires a power source with enough energy. This is an overnight process. This machine can be improved with Modules.")));
            w.Register(new MachineManualDefinition(
                DeconstructorManualId,
                DeconstructorId,
                texts.Bind(DeconstructorManualId, "title", "Deconstructor Instructions"),
                texts.Bind(DeconstructorManualId, "flavor", "[Module Impact]: \n  Efficiency: Power Consumption\n  Performance: Parts Deconstructed per Night\n  Quality: Basic Material Yield"),
                texts.Bind(DeconstructorManualId, "description", "Works overnight when power and a Ruined Machine are provided. It takes the machines in its input apart one part at a time, without setting off any anti-tamper device. It automatically defeats keycard locks and extracts stuck modules.")));
        });

        plan.OnRegister(BuiltInFlows.PrintPrograms, static w =>
        {
            var cullet = new PrintMaterialSpec(GlassCulletId, 1);
            w.Register(new PrintProgramDefinition(
                new ResourceId(ResourceId.VanillaSource, "print_program", "empty_beer_bottle"),
                StockItem.Item("empty_beer_bottle"),
                BeerBottleChipId,
                "3D Printer Chip (x7 Empty Beer Bottle)",
                count: 7, price: 40, work: 16, sprite: "printer_chip7",
                kind: PrintKind.Standard, requiresMetal: false, cullet));
            w.Register(new PrintProgramDefinition(
                new ResourceId(ResourceId.VanillaSource, "print_program", "wine_bottle"),
                StockItem.Item("wine_bottle"),
                WineBottleChipId,
                "3D Printer Chip (x3 Wine Bottle)",
                count: 3, price: 60, work: 24, sprite: "printer_chip7",
                kind: PrintKind.Standard, requiresMetal: false, cullet));
        });

        plan.OnRegister(BuiltInFlows.Items, (w, results) =>
        {
            var compactors = results.Get(BuiltInFlows.MaterialCompactorKinds);
            var manuals = results.Get(BuiltInFlows.MachineManuals);
            var recyclerCatalog = new RecyclerCatalog(
                w.Items,
                w.Registration.ItemFactory,
                results.Get(BuiltInFlows.PrintPrograms),
                results.Get(BuiltInFlows.RecycleRecipes),
                results.Get(BuiltInFlows.RecycleRecoveryRules));
            var texts = w.Texts.ForSource(ResourceId.VanillaSource);

            // Glass cullet
            StockItem.Define(w, "glass_cullet", "Glass Cullet", GlassCulletValue,
                "Items/items_material", "glass_cullet", 2, 2, null, "material", "basic_material")
                .DefaultDescription = "A 3D printer material for printing glass bottles.";

            // Compacted material stacks (all 3x3, cap 20, value tracked cumulatively on CompactedMaterialStack)
            RegisterCompactedStacks(w, texts, compactors);

            // Unpowered 3x3 compactor tools with 6x3 interior grid
            RegisterCompactorTools(w, texts, compactors);

            // Recycler (3x3, value 225)
            var recyclerDef = new WorkstationDefinition(RecyclerId, ShapeGrid.Rectangle(3, 3), (b, d) =>
            {
                var machine = new RecyclerMachine(d, b.Factory, w.Items, recyclerCatalog);
                machine.Bind(b,
                    new FarmPanel.Section(FarmPanel.Socket(RecyclerMachine.BatterySlot), null, FarmPanel.Battery, FarmPanel.Power),
                    new FarmPanel.Section(ProcessingWorkstation.Modules, "mech_furnace_label_module"),
                    new FarmPanel.Section(RecyclerMachine.Input, "mech_furnace_label_input"),
                    new FarmPanel.Section(RecyclerMachine.Output, "mech_furnace_label_output"),
                    new FarmPanel.Section(FarmPanel.Socket(RecyclerMachine.ManualSlot), "mech_hydroponic_label_note", FarmPanel.Note, FarmPanel.NoteIcon));
                b.Add<IRecyclerMachine>(machine);
                b.Add<IUnplacedItemContents>(machine.RemainingBuffer);
            })
            {
                DefaultDescription = "Works overnight to break the items in its input down into basic materials."
            };
            ProcessingWorkstation.Register(w, recyclerDef, "Recycler", RecyclerValue, "Items/items_tool2", "recycler");
            if (manuals.TryGet(RecyclerManualId, out var recyclerManual))
                MachineInstructions.BindTo(recyclerDef, recyclerManual);

            // Deconstructor (3x4, value 1000)
            var deconstructorDef = new WorkstationDefinition(DeconstructorId, ShapeGrid.Rectangle(3, 4), (b, d) =>
            {
                var machine = new DeconstructorMachine(d, b.Factory, compactors);
                machine.Bind(b,
                    new FarmPanel.Section(FarmPanel.Socket(DeconstructorMachine.BatterySlot), null, FarmPanel.Battery, FarmPanel.Power),
                    new FarmPanel.Section(ProcessingWorkstation.Modules, "mech_furnace_label_module"),
                    new FarmPanel.Section(DeconstructorMachine.Input, "mech_furnace_label_input"),
                    new FarmPanel.Section(DeconstructorMachine.Output, "mech_furnace_label_output"),
                    new FarmPanel.Section(FarmPanel.Socket(DeconstructorMachine.ManualSlot), "mech_hydroponic_label_note", FarmPanel.Note, FarmPanel.NoteIcon));
                b.Add<IDeconstructorMachine>(machine);
                b.Add<IUnplacedItemContents>(machine.RemainingBuffer);
            })
            {
                DefaultDescription = "Works overnight to take apart Ruined Machines. It can safely disable anti-tamper devices and keycard locks, and extract stuck modules."
            };
            ProcessingWorkstation.Register(w, deconstructorDef, "Deconstructor", DeconstructorValue, MaterialCompactorKindDefinition.DefaultAtlas, "deconstructor");
            if (manuals.TryGet(DeconstructorManualId, out var deconstructorManual))
                MachineInstructions.BindTo(deconstructorDef, deconstructorManual);
        });

        plan.OnPostRegister(BuiltInFlows.Items, static w =>
        {
            var compactors = w.Results.Get(BuiltInFlows.MaterialCompactorKinds);
            var extended = new HashSet<ResourceId>();
            foreach (var kind in compactors.Kinds)
            {
                if (!kind.CanAddByHand || !extended.Add(kind.MaterialId)) continue;
                if (!w.Items.TryGet(kind.MaterialId, out var matDef)) continue;
                matDef.Extend(b =>
                {
                    if (!b.TryGet<IItemTargetTool>(out _))
                        b.Add<IItemTargetTool>(new UpgradeMaterialTool());
                });
            }
        });
    }

    private static void RegisterCompactedStacks(ItemWriter w, TextCatalog texts, MaterialCompactorCatalog compactors)
    {
        var materialCategory = w.Categories.Get(StockItem.Category("material"));
        foreach (var kind in compactors.Kinds)
        {
            if (kind.CompactedId.Source != ResourceId.VanillaSource) continue;
            var captured = kind;
            var sprite = new ShopSpriteReference(captured.Atlas, captured.CompactedSprite);
            var materialName = texts.Bind(captured.MaterialId, "name", FallbackMaterialName(captured.MaterialId.Id));
            var def = new ItemDefinition(captured.CompactedId, ShapeGrid.Rectangle(MaterialCompactorKindDefinition.CompactedSide, MaterialCompactorKindDefinition.CompactedSide), b =>
            {
                var stack = new CompactedMaterialStack(captured, b.Factory, materialName);
                b.Add<ShopSpriteReference>(sprite);
                b.Add<CompactedMaterialStack>(stack);
                b.Add<IMaterialUnitSource>(stack);
                b.Add<IWritableMaterialStack>(stack);
                b.Add<IItemUnitValue>(stack);
                b.Add<IItemDropTarget>(stack);
                b.Add<IMaterialUpgradeTarget>(stack);
                b.Add<IPlayerItemUse>(stack);
                if (captured.UsableOnTargets) b.Add<IItemTargetTool>(stack);
            })
            {
                DefaultName = FallbackCompactedName(captured.CompactedId.Id),
                DefaultDescription = FallbackCompactedDesc(captured.CompactedId.Id),
                DefaultUnitValue = captured.MaterialBaseValue
            };
            def.AddCategory(materialCategory);
            for (int i = 0; i < captured.ExtraCompactedCategories.Count; i++)
                def.AddCategory(w.Categories.Get(captured.ExtraCompactedCategories[i]));
            w.Register(def);
        }
    }

    private static void RegisterCompactorTools(ItemWriter w, TextCatalog texts, MaterialCompactorCatalog compactors)
    {
        var toolCategory = w.Categories.Get(StockItem.Category("tool"));
        var specs = new (ResourceId ToolId, string Name, string DescTemplate, string ScavengeMaterialId, string OutingTool,
            Func<WorkstationDefinition, IItemFactory, IReadOnlyList<MaterialCompactorKindDefinition>, TextRef, MaterialCompactorTool> Create)[]
        {
            (ScrapCompactorId, "Scrap Compactor", "Use it on {0} or {1} to press it into a block of up to {2}. Use it on a block to merge it into the one stored inside.", "scrap_metal", "welder",
                static (d, f, kinds, name) => new ScrapCompactor(d, f, kinds, name)),
            (PartsOrganizerId, "Parts Organizer", "Use it on {0} or {1} to sort them into a tray or box of up to {2}. Use it on a tray or box to merge it into the one stored inside.", "nuts_metal", "screwdriver",
                static (d, f, kinds, name) => new PartsOrganizer(d, f, kinds, name)),
            (WireSpoolerId, "Wire Spooler", "Use it on {0} or {1} to wind it onto a spool of up to {2}. Use it on a spool to merge it into the one stored inside.", "wire", "wire_cutter",
                static (d, f, kinds, name) => new WireSpooler(d, f, kinds, name))
        };

        for (int i = 0; i < specs.Length; i++)
        {
            var spec = specs[i];
            if (!compactors.TryGetByTool(spec.ToolId, out var toolKinds) || toolKinds.Count == 0) continue;
            var primary = toolKinds[0];
            var secondary = toolKinds.Count > 1 ? toolKinds[1] : primary;
            var sprite = new ShopSpriteReference(primary.Atlas, primary.ToolSprite);
            var scavengeName = texts.Bind(StockItem.Item(spec.ScavengeMaterialId), "name", FallbackMaterialName(spec.ScavengeMaterialId));
            var outingKind = new ResourceId(ResourceId.VanillaSource, "outing_tool", spec.OutingTool);
            bool isSpooler = spec.ToolId.Equals(WireSpoolerId);
            string firstLabel = FallbackMaterialName(primary.MaterialId.Id);
            string secondLabel = FallbackMaterialName(secondary.MaterialId.Id);
            var firstNameRef = texts.Bind(primary.MaterialId, "name", firstLabel);
            var secondNameRef = texts.Bind(secondary.MaterialId, "name", secondLabel);
            var descTemplateRef = texts.Bind(spec.ToolId, "description_template", spec.DescTemplate);
            int maxStack = primary.MaxStack;

            var def = new WorkstationDefinition(spec.ToolId, ShapeGrid.Rectangle(3, 3), (b, d) =>
            {
                var tool = spec.Create(d, b.Factory, toolKinds, scavengeName);
                var panel = FarmPanel.Create(() => tool.InteriorStorage, () => tool,
                    new FarmPanel.Section(MaterialCompactorTool.Interior, "mech_cassette_player_label_storage"));
                b.Add<ShopSpriteReference>(sprite);
                b.Add<IItemMachine>(tool);
                b.Add<IWorkstationAccess>(tool);
                b.Add<IItemContents>(tool);
                b.Add<IMaterialCompactor>(tool);
                b.Add<ISalvageYieldAbsorber>(tool);
                b.Add<IItemTargetTool>(tool);
                b.Add<IItemInventoryPanel>(panel);
                b.Add<IMachineSectionLayout>(panel);
                b.Add<OutingTool>(new OutingTool(outingKind));
                if (isSpooler) b.Add<IPlayerItemUse>(new WireSpoolerModeToggle(tool));
            })
            {
                DefaultName = spec.Name,
                DescriptionSource = _ => descTemplateRef.Format(firstNameRef.Value, secondNameRef.Value, maxStack),
                DefaultUnitValue = CompactorToolValue
            };
            def.AddCategory(toolCategory);
            w.Register(def);
            w.SetWindowBuilder(spec.ToolId, ItemInventoryWindow.FromItem);
        }
    }

    private static string FallbackMaterialName(string id) => id switch
    {
        "scrap_metal" => "Scrap Metal",
        "common_electronic" => "Common Electronics",
        "junk" => "Junk",
        "nuts_metal" => "Metal Nuts",
        "printer_plastic" => "Printer Plastic",
        "wire" => "Wire",
        _ => id
    };

    private static string FallbackCompactedName(string id) => id switch
    {
        "compacted_scrap_metal" => "Compacted Scrap Metal",
        "common_electronic_tray" => "Electronic Parts Tray (Common)",
        "compacted_junk" => "Compacted Junk",
        "screw_box" => "Screw Box",
        "filament_spool" => "Filament Spool",
        _ => "Wire Spool"
    };

    private static string FallbackCompactedDesc(string id) => id switch
    {
        "compacted_scrap_metal" => "Scrap metal pressed into a block.",
        "common_electronic_tray" => "Common electronic parts sorted into a tray.",
        "compacted_junk" => "Junk pressed into a block.",
        "screw_box" => "Metal screws sorted into a box.",
        "filament_spool" => "3D printing filament wound onto a spool.",
        _ => "Electrical wire wound onto a spool."
    };
}
