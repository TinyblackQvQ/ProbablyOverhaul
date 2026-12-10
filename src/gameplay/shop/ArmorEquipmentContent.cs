using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Registers the 5 Republic Titanite armor plates and the Armada EDC plate carrier vest (101-rev2 ArmorItemDirectory).</summary>
public static class ArmorEquipmentContent
{
    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        plan.OnRegister(BuiltInFlows.ArmorDefinitions, static writer =>
        {
            void Plate(string id, string sprite, string name, string desc, long value, int capacity, int eff, int mit, int prot, int res, int acc, int dodge)
            {
                var itemId = StockItem.Item(id);
                writer.Register(new ArmorItemDefinition(new ResourceId(ResourceId.VanillaSource, "armor", id), itemId)
                {
                    DefaultName = name,
                    DefaultDescription = desc,
                    Atlas = "Items/items_armor",
                    BaseSprite = sprite,
                    DamagedSprite = sprite + "_l",
                    VeryDamagedSprite = sprite + "_d",
                    Width = 3,
                    Height = 3,
                    DefaultUnitValue = value,
                    Capacity = capacity,
                    Efficiency = eff,
                    Mitigation = mit,
                    Protection = prot,
                    Resilience = res,
                    AccuracyModifier = acc,
                    DodgeModifier = dodge,
                    IsPlate = true
                });
            }

            Plate("armor_titan10", "titan_armor", "Titanite Serie X Armor Plate",
                "The latest version of the Republic's standard body armor. It provides less protection than the older series, but it is more durable and much cheaper to produce.",
                144, 100, 15, 0, 0, 0, -5, -5);
            Plate("armor_titan10l", "titan_armor10l", "Titanite Serie X (L) Armor Plate",
                "Lightweight variant of the Serie X armor, designed to be light and flexible. Issued to security forces and troops stationed in low-risk areas. Preferred by the Republic's Long Range Reconnaissance Patrol units.",
                120, 80, 10, 0, 0, 0, -2, -2);
            Plate("armor_titan10h", "titan_armor10h", "Titanite Serie X (H) Armor Plate",
                "Heavy variant of the Serie X armor. Designed to be robust and durable, able to withstand the rigors of prolonged combat while providing superior protection. It can be heavy and cumbersome to wear for extended periods.",
                228, 150, 20, 5, 3, 0, -6, -8);
            Plate("armor_titan10s", "titan_armor10s", "Titanite Serie X (S) Armor Plate",
                "Rare variant of the Serie X armor. Issued sparingly to the Republic's special forces. It offers better protection and durability without sacrificing mobility, which made it too expensive to ever mass produce. This armor is devoid of any Republic marking.",
                384, 125, 18, 5, 1, 0, -2, -3);
            Plate("armor_titan9", "titan_armor9", "Titanite Serie IX Armor Plate",
                "An older series of Titanite armor. It provides more protection than the new Serie X but is less durable. Preferred by the Republic's veteran troops over its newer counterpart.",
                180, 65, 30, 0, 3, 0, -6, -6);

            var vestId = StockItem.Item("armor_vest_edc");
            writer.Register(new ArmorItemDefinition(new ResourceId(ResourceId.VanillaSource, "armor", "armor_vest_edc"), vestId)
            {
                DefaultName = "Armada EDC Armor Vest",
                DefaultDescription = "A plate carrier with a slot for one armor plate. Even without any plate, this vest still offers some protection.",
                DefaultFlavor = "Standard issue for security officers across the Republic. The EDC balances comfort and protection, allowing officers and military police to stay mobile enough to chase down a fleeing suspect, with respectable protection against pistol calibers. It has been in service for a long time.",
                Atlas = "Items/items_armor",
                BaseSprite = "armor_vest1",
                Width = 3,
                Height = 4,
                DefaultUnitValue = 150,
                Capacity = 80,
                Efficiency = 8,
                IsCarrier = true
            });
        });

        plan.OnRegister(BuiltInFlows.Items, static writer =>
        {
            var tooltipTexts = new ArmorTooltipTexts(writer.Texts);
            foreach (var entry in writer.Results.Get(BuiltInFlows.ArmorDefinitions))
            {
                if (writer.Items.TryGet(entry.ItemId, out _)) continue;
                var local = entry;
                var art = new ShopSpriteReference(local.Atlas, local.BaseSprite);
                var damageSprites = local.CreateDamageSprites();

                var def = new ItemDefinition(local.ItemId, ShapeGrid.Rectangle(local.Width, local.Height), b =>
                {
                    b.Add<ShopSpriteReference>(art);
                    var condition = new ArmorCondition(
                        tooltipTexts,
                        local.Capacity,
                        local.Efficiency,
                        local.Mitigation,
                        local.Protection,
                        local.Resilience,
                        local.AccuracyModifier,
                        local.DodgeModifier,
                        local.ShowInTooltip);
                    b.Add<IArmorCondition>(condition);
                    b.Add<IItemInfoProvider>(condition);
                    b.Add<IItemUnitValue>(condition);
                    if (damageSprites != null)
                        b.Add<IItemSpriteVariant>(new FarmArtwork(item => item.TryGet<IArmorCondition>(out var armor)
                            ? damageSprites.Resolve(armor.Remaining, armor.Capacity)
                            : damageSprites.Normal));
                    if (local.IsPlate) b.Add<IArmorPlate>(ArmorPlateMarker.Instance);
                    if (local.IsCarrier)
                    {
                        var carrier = new ArmorPlateCarrier(b.Factory);
                        b.Add<IArmorCarrier>(carrier);
                        b.Add<IItemSocket>(carrier);
                        b.Add<IItemContents>(carrier);
                        b.Add<Trading.ITradeContents>(carrier);
                        b.Add<ISocketStorage>(carrier);
                        b.Add<IItemStorageAccess>(carrier);
                        b.Add<IItemInventoryPanel>(carrier);
                    }
                })
                {
                    DefaultName = local.DefaultName,
                    DefaultUnitValue = local.DefaultUnitValue,
                    DefaultDescription = local.DefaultDescription
                };
                if (local.Categories != null)
                {
                    for (int i = 0; i < local.Categories.Length; i++)
                        if (writer.Categories.TryGet(StockItem.Category(local.Categories[i]), out var cat))
                            def.AddCategory(cat);
                }
                writer.Register(def);
                if (local.IsCarrier)
                {
                    var plateLabel = tooltipTexts.PlateLabel;
                    writer.SetWindowBuilder(local.ItemId, item =>
                    {
                        var panel = item.Get<IItemInventoryPanel>();
                        return new ItemInventoryWindow(panel, null,
                            key => key == ArmorPlateCarrier.DefaultSectionTitleKey ? plateLabel.Value : key,
                            c => c.SectionRow(MachineSection.Inventory(panel, 0)),
                            sectionFrames: true);
                    });
                }
            }
        });
    }
}
