using System;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

internal static partial class PrintingContent
{
    private static ResourceId Id(string value) => new(ResourceId.VanillaSource, "item", value);
    internal static void Configure(RegistrationPlan plan, Func<ResourceId,string,string,string,I18n.TextRef> bind = null,
        Unity.Visuals.ISpriteLayerSource sprites = null)
    {
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            foreach (var name in new[] { "material", "basic_material", "junk", "weapon", "melee_weapon", "tool", "firearm", "lowtech", "printer_module", "gun_mod", "makeshift" })
                w.RegisterCategory(name);
            w.RegisterCategory("firearm_frame").ShowInTooltip = false;
        });
        ModuleStatReader.Register<IPrinterModule>(plan, new("ps", "module_stat_reader", "printer"),
            static module => new(module.SpeedPercent, module.EfficiencyPercent, module.QualityPercent), priority: 60);
        ModuleAffixes.Register(plan,bind);
        plan.OnRegister(EquipmentSockets.Layouts, RegisterEquipmentLayouts);
        plan.OnRegister(EquipmentArtwork.Placements, EquipmentArtwork.RegisterVanilla);
        plan.OnRegister(BuiltInFlows.PrintPrograms, RegisterVanillaPrograms);
        plan.OnRegister(BuiltInFlows.Items, (w, results) => UniversalModule.Register(w, results.Get(ModuleAffixes.Definitions)));
        plan.OnRegister(BuiltInFlows.Items, RegisterMaterialsAndModules);
        plan.OnRegister(BuiltInFlows.Items, (w, results) => RegisterEquipment(w, results.Get(EquipmentSockets.Layouts), results.Get(EquipmentArtwork.Placements), results.Get(BuiltInFlows.GunModPlacements), sprites));
        plan.OnRegister(BuiltInFlows.Items, (w, results) => RegisterAttachments(w, results.Get(EquipmentSockets.Layouts), results.Get(EquipmentArtwork.Placements), results.Get(BuiltInFlows.GunModPlacements), sprites));
        plan.OnRegister(BuiltInFlows.Items, w => RegisterChips(w, bind));
        plan.OnRegister(BuiltInFlows.Items, RegisterPrinter);
    }

    private static void RegisterVanillaPrograms(DefinitionWriter<PrintProgramDefinition> writer)
    {
        PrintMaterialSpec Spec(string id, int count) => new(new ResourceId(writer.Source, "item", id), count);
        void Program(string suffix, string target, int count, int price, int work, string sprite, PrintKind kind, bool metal, params PrintMaterialSpec[] materials)
        {
            var def = new PrintProgramDefinition(
                new ResourceId(writer.Source, "print_program", suffix),
                new ResourceId(writer.Source, "item", target),
                new ResourceId(writer.Source, "item", "printer_chip_" + suffix),
                "3D Printer Chip (" + target.Replace('_', ' ') + ")",
                count, price, work, sprite, kind, metal, materials);
            if (suffix == "pistol") def.AttachesShabbyCondition = true;
            writer.Register(def);
        }
        void CncOnlyProgram(string suffix, string target, string displayName, int count, int price, int work, string sprite, params PrintMaterialSpec[] materials)
        {
            var def = new PrintProgramDefinition(
                new ResourceId(writer.Source, "print_program", suffix),
                new ResourceId(writer.Source, "item", target),
                new ResourceId(writer.Source, "item", "printer_chip_" + suffix),
                displayName, count, price, work, sprite, PrintKind.Standard, false, materials)
            { RequiresCnc = true };
            writer.Register(def);
        }

        Program("pistol", "printed_gun", 1, 250, 50, "printer_chip_pistol", PrintKind.Standard, false, Spec("printer_plastic", 2));
        Program("pistol_double", "printed_gun", 2, 400, 60, "printer_chip_pistol", PrintKind.Standard, false, Spec("printer_plastic", 3));
        Program("makeshift_rds", "rds_makeshift", 4, 200, 20, "printer_chip2", PrintKind.Standard, false, Spec("printer_plastic", 1), Spec("common_electronic", 1));
        Program("makeshift_toy_laser", "laser_toy", 4, 200, 20, "printer_chip2", PrintKind.Standard, false, Spec("printer_plastic", 1), Spec("common_electronic", 1));
        Program("internal_springs_improved", "internal_springs_improved", 4, 150, 20, "printer_chip2", PrintKind.Standard, false, Spec("scrap_metal", 2));
        Program("rds", "rds", 2, 300, 24, "printer_chip4", PrintKind.Standard, false, Spec("scrap_metal", 3), Spec("common_electronic", 1));
        Program("laser_sight", "laser", 2, 300, 24, "printer_chip4", PrintKind.Standard, false, Spec("scrap_metal", 2), Spec("common_electronic", 1));
        Program("silencer", "silencer", 2, 300, 24, "printer_chip4", PrintKind.Standard, false, Spec("scrap_metal", 5));
        Program("22_mag", "mag_22", 2, 250, 24, "printer_chip3", PrintKind.Standard, false, Spec("printer_plastic", 1));
        Program("22_mag_ext", "mag_22_ext", 2, 350, 48, "printer_chip3", PrintKind.Standard, false, Spec("printer_plastic", 3));
        Program("22_mag_high", "mag_22_high", 2, 300, 36, "printer_chip3", PrintKind.Standard, false, Spec("printer_plastic", 2));
        Program("10_mag", "mag_10mm", 2, 300, 36, "printer_chip4", PrintKind.Standard, true, Spec("scrap_metal", 3));
        Program("10_mag_ext", "mag_10mm_ext", 1, 400, 60, "printer_chip4", PrintKind.Standard, true, Spec("scrap_metal", 3));
        Program("10_mag_high", "mag_10mm_high", 1, 350, 48, "printer_chip4", PrintKind.Standard, true, Spec("scrap_metal", 2));
        Program("small_bottle", "small_bottled_water", 6, 100, 10, "printer_chip2", PrintKind.Standard, false, Spec("printer_plastic", 1));
        Program("box_cutter", "box_cutter", 3, 150, 34, "printer_chip6", PrintKind.Melee, false, Spec("scrap_metal", 2), Spec("printer_plastic", 1));
        Program("kitchen_knife", "kitchen_knife", 4, 200, 64, "printer_chip6", PrintKind.Melee, false, Spec("scrap_metal", 3), Spec("printer_plastic", 1));
        Program("hatchet", "hatchet", 4, 250, 75, "printer_chip6", PrintKind.Melee, false, Spec("scrap_metal", 4), Spec("printer_plastic", 1));
        Program("kitchen_cleaver", "kitchen_cleaver", 4, 300, 82, "printer_chip6", PrintKind.Melee, false, Spec("scrap_metal", 5), Spec("printer_plastic", 2));
        Program("combat_knife", "combat_knife", 5, 380, 98, "printer_chip6", PrintKind.Melee, true, Spec("metal_ingot", 2));
        Program("combat_machete", "combat_machete", 3, 480, 120, "printer_chip6", PrintKind.Melee, true, Spec("metal_ingot", 3));
        Program("handmade_pistol_frame", "handmade_pistol_frame", 1, 350, 60, "printer_chip_pistol", PrintKind.Frame, true, Spec("metal_ingot", 1));
        Program("heavy_handmade_pistol_frame", "heavy_handmade_pistol_frame", 1, 450, 70, "printer_chip_pistol", PrintKind.Frame, true, Spec("metal_ingot", 1), Spec("scrap_metal", 1));
        Program("stinger_smg_frame", "stinger_smg_frame", 1, 500, 80, "printer_chip_pistol", PrintKind.Frame, true, Spec("metal_ingot", 1), Spec("scrap_metal", 2));
        Program("decker_smg_frame", "decker_smg_frame", 1, 600, 90, "printer_chip_pistol", PrintKind.Frame, true, Spec("metal_ingot", 2), Spec("scrap_metal", 1));
        Program("double_barrel_shotgun", "double_barrel_shotgun", 1, 400, 48, "printer_chip_pistol", PrintKind.Standard, true, Spec("gun_part", 1), Spec("scrap_metal", 3));
        Program("double_barrel_stock", "double_barrel_stock", 3, 150, 24, "printer_chip2", PrintKind.Standard, false, Spec("scrap_metal", 2));
        Program("double_barrel_pistol_grip", "double_barrel_pistol_grip", 3, 150, 24, "printer_chip2", PrintKind.Standard, false, Spec("scrap_metal", 2));
        Program("grip_express", "grip_express", 2, 250, 24, "printer_chip4", PrintKind.Standard, false, Spec("scrap_metal", 1), Spec("printer_plastic", 2));
        Program("scope_compact", "scope_compact", 2, 350, 48, "printer_chip4", PrintKind.Standard, true, Spec("glass_cullet", 1), Spec("scrap_metal", 4));
        CncOnlyProgram("scope_variable", "scope_variable", "3D Printer Chip (x2 1-8x Variable Scope)", 2, 450, 48, "printer_chip4", Spec("glass_cullet", 2), Spec("scrap_metal", 5));
        CncOnlyProgram("sight_ar_reflex", "sight_ar_reflex", "3D Printer Chip (x2 HIVEMIND AR Reflex Sight)", 2, 500, 60, "printer_chip4", Spec("glass_cullet", 1), Spec("common_electronic", 2));
        Program("barrel", "barrel", 2, 350, 48, "printer_chip4", PrintKind.Standard, true, Spec("scrap_metal", 6));
        Program("gun_part", "gun_part", 3, 300, 30, "printer_chip_pistol", PrintKind.Parts, true, Spec("metal_ingot", 1));
    }

    private static void RegisterEquipmentLayouts(EquipmentSocketLayoutWriter w)
    {
        w.DefineVanilla(Id("printed_gun"), l => l
            .SetAnchor(EquipmentSocketKind.Rail, 16, 4)
            .SetAnchor(EquipmentSocketKind.Magazine, -2, -38)
            .SetAnchor(EquipmentSocketKind.Underbarrel, 43, -18)
            .SetAnchor(EquipmentSocketKind.Barrel, 62, -3));
        w.DefineVanilla(Id("handmade_pistol"), l => l
            .SetAnchor(EquipmentSocketKind.Rail, 16, 5)
            .SetAnchor(EquipmentSocketKind.Magazine, 0, -37)
            .SetAnchor(EquipmentSocketKind.Underbarrel, 37, -15)
            .SetAnchor(EquipmentSocketKind.Barrel, 60, -1));
        w.DefineVanilla(Id("heavy_handmade_pistol"), l => l
            .SetAnchor(EquipmentSocketKind.Rail, 16, 4)
            .SetAnchor(EquipmentSocketKind.Magazine, -2, -40)
            .SetAnchor(EquipmentSocketKind.Underbarrel, 42, -19)
            .SetAnchor(EquipmentSocketKind.Barrel, 62, -3));
        w.DefineVanilla(Id("glock_receiver"), l => l
            .SetAnchor(EquipmentSocketKind.Rail, 16, 4)
            .SetAnchor(EquipmentSocketKind.Magazine, -2, -36)
            .SetAnchor(EquipmentSocketKind.Underbarrel, 43, -21)
            .SetAnchor(EquipmentSocketKind.Barrel, 63, -4));
        w.DefineVanilla(Id("smg"), l => l
            .SetAnchor(EquipmentSocketKind.Stock, -40, -3)
            .SetAnchor(EquipmentSocketKind.Rail, 32, 5)
            .SetAnchor(EquipmentSocketKind.Magazine, 40, -27)
            .SetAnchor(EquipmentSocketKind.Underbarrel, 58, -17)
            .SetAnchor(EquipmentSocketKind.Barrel, 109, -6));
        w.DefineVanilla(Id("shotgun"), l => l
            .SetAnchor(EquipmentSocketKind.Stock, -36, -4)
            .SetAnchor(EquipmentSocketKind.Rail, 32, 4)
            .SetAnchor(EquipmentSocketKind.Underbarrel, 45, -18)
            .SetAnchor(EquipmentSocketKind.Barrel, 109, -4));
        w.DefineVanilla(Id("double_barrel_shotgun"));
        w.DefineVanilla(Id("stinger_smg"));
        w.DefineVanilla(Id("decker_smg"));
    }
    private sealed class Part : IAssemblyPart, ISharableComponent { }
    public sealed class PrinterModule : IPrinterModule, ISharableComponent
    {
        public bool Metal { get; }
        public bool Cnc { get; }
        public int ExtraMeleeOutputs { get; }
        public int SpeedPercent { get; }
        public int EfficiencyPercent { get; }
        public int QualityPercent { get; }
        public PrinterModule(bool metal, bool cnc, int extra, int speed, int efficiency, int quality = 0)
        { Metal = metal; Cnc = cnc; ExtraMeleeOutputs = extra; SpeedPercent = speed; EfficiencyPercent = efficiency; QualityPercent = quality; }
    }
    private static ItemDefinition Stock(ItemWriter w, string id, string name, int price, string footprint, string atlas, string sprite, Action<ItemBuilder> build, params string[] categories) =>
        Stock(w, id, name, price, footprint, new ShopSpriteReference(atlas, sprite), build, categories);

    private static ItemDefinition Stock(ItemWriter w, string id, string name, int price, string footprint, ShopSpriteReference art, Action<ItemBuilder> build, params string[] categories) =>
        ShapedStock(w, id, name, price, footprint, art, (b, shape) =>
        {
            b.Add<IItemShape>(new ItemShape(shape));
            build?.Invoke(b);
        }, categories);

    private static ItemDefinition ShapedStock(ItemWriter w, string id, string name, int price, string footprint,
        ShopSpriteReference art, Action<ItemBuilder, ShapeGrid> build, params string[] categories)
    {
        var rows = footprint.Split('/');
        var shape = new ShapeGrid(rows[0].Length, rows.Length, rows.SelectMany(row => row.Select(cell => (byte)(cell - '0'))).ToArray());
        var def = new ItemDefinition(Id(id), b =>
        {
            b.Add<ShopSpriteReference>(art);
            build(b, shape);
        }) { DefaultName = name, DefaultUnitValue = price };
        foreach (var category in categories) def.AddCategory(w.Categories.Get(new ResourceId(w.Source, "category", category)));
        w.Register(def);
        return def;
    }

    private static void RegisterMaterialsAndModules(ItemWriter w)
    {
        const string material = "Items/items_material", module = "Items/items_module";
        Stock(w, "pipe_weapon", "Pipe", 15, "11111/00001", "Items/items_weapons_melee", "pipe", null, "weapon","melee_weapon","makeshift","junk");
        Stock(w, "flux_agent", "Flux Agent", 4, "1", material, "flux_agent", null, "material");
        Stock(w, "nuts_metal", "Metal Nuts", 14, "11/11", "Items/items_construction", "nuts_metal_pile", null, "material");
        Stock(w, "printer_plastic", "Printer Plastic", 12, "11/11", material, "printer_plastic", null, "material", "basic_material", "gunsmith_supply");
        Stock(w, "junk", "Junk", 3, "111/111", material, "scrap_metal_2",
            b => b.Add<IItemTargetTool>(new ReactorRepairMaterial(30, 5)), "material", "basic_material", "junk");
        Stock(w, "scrap_metal", "Scrap Metal", 10, "111/111", material, "scrap_metal",
            b => b.Add<IItemTargetTool>(new ReactorRepairMaterial(60, 0)), "material", "basic_material", "junk");
        var text = w.Texts.ForSource(w.Source);
        var purityTitle = text.Bind(new ResourceId(w.Source, "label", "metal_purity"), "name", "Metal purity");
        var purityGrades = Array.ConvertAll(new[] { "very_low", "low", "fair", "high", "very_high", "perfect" },
            grade => text.Bind(new ResourceId(w.Source, "metal_grade", grade), "name", grade.Replace('_', ' ')));
        Stock(w, "metal_ingot", "Metal Ingot", 50, "111/111", material, "metal_ingot", b =>
        {
            b.Add<IMetalMaterial>(new MetalMaterial());
            b.Add<IItemTargetTool>(new ProbablyOverhaul.Upgrades.UpgradeMaterialTool());
            var value = new IngotValue(purityTitle, purityGrades);
            b.Add<IItemUnitValue>(value);
            b.Add<IItemInfoProvider>(value);
        }, "material");
        Stock(w, "common_electronic", "Common Electronics", 33, "111/111", material, "electronic1",
            b => b.Add<IItemTargetTool>(new ProbablyOverhaul.Upgrades.UpgradeMaterialTool()), "material");
        var part = new Part();
        Stock(w, "gun_part", "Gun Part", 25, "111/111", material, "gun_part", b => b.Add<IAssemblyPart>(part), "material", "gunsmith_supply");
        void AddModule(string id, string name, string sprite, int price, PrinterModule effect, params object[] args) =>
            Stock(w, id, name, price, "1/1/1/1", module, sprite, b => b.Add<IPrinterModule>(effect), "printer_module").WithModuleEffect(w, args);
        AddModule("printer_module_metal", "Metal Printing Module", "long_module1", 300, new PrinterModule(true, false, 0, 0, -50));
        AddModule("printer_module_cnc", "CNC Module", "long_module3", 400, new PrinterModule(false, true, 0, -25, -25));
        AddModule("printer_module_melee_batch", "Melee Batch Module", "long_module2", 250, new PrinterModule(false, false, 1, -50, -50), 1);
    }

    private static void RegisterEquipment(ItemWriter w, EquipmentSocketCatalog layouts, EquipmentArtworkCatalog artCatalog,
        GunModPlacementRegistry placements, Unity.Visuals.ISpriteLayerSource sprites)
    {
        sprites ??= w.Assets.HasHost ? w.Assets : null;
        void Blade(string id, string name, int price, string footprint, params string[] extra)
        {
            var categories = new string[2 + extra.Length];
            categories[0] = "weapon"; categories[1] = "melee_weapon"; extra.CopyTo(categories, 2);
            Stock(w, id, name, price, footprint, StockItem.Art(id), b =>
            {
                var equipment = new MeleeEquipment();
                b.Add<IEquipmentGrade>(equipment); b.Add<IPrintedProduct>(equipment);
                b.Add<IItemTargetTool>(new StockBlade(b.Factory, clearsPlants: id == "hatchet"));
            }, categories);
        }
        Blade("glass_shard_shiv", "Glass Shiv", 8, "111", "makeshift", "junk");
        Blade("box_cutter", "Box Cutter", 28, "1111", "tool", "household_good");
        Blade("kitchen_knife", "Kitchen Knife", 45, "11111", "household_good");
        Blade("kitchen_cleaver", "Meat Cleaver", 65, "11111/00111", "household_good");
        Blade("hatchet", "Hatchet", 55, "1111/0011", "tool");
        Blade("combat_knife", "Combat Knife", 75, "11111");
        Blade("combat_machete", "Combat Machete", 185, "111111111");

        void FrameAndProduct(string id, string name, int framePrice, int price, int repairability, int restriction, IEquipmentMounts mounts, int[] ratings,
            string frameShape = "1111/1111/1100", string gunShape = "1111/1111/1100", string gunDescription = null)
        {
            var product = Id(id);
            var frameDefinition = Stock(w, id + "_frame", name + " Frame", framePrice, frameShape, StockItem.Art(id + "_frame"), b =>
            {
                var frame = new EquipmentFrame(product, b.Factory);
                b.Add<IEquipmentGrade>(frame); b.Add<IPrintedProduct>(frame); b.Add<IItemDropTarget>(frame);
                b.Add<IPrintMaterialRecord>(new PrintMaterialRecord());
            }, "firearm_frame");
            Contraband.Mark(frameDefinition, w.Categories.Get(StockItem.Category("contraband")), restriction);
            var gunStatTexts = EquipmentStatTexts.Bind(w.Texts.ForSource(w.Source));
            var layout = layouts?.GetOrDefault(product);
            var gunAssets = sprites == null ? null : EquipmentArtwork.BindGun(sprites, StockItem.Art(id).Id, layout, artCatalog, placements);
            var equipment = ShapedStock(w, id, name, price, gunShape, StockItem.Art(id), (b, body) =>
            {
                var gun = BuildEquipment(b, body, ratings, repairability, EquipmentGrade.Good, mounts, layout, gunStatTexts, gunAssets, placements);
                b.Add<IFrameProduct>(gun);
            }, "weapon", "firearm", "lowtech");
            if (gunDescription != null) equipment.DefaultDescription = gunDescription;
            Contraband.Mark(equipment, w.Categories.Get(new ResourceId(w.Source, "category", "contraband")), restriction);
        }
        FrameAndProduct("handmade_pistol", "Nestfire Compact", 70, 120, 100, 1, LightPistol, new[] { 20, 15, 30, 65, 50, 30 });
        FrameAndProduct("heavy_handmade_pistol", "Ironcraft 10", 100, 160, 80, 2, HeavyPistol, new[] { 30, 30, 34, 30, 40, 40 });
        FrameAndProduct("stinger_smg", "Stinger SMG", 110, 170, 75, 2, new EquipmentMounts(), new[] { 30, 32, 36, 55, 48, 35 },
            "1111/1111", "0011111/1111111/1100000",
            "A budget SMG chambered in .22 SR with a very high rate of fire. It is a weapon of choice for spray and pray, but it has limited penetration against armored opponents. Its reliability issues make potential buyers think twice before choosing it.");
        FrameAndProduct("decker_smg", "Decker Heavy SMG", 130, 200, 70, 3, new EquipmentMounts(), new[] { 60, 40, 40, 18, 50, 45 },
            "1111/1111", "1111111/1111111/1100000",
            "A respectable SMG chambered in 10mm. It is very similar to the Peacemaker Heavy SMG, with slightly lower performance, but it is a cheaper, lighter and more compact choice.");
    }

    private static void RegisterChips(ItemWriter w, Func<ResourceId, string, string, string, I18n.TextRef> bind)
    {
        const string chip = "Items/items_tool";
        var labels = new ResourceId(w.Source, "tooltip", "print_chip");
        var texts = w.Texts.ForSource(w.Source);
        var fields = new System.Collections.Generic.Dictionary<string, I18n.TextRef>();
        I18n.TextRef Text(string field, string fallback)
        {
            if (!fields.TryGetValue(field, out var result))
                fields[field] = result = bind?.Invoke(labels, field, "printer_" + field, fallback) ?? texts.Bind(labels, field, fallback);
            return result;
        }
        PrintMaterial ResolveMaterial(PrintMaterialSpec spec)
        {
            string fallback = w.Items.TryGet(spec.ItemId, out var matDef) ? matDef.DefaultName : spec.ItemId.Id;
            return new PrintMaterial(spec.ItemId, spec.Count, w.Texts.ForSource(spec.ItemId.Source).Bind(spec.ItemId, "name", fallback), spec.CountedInUses);
        }

        foreach (var programDef in w.Results.Get(BuiltInFlows.PrintPrograms))
        {
            if (w.Items.TryGet(programDef.ChipItemId, out _)) continue;
            var resolved = new PrintMaterial[programDef.Materials.Count];
            for (int i = 0; i < resolved.Length; i++) resolved[i] = ResolveMaterial(programDef.Materials[i]);
            var program = new StockPrintProgram(programDef, Text, resolved);
            var chipDef = new ItemDefinition(programDef.ChipItemId, ShapeGrid.SingleCell, b =>
            {
                b.Add<ShopSpriteReference>(new ShopSpriteReference(chip, programDef.Sprite));
                b.Add<IPrintProgram>(program);
                if (programDef.AttachesShabbyCondition) ShabbyItemCondition.AttachTo(b);
            }) { DefaultName = programDef.ChipName, DefaultUnitValue = programDef.Price };
            w.Register(chipDef);
        }
    }

    private static void RegisterPrinter(ItemWriter w)
    {
        var definitions = w.Items;
        var printerArt = new ShopSpriteReference("Items/items_tool2", "printer_off");
        var definition = new PrinterDefinition(Id("printer"), ShapeGrid.Rectangle(3, 3), (b, def) =>
        {
            ShabbyItemCondition.AttachTo(b);
            var trays = new PrinterTrays(def, b.Factory);
            trays.BindModuleBay(b, PrinterSlots.Modules);
            var processor = new Printer(trays, b.Factory, definitions);
            b.Add<IItemMachine>(trays); b.Add<IWorkstationAccess>(trays); b.Add<IItemContents>(trays); b.AddCheckedProcessor(processor);
            b.Add<IItemInventoryPanel>(new FarmPanel(() => trays.Slots,
                new(FarmPanel.Socket(PrinterSlots.Battery), null, FarmPanel.Battery, FarmPanel.Power),
                new(PrinterSlots.Modules, "mech_printer_label_module"), new(PrinterSlots.Input, "mech_printer_label_input"),
                new(FarmPanel.Socket(PrinterSlots.Chip), "mech_printer_label_chip", new ShopSpriteReference("Items/items_tool", "printer_chip_pistol")),
                new(PrinterSlots.Output, "mech_printer_label_output"),
                new(FarmPanel.Socket(PrinterSlots.Manual), "mech_hydroponic_label_note", FarmPanel.Note, FarmPanel.NoteIcon)));
            b.Add<IMachinePowerDraw>(processor);
            b.Add<IPrintJob>(processor);
            b.Add<IUnplacedItemContents>(processor);
            b.Add<ITurboBoostTarget>(processor); b.Add<IRechargeableMachine>(processor); b.Add<Shop.IItemContextActions>(processor);
            b.Add<ShopSpriteReference>(printerArt);
        }) { DefaultName = "3D Printer", DefaultUnitValue = 350,
            DefaultDescription = "Load power, a chip and its materials. The printer advances overnight or with a boost. Right-click to collect output." };
        definition.AddCategory(w.Categories.Get(ResourceId.Parse("ps::category/container")));
        w.Register(definition);
        w.SetWindowBuilder(definition.Id, ItemInventoryWindow.FromItem);
    }
}
