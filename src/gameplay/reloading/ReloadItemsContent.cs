using System;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Reloading;

/// <summary>Registers the Ammo Reloading Press, reloading components (extending gun_powder), and all 18 reloading print chips.</summary>
public static class ReloadItemsContent
{
    public const string Atlas = "Items/items_reload";
    public static readonly ResourceId AmmoPressId = StockItem.Item("ammo_press");
    public static readonly int[] IngotUnitsPercent = { 70, 80, 100, 120, 140, 225 };

    public static void Register(RegistrationPlan plan, Unity.Visuals.ISpriteLayerSource sprites = null)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        plan.OnRegister(BuiltInFlows.PrintPrograms, RegisterPrintPrograms);
        plan.OnRegister(BuiltInFlows.Items, writer => RegisterItems(writer, sprites));
        plan.OnPostRegister(BuiltInFlows.Items, static writer =>
        {
            var powder = new ReloadComponent(ReloadComponentKind.Powder, 0, BlackPowderContent.GunpowderFullValue, isSingle: false);
            writer.Items.Get(BlackPowderContent.GunpowderId).Extend(b =>
            {
                b.Add<IReloadComponent>(powder);
                ShabbyItemCondition.AttachWrappingValue(b);
            });
        });
    }

    private static void RegisterPrintPrograms(DefinitionWriter<PrintProgramDefinition> writer)
    {
        void Chip(string id, string name, string targetId, int units, int price, int progress,
            bool requiresMetal, bool requiresCnc, bool ingotScaled, bool shabby,
            params (string Item, int Count, bool InUses)[] materials)
        {
            var specs = new PrintMaterialSpec[materials.Length];
            for (int i = 0; i < materials.Length; i++)
                specs[i] = new PrintMaterialSpec(StockItem.Item(materials[i].Item), materials[i].Count, materials[i].InUses);
            var def = new PrintProgramDefinition(
                new ResourceId(ResourceId.VanillaSource, "print_program", id),
                StockItem.Item(targetId),
                StockItem.Item(id),
                name,
                units,
                price,
                progress,
                "printer_chip8",
                PrintKind.Standard,
                requiresMetal,
                specs)
            {
                RequiresCnc = requiresCnc,
                OutputInUses = true,
                IngotUnitsPercent = ingotScaled ? (int[])IngotUnitsPercent.Clone() : null,
                AttachesShabbyCondition = shabby
            };
            writer.Register(def);
        }

        Chip("printer_chip_projectile_22_nl", "3D Printer Chip (x80 .22 SR Non-Lethal Projectiles)", "projectile_22_nl", 80, 150, 24, false, false, false, true, ("printer_plastic", 1, false));
        Chip("printer_chip_projectile_10_nl", "3D Printer Chip (x40 10mm Non-Lethal Projectiles)", "projectile_10_nl", 40, 150, 24, false, false, false, false, ("printer_plastic", 1, false));
        Chip("printer_chip_projectile_22", "3D Printer Chip (x30 .22 SR Projectiles)", "projectile_22", 30, 200, 24, true, false, false, false, ("scrap_metal", 2, false));
        Chip("printer_chip_projectile_10", "3D Printer Chip (x18 10mm Projectiles)", "projectile_10", 18, 250, 24, true, false, false, false, ("scrap_metal", 3, false));
        Chip("printer_chip_projectile_22_ap", "3D Printer Chip (.22 SR AP Projectiles)", "projectile_22_ap", 20, 250, 18, true, true, true, false, ("metal_ingot", 1, false));
        Chip("printer_chip_projectile_10_ap", "3D Printer Chip (10mm AP Projectiles)", "projectile_10_ap", 14, 300, 18, true, true, true, false, ("metal_ingot", 1, false));
        Chip("printer_chip_casing_22", "3D Printer Chip (x15 .22 SR Brass Casings)", "casing_box_22", 15, 150, 24, false, false, false, true, ("scrap_metal", 3, false));
        Chip("printer_chip_casing_10", "3D Printer Chip (x14 10mm Brass Casings)", "casing_box_10", 14, 200, 24, false, false, false, false, ("scrap_metal", 4, false));
        Chip("printer_chip_projectile_12_nl", "3D Printer Chip (x28 12 Gauge Non-Lethal Projectiles)", "projectile_12_nl", 28, 150, 24, false, false, false, false, ("printer_plastic", 1, false));
        Chip("printer_chip_projectile_12", "3D Printer Chip (x16 12 Gauge Projectiles)", "projectile_12", 16, 300, 24, true, false, false, false, ("scrap_metal", 2, false));
        Chip("printer_chip_projectile_12_ap", "3D Printer Chip (12 Gauge Flechettes)", "projectile_12_ap", 16, 350, 18, true, true, true, false, ("metal_ingot", 1, false));
        Chip("printer_chip_casing_12", "3D Printer Chip (x16 12 Gauge Hulls)", "casing_box_12", 16, 250, 24, false, false, false, false, ("scrap_metal", 3, false), ("printer_plastic", 2, false));
        Chip("printer_chip_primer", "3D Printer Chip (x100 Primers)", "primer", 100, 200, 48, false, false, false, false, ("scrap_metal", 1, false), ("gun_powder", 30, true));
        Chip("printer_chip_casing_25", "3D Printer Chip (25mm Cartridge Cases)", "casing_box_25", 6, 250, 24, true, false, true, false, ("metal_ingot", 1, false));
        Chip("printer_chip_projectile_25_nl", "3D Printer Chip (25mm Less-Than-Lethal Projectiles)", "projectile_25_nl", 7, 250, 24, true, false, true, false, ("metal_ingot", 1, false), ("printer_plastic", 1, false));
        Chip("printer_chip_projectile_25", "3D Printer Chip (25mm High Explosive Projectiles)", "projectile_25", 4, 300, 24, true, false, true, false, ("metal_ingot", 1, false), ("scrap_metal", 1, false), ("gun_powder", 24, true));
        Chip("printer_chip_projectile_25_ap", "3D Printer Chip (25mm AP Projectiles)", "projectile_25_ap", 4, 350, 24, true, false, true, false, ("metal_ingot", 1, false), ("scrap_metal", 2, false), ("gun_powder", 12, true));
        Chip("printer_chip_projectile_25_ab", "3D Printer Chip (25mm High Explosive Airburst Projectiles)", "projectile_25_ab", 4, 400, 18, true, true, true, false, ("metal_ingot", 1, false), ("scrap_metal", 1, false), ("gun_powder", 32, true), ("common_electronic", 1, false));
    }

    private static void RegisterItems(ItemWriter writer, Unity.Visuals.ISpriteLayerSource sprites)
    {
        var securitySupply = writer.Categories.Get(BlackPowderContent.SecuritySupplyCategory);
        var junk = writer.Categories.Get(StockItem.Category("junk"));
        var contraband = writer.Categories.Get(StockItem.Category("contraband"));

        ItemDefinition Component(string id, string name, string sprite, int width, int height, long fullValue,
            int maxUses, ReloadComponent component, bool junkType = false, int restriction = 0, bool shabby = false)
        {
            var art = new ShopSpriteReference(Atlas, sprite);
            var def = new ItemDefinition(StockItem.Item(id), ShapeGrid.Rectangle(width, height), b =>
            {
                b.Add<IReloadComponent>(component);
                if (component is IReloadProjectile proj) b.Add<IReloadProjectile>(proj);
                if (component is IUsedCasing used) b.Add<IUsedCasing>(used);
                if (!component.IsSingle)
                {
                    UseCountComponent.Attach(b, Math.Max(1, maxUses), Math.Max(1, maxUses),
                        transferable: true, destroyOnEmpty: true,
                        valueCalculator: (uses, max) => UseCountComponent.ProportionalValue(fullValue, uses, max));
                }
                if (shabby) ShabbyItemCondition.AttachWrappingValue(b);
            })
            {
                DefaultName = name,
                DefaultUnitValue = fullValue
            };
            art.Bind(def);
            def.AddCategory(junkType ? junk : securitySupply);
            if (restriction > 0) Contraband.Mark(def, contraband, restriction);
            writer.Register(def);
            return def;
        }

        Component("primer", "Primers", "primer", 3, 2, 50, 50,
            new ReloadComponent(ReloadComponentKind.Primer, 0, 50), shabby: true);
        CasingBoxArtwork.Bind(Component("casing_box_22", ".22 SR Brass Casings", "casing_box", 4, 3, 80, 20,
            new ReloadComponent(ReloadComponentKind.Casing, 22, 80), shabby: true), sprites, "casing_label_22", "casing_content_22_");
        CasingBoxArtwork.Bind(Component("casing_box_10", "10mm Brass Casings", "casing_box", 4, 3, 110, 20,
            new ReloadComponent(ReloadComponentKind.Casing, 10, 110)), sprites, "casing_label10", "casing_content_");
        CasingBoxArtwork.Bind(Component("casing_box_12", "12 Gauge Hulls", "casing_box", 4, 3, 120, 20,
            new ReloadComponent(ReloadComponentKind.Casing, 12, 120)), sprites, "casing_label12", "casing_content_12_");
        Component("casing_box_25", "25mm Cartridge Case", "items_reload_0", 1, 3, 13, 1,
            new ReloadComponent(ReloadComponentKind.Casing, 25, 13, isSingle: true));

        Component("used_casing_22", "Used .22 SR Casings", "used_casing_22", 2, 2, 16, 10,
            new UsedCasingComponent(22, 16, StockItem.Item("casing_box_22"), 5), junkType: true);
        Component("used_casing_10", "Used 10mm Casings", "used_casing_10", 2, 2, 22, 10,
            new UsedCasingComponent(10, 22, StockItem.Item("casing_box_10"), 8), junkType: true);

        void Projectile(string id, string name, string sprite, int caliber, long value, string ammoId,
            int work, int powderUses, int restriction = 0, bool shabby = false) =>
            Component(id, name, sprite, 2, 2, value, 20,
                new ReloadProjectileComponent(caliber, value, StockItem.Item(ammoId), work, powderUses, requiresPrimer: true, isSingle: false),
                restriction: restriction, shabby: shabby);

        Projectile("projectile_22", ".22 SR Projectiles", "projectile_22_n", 22, 40, "small_pistol_ammo", 20, 2);
        Projectile("projectile_22_ap", ".22 SR Projectiles (AP)", "projectile_22_ap", 22, 100, "small_pistol_ammo_p", 26, 2, restriction: 1);
        Projectile("projectile_22_nl", ".22 SR Projectiles (Non-Lethal)", "projectile_22_nl", 22, 10, "small_pistol_ammo_nl", 14, 2, shabby: true);
        Projectile("projectile_10", "10mm Projectiles", "projectile_n_10", 10, 80, "heavy_pistol_ammo", 30, 3);
        Projectile("projectile_10_ap", "10mm Projectiles (AP)", "projectile_10_ap", 10, 140, "heavy_pistol_ammo_p", 36, 3, restriction: 1);
        Projectile("projectile_10_nl", "10mm Projectiles (Non-Lethal)", "projectile_10_nl", 10, 20, "heavy_pistol_ammo_nl", 24, 3);
        Projectile("projectile_12", "12 Gauge Projectiles", "projectile_12_n", 12, 80, "shotgun_ammo", 40, 4);
        Projectile("projectile_12_ap", "12 Gauge Projectiles (Flechettes)", "projectile_12_ap", 12, 130, "shotgun_ammo_p", 46, 4, restriction: 1);
        Projectile("projectile_12_nl", "12 Gauge Projectiles (Non-Lethal)", "projectile_12_nl", 12, 30, "shotgun_ammo_nl", 34, 4);

        void Projectile25(string id, string name, string sprite, long value, string ammoId, int work, int restriction) =>
            Component(id, name, sprite, 1, 1, value, 1,
                new ReloadProjectileComponent(25, value, StockItem.Item(ammoId), work, powderUses: 4, requiresPrimer: false, isSingle: true),
                restriction: restriction);

        Projectile25("projectile_25_nl", "25mm Projectile (Less-Than-Lethal)", "grenade_projectile_nl", 13, "grenade_ammo_nl", 60, 0);
        Projectile25("projectile_25", "25mm Projectile (High Explosive)", "grenade_projectile_n", 31, "grenade_ammo", 80, 1);
        Projectile25("projectile_25_ap", "25mm Projectile (AP)", "grenade_projectile_ap", 29, "grenade_ammo_p", 100, 2);
        Projectile25("projectile_25_ab", "25mm Projectile (High Explosive Airburst)", "grenade_projectile_ab", 43, "grenade_ammo_s", 120, 2);

        RegisterAmmoPress(writer);
    }

    private static void RegisterAmmoPress(ItemWriter writer)
    {
        var items = writer.Items;
        var recipes = writer.Results.Get(BuiltInFlows.ReloadRecipes);
        var art = new ShopSpriteReference(Atlas, "ammo_press");
        var pressDef = new AmmoPressDefinition(AmmoPressId, ShapeGrid.Rectangle(3, 4), (b, def) =>
        {
            var typedDef = (AmmoPressDefinition)def;
            var trays = new AmmoPressTrays(typedDef, b.Factory);
            var machine = new AmmoPressMachine(trays, typedDef, b.Factory, items, recipes);
            b.Add<IItemMachine>(trays);
            b.Add<IWorkstationAccess>(trays);
            b.Add<IItemContents>(trays);
            b.Add<IAmmoPress>(machine);
            b.AddCheckedProcessor(machine);
            b.Add<IMachinePowerDraw>(machine);
            b.Add<ITurboBoostTarget>(machine);
            b.Add<IRechargeableMachine>(machine);
            b.Add<IMaterialUpgradeTarget>(machine);
            ShabbyItemCondition.AttachTo(b, () => machine.UnitValue);
            b.Add<IItemInfoProvider>(machine);
            b.Add<IItemInventoryPanel>(new FarmPanel(() => trays.Slots,
                new FarmPanel.Section(FarmPanel.Socket(AmmoPressSlots.Battery), null, FarmPanel.Battery, FarmPanel.Power),
                new FarmPanel.Section(AmmoPressSlots.Projectile, "mech_ammo_press_label_projectile"),
                new FarmPanel.Section(AmmoPressSlots.Powder, "mech_ammo_press_label_powder"),
                new FarmPanel.Section(AmmoPressSlots.Casing, "mech_ammo_press_label_casing"),
                new FarmPanel.Section(AmmoPressSlots.Primer, "mech_ammo_press_label_primer"),
                new FarmPanel.Section(AmmoPressSlots.Output, "mech_furnace_label_output"),
                new FarmPanel.Section(AmmoPressSlots.CleanInput, "mech_ammo_press_label_clean_input"),
                new FarmPanel.Section(AmmoPressSlots.CleanOutput, "mech_ammo_press_label_clean_output")));
            b.Add<ShopSpriteReference>(art);
        })
        {
            DefaultName = "Ammo Reloading Press",
            DefaultDescription = "Works overnight to assemble ammunition from projectiles, casings, gunpowder and primers. Also cleans used casings.",
            DefaultUnitValue = 150
        };
        pressDef.AddCategory(writer.Categories.Get(StockItem.Category("machine")));
        pressDef.AddCategory(writer.Categories.Get(StockItem.Category("container")));
        writer.Register(pressDef);
        writer.SetWindowBuilder(pressDef.Id, AmmoPressWindowBuilder.Instance);
    }
}
