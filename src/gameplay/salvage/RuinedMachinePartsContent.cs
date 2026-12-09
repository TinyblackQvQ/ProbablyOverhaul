using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Salvage;

/// <summary>Registers Ruined Machine tiers, the eight fixed puzzle parts, machine items, and the Junker Neon Sign.</summary>
public static class RuinedMachinePartsContent
{
    public static readonly ResourceId SmallId = StockItem.Item("ruined_machine_small");
    public static readonly ResourceId MediumId = StockItem.Item("ruined_machine_medium");
    public static readonly ResourceId LargeId = StockItem.Item("ruined_machine_large");
    public static readonly ResourceId SignId = StockItem.Item("sign_ruined_machine");
    public static readonly ResourceId ScavengerCustomerId = new(ResourceId.VanillaSource, "customer", "rm_scav");

    private sealed class JunkerSignVisitor : IDisplayVisitor, ISharableComponent
    {
        public ResourceId Customer => ScavengerCustomerId;
        public int Chance(ShopSession shop) => RuinedMachineNetworkContent.SignVisitorChance;
    }

    private sealed class RuinedMachineWindow : IItemWindow, ISharableComponent
    {
        public static readonly RuinedMachineWindow Instance = new();

        public ItemWindowContent Build(IGameItem item)
        {
            if (item.TryGet<IRuinedMachine>(out var machine))
            {
                var shop = SalvageContent.ShopHolder(item)?.Session;
                if (shop == null || !shop.IsCustomerStock(item))
                    machine.EnsurePopulated();
            }
            return ItemInventoryWindow.FromItem(item);
        }
    }

    public static void Register(RegistrationPlan plan, Unity.Visuals.ISpriteLayerSource sprites = null)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        plan.OnRegister(BuiltInFlows.RuinedMachineTiers, static writer =>
        {
            writer.Register(new RuinedMachineTierDefinition(
                new ResourceId(ResourceId.VanillaSource, "ruined_machine_tier", "small"),
                size: 0, SmallId, gridWidth: 9, gridHeight: 7, cacheWidth: 2,
                baseValue: 150, findChance: 3f, ShapeGrid.Rectangle(3, 2),
                new[] { "ruined_machine_small" }, "mech_rm_size_small", "Small"));
            writer.Register(new RuinedMachineTierDefinition(
                new ResourceId(ResourceId.VanillaSource, "ruined_machine_tier", "medium"),
                size: 1, MediumId, gridWidth: 10, gridHeight: 8, cacheWidth: 3,
                baseValue: 300, findChance: 1f, ShapeGrid.Rectangle(3, 3),
                new[] { "ruined_machine_medium1", "ruined_machine_medium2" }, "mech_rm_size_medium", "Medium"));
            writer.Register(new RuinedMachineTierDefinition(
                new ResourceId(ResourceId.VanillaSource, "ruined_machine_tier", "large"),
                size: 2, LargeId, gridWidth: 11, gridHeight: 9, cacheWidth: 4,
                baseValue: 500, findChance: 0.5f, ShapeGrid.Rectangle(3, 4),
                new[] { "ruined_machine_large" }, "mech_rm_size_large", "Large"));
        });

        plan.OnRegister(BuiltInFlows.Items, writer => RegisterItems(writer, sprites));
    }

    private static void RegisterItems(ItemWriter writer, Unity.Visuals.ISpriteLayerSource sprites)
    {
        ItemDefinition Part(string id, string name, string sprite, int width, int height, Action<ItemBuilder> setup)
        {
            var def = new ItemDefinition(StockItem.Item(id), b =>
            {
                b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(width, height)));
                b.Add<ShopSpriteReference>(new ShopSpriteReference(RuinedMachineLocks.ComponentAtlas, sprite));
                setup(b);
            }) { DefaultName = name, DefaultUnitValue = 0 };
            writer.Register(def);
            return def;
        }

        void AttachBasePart(ItemBuilder b, RuinedMachinePart part)
        {
            b.Add<IPuzzleGridComponent>(part);
            b.Add<IItemSpriteVariant>(part);
            b.Add<IItemInfoProvider>(part);
            b.Add<ISalvageTarget>(part);
            b.Add<IItemStateComponent>(part);
        }

        Part("rm_screw_set", "Screw (Set)", "rm_screw_set", 1, 1,
            b => AttachBasePart(b, new RuinedMachinePart(RuinedPartKind.Screw, b.Factory, "rm_screw_set", "rm_screw_base")));
        Part("rm_access_panel", "Access Panel", "rm_access_panel", 3, 3, b =>
        {
            var panel = new RuinedAccessPanel(b.Factory, "rm_access_panel", "rm_access_panel_base");
            AttachBasePart(b, panel);
            b.Add<IPlayerItemUse>(panel);
        });
        Part("rm_access_panel_small", "Access Panel", "rm_access_panel_small", 2, 2, b =>
        {
            var panel = new RuinedAccessPanel(b.Factory, "rm_access_panel_small", "rm_access_panel_base_small");
            AttachBasePart(b, panel);
            b.Add<IPlayerItemUse>(panel);
        });
        Part("rm_card_swiper", "Card Swiper", "rm_card_swiper_lock", 1, 2, b =>
        {
            ItemDropTarget.For(b);
            var swiper = new RuinedCardSwiper(b.Factory, RuinedMachineLocks.Engineering);
            AttachBasePart(b, swiper);
            b.Add<IPuzzleCardSwiper>(swiper);
        });
        var wireDef = Part("rm_wire_set", "Wire (Set)", "rm_wire_horizontal", 1, 1,
            b => AttachBasePart(b, new RuinedMachinePart(RuinedPartKind.Wire, b.Factory, "rm_wire_horizontal")));
        RuinedWireArtwork.Bind(wireDef, sprites);
        Part("rm_structural_panel", "Structural Panel", "rm_structural_panel", 3, 2,
            b => AttachBasePart(b, new RuinedMachinePart(RuinedPartKind.StructuralPanel, b.Factory, "rm_structural_panel")));
        Part("rm_reinforced_panel", "Reinforced Panel", "rm_reinforced_panel", 1, 1,
            b => AttachBasePart(b, new RuinedMachinePart(RuinedPartKind.ReinforcedPanel, b.Factory, "rm_reinforced_panel")));
        Part("rm_anti_tamper_powered", "Anti-Tamper Device", "rm_anti_tamper_disarmed", 3, 2, b =>
        {
            var hazard = new RuinedAntiTamper(b.Factory);
            AttachBasePart(b, hazard);
            b.Add<IPuzzleHazard>(hazard);
        });

        StockItem.Define(writer, "sign_ruined_machine", "Junker Neon Sign", 100,
            "Items/items_sign", "junker_sign", 3, 3, b =>
            {
                ShabbyItemCondition.AttachTo(b);
                b.Add<IDisplayVisitor>(new JunkerSignVisitor());
            }, "protected_property");

        var tiers = writer.Results.Get(BuiltInFlows.RuinedMachineTiers);
        var layouts = writer.Results.Get(BuiltInFlows.RuinedMachineLayouts);
        var items = writer.Items;
        var containerCategory = writer.Categories.Get(StockItem.Category("container"));
        foreach (var tier in tiers)
            RegisterMachineTier(writer, tier, items, layouts, containerCategory);
    }

    /// <summary>Registers a concrete Ruined Machine item for any stock or external <see cref="RuinedMachineTierDefinition"/>.</summary>
    public static void RegisterMachineTier(
        ItemWriter writer,
        RuinedMachineTierDefinition tier,
        IItemRegistry items,
        PublishedDefinitions<RuinedMachineLayoutDefinition> layouts,
        ItemCategoryDefinition containerCategory = null)
    {
        if (writer.Items.TryGet(tier.ItemId, out _)) return;
        string desc = tier.Size switch
        {
            2 => "A large wrecked machine. Two live circuits inside; strip it slowly.",
            1 => "A medium wrecked machine. More to strip out of it, and more guarding it.",
            _ => "A small wrecked machine. Open it up and strip it for parts, carefully."
        };
        var def = new WorkstationDefinition(tier.ItemId, tier.BodyShape, (b, machineDef) =>
        {
            var trays = new RuinedMachineTrays(machineDef, b.Factory, tier);
            var state = new RuinedMachineState(tier, trays, b.Factory, items, layouts);
            b.Add<IItemMachine>(trays);
            b.Add<IWorkstationAccess>(trays);
            b.Add<IItemContents>(trays);
            b.Add<IRuinedMachine>(state);
            b.Add<IItemUnitValue>(state);
            b.Add<IItemSpriteVariant>(state);
            b.Add<IItemInfoProvider>(state);
            b.Add<ISalvageTarget>(state);
            b.Add<IItemStateComponent>(state);
            b.Add<IItemWindow>(RuinedMachineWindow.Instance);
            b.Add<ShopSpriteReference>(new ShopSpriteReference(RuinedMachineLocks.ComponentAtlas, tier.Sprites[0]));
            b.Add<IItemInventoryPanel>(new FarmPanel(() => trays.Slots,
                new FarmPanel.Section(trays.External, "ui_rm_section_external"),
                new FarmPanel.Section(trays.Internal, "ui_rm_section_internal"),
                new FarmPanel.Section(trays.Cache, "ui_rm_section_cache")));
        })
        {
            DefaultName = $"Ruined Machine ({tier.DefaultSizeLabel})",
            DefaultDescription = desc,
            DefaultUnitValue = tier.BaseValue
        };
        if (containerCategory != null) def.AddCategory(containerCategory);
        if (writer.Categories.TryGet(StockItem.Category("nestable_device"), out var nestable)) def.AddCategory(nestable);
        writer.Register(def);
        writer.SetWindowBuilder(def.Id, RuinedMachineWindow.Instance.Build);
    }
}
