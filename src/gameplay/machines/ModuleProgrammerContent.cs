using System;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Presentation.WindowUI;

namespace ProbablyOverhaul.Machines;

/// <summary>Registers standard and hypertech Module Programmer definitions and items (101-rev2).</summary>
public static class ModuleProgrammerContent
{
    public static readonly ResourceId StandardItemId = StockItem.Item("module_programmer");
    public static readonly ResourceId HypertechItemId = StockItem.Item("module_programmer_hypertech");
    private static readonly ShopSpriteReference EmptyModule = new("Items/items_module", "module_white");

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        plan.OnRegister(BuiltInFlows.ModuleProgrammerDefinitions, static writer =>
        {
            writer.Register(new ModuleProgrammerDefinition(ModuleProgrammerDefinition.StandardId, StandardItemId)
            {
                DefaultName = "Module Programmer",
                DefaultDescription = "A tool that rewrites the traits of a module. Each rewrite replaces one trait with a random other one. Recharges over time.",
                BodyShape = ShapeGrid.Rectangle(3, 3),
                BaseUnitValue = 500,
                IsHypertech = false,
                RewriteCost = 24,
                BaseNightlyRate = 24,
                MaxCharges = 6,
                BaseSprite = "module_programmer_bot",
                TopSprite = "module_programmer_top",
                SlotCenterY = 22.5f,
                AttachShabbyCondition = true
            });
            writer.Register(new ModuleProgrammerDefinition(ModuleProgrammerDefinition.HypertechId, HypertechItemId)
            {
                DefaultName = "Hypertech Module Programmer",
                DefaultDescription = "A Module Programmer that banks its charges without limit. It gains a charge every night from its Energy Cell. Each rewrite replaces one trait of a module with a random other one.",
                BodyShape = ShapeGrid.Rectangle(4, 3),
                BaseUnitValue = 18000,
                IsHypertech = true,
                RewriteCost = 24,
                BaseNightlyRate = 24,
                UpgradeRateIncrement = 24,
                MaxCharges = int.MaxValue,
                BaseSprite = "hyper_module_programmer_box",
                TopSprite = "hyper_module_programmer_top",
                SlotCenterY = 23f,
                AttachShabbyCondition = false
            });
        });

        plan.OnRegister(BuiltInFlows.Items, static writer =>
        {
            var texts = new ModuleProgrammerTexts(writer.Texts.ForSource(StandardItemId.Source), StandardItemId);
            var definitions = writer.Results.Get(BuiltInFlows.ModuleProgrammerDefinitions);
            var affixes = writer.Results.Get(ModuleAffixes.Definitions);
            var toolCat = writer.Categories.Get(StockItem.Category("tool"));
            var containerCat = writer.Categories.Get(StockItem.Category("container"));

            foreach (var config in definitions)
            {
                if (writer.Items.TryGet(config.ItemId, out _)) continue;
                var localConfig = config;
                var art = new ShopSpriteReference(localConfig.Atlas, localConfig.BaseSprite);
                var def = new WorkstationDefinition(localConfig.ItemId, localConfig.BodyShape, (b, d) =>
                {
                    if (localConfig.AttachShabbyCondition) ShabbyItemCondition.AttachTo(b);
                    var machine = new ModuleProgrammer(d, localConfig, b.Factory, affixes, texts);
                    var panel = FarmPanel.Create(() => machine.Slots, () => machine,
                        new FarmPanel.Section(FarmPanel.Socket(ModuleProgrammer.BatterySlot), null, FarmPanel.Battery, FarmPanel.Power, MachineSectionTypes.Power),
                        new FarmPanel.Section(FarmPanel.Socket(ModuleProgrammer.ModuleSlot), "mech_module_programmer_label_module", EmptyModule, sectionType: MachineSectionTypes.Modules));
                    b.Add<ShopSpriteReference>(art);
                    b.Add<ModuleProgrammer>(machine);
                    b.Add<IModuleProgrammer>(machine);
                    b.Add<IItemMachine>(machine);
                    b.Add<IWorkstationAccess>(machine);
                    b.Add<IItemContents>(machine);
                    b.Add<ISocketStorage>(machine);
                    b.Add<IItemDropTarget>(machine);
                    b.Add<IItemDropSource>(machine);
                    b.Add<IItemTargetTool>(machine);
                    b.Add<IMachinePowerDraw>(machine);
                    b.Add<IRechargeableMachine>(machine);
                    b.Add<IItemProcessor>(machine);
                    b.Add<IItemCommands>(machine);
                    b.Add<IItemInventoryPanel>(panel);
                    b.Add<IMachineSectionLayout>(panel);
                })
                {
                    DefaultName = localConfig.DefaultName,
                    DefaultUnitValue = localConfig.BaseUnitValue,
                    DefaultDescription = localConfig.DefaultDescription
                };
                def.AddCategory(toolCat);
                def.AddCategory(containerCat);
                writer.Register(def);
                writer.SetWindowBuilder(localConfig.ItemId, BuildWindow);
            }
        });
    }

    private static ItemWindowContent BuildWindow(IGameItem item)
    {
        var panel = (IMachineInventoryPanel)item.Get<IItemInventoryPanel>();
        var machine = item.Get<ModuleProgrammer>();
        WindowChanges changed = (mount, refresh) =>
        {
            item.Components.InformationChanged += refresh;
            mount.OnClose(() => item.Components.InformationChanged -= refresh);
        };
        var trait1 = new WindowValue<string>(() => machine.FormatTraitLine(0), changed);
        var trait2 = new WindowValue<string>(() => machine.FormatTraitLine(1), changed);
        var charge = new WindowValue<string>(() => machine.FormatChargeSummary(), changed);
        var control = machine.IsHypertech
            ? new MachineSection(
                c => Column(4,
                    ReactiveText(trait1, static (_, s) => s, size: 6),
                    ReactiveText(trait2, static (_, s) => s, size: 6),
                    c.CommandButtons(),
                    ReactiveText(charge, static (_, s) => s, size: 6),
                    ReactiveText(new WindowValue<string>(() => machine.FormatRateSummary(), changed), static (_, s) => s, size: 6)),
                machine.TitleKey, inset: false)
            : new MachineSection(
                c => Column(4,
                    ReactiveText(trait1, static (_, s) => s, size: 6),
                    ReactiveText(trait2, static (_, s) => s, size: 6),
                    c.CommandButtons(),
                    ProgressBar(new WindowValue<float>(() => machine.MaxEnergy > 0 ? Math.Clamp((float)machine.Energy / machine.MaxEnergy, 0f, 1f) : 0f, changed), 70),
                    ReactiveText(charge, static (_, s) => s, size: 6)),
                machine.TitleKey, inset: false);

        return new ItemInventoryWindow(panel, machine, null,
            controls => controls.SectionRow(
                MachineSection.Inventory(panel, 0),
                MachineSection.Inventory(panel, 1),
                control),
            sectionFrames: true);
    }
}
