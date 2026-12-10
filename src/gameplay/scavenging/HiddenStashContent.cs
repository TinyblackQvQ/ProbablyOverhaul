using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Scavenging;

/// <summary>Registers the dumping ground hidden stash policy, item, locked window gate, and per-shop host state (101-rev2).</summary>
public static class HiddenStashContent
{
    public static readonly ResourceId ItemId = StockItem.Item("dumping_ground_stash");
    public static int ExteriorWidth { get; } = 6;
    public static int ExteriorHeight { get; } = 3;
    public static int InteriorWidth { get; } = 8;
    public static int InteriorHeight { get; } = 8;

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        HiddenStashTexts sharedTexts = null;

        plan.OnRegister(BuiltInFlows.HiddenStashPolicies, static writer =>
            writer.Register(new HiddenStashPolicyDefinition(HiddenStashPolicyDefinition.DefaultId)));

        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            var texts = new HiddenStashTexts(writer.Texts.ForSource(ItemId.Source), ItemId);
            sharedTexts = texts;
            var policies = writer.Results.Get(BuiltInFlows.HiddenStashPolicies);
            policies.TryGet(HiddenStashPolicyDefinition.DefaultId, out var defaultPolicy);
            int baseRepairs = defaultPolicy?.RepairScrapNeeded ?? 4;
            var admits = ContainerNesting.ForSmugglerBay(writer.Categories);
            var art = new ShopSpriteReference("Items/items_ship", "dumping_ground_stash");

            var def = new ItemDefinition(ItemId, ShapeGrid.Rectangle(ExteriorWidth, ExteriorHeight), b =>
            {
                b.Add<ShopSpriteReference>(art);
                var container = new HiddenStashContainer(
                    b.Factory,
                    InteriorWidth,
                    InteriorHeight,
                    item => admits(item),
                    baseRepairs,
                    texts,
                    defaultPolicy == null ? null : (shop, factory, add) => defaultPolicy.PopulateFirstOpenLoot.Value(shop, factory, add));
                container.BindInventory(b);
                b.Add<HiddenStashContainer>(container);
                b.Add<ILockableStorage>(container);
                b.Add<IPersistentOutingStashItem>(container);
                b.Add<IUnpoweredStorageScope>(container);
                b.Add<IShopFixture>(container);
                b.Add<IItemDropTarget>(container);
                b.Add<IMaterialUpgradeTarget>(container);
                b.Add<IItemUnitValue>(container);
            })
            {
                DefaultName = "Hidden Stash",
                DefaultUnitValue = 0,
                DefaultDescription = "A sturdy buried cache tucked away in the corner of the dumping ground. Repair the lock to store items safely between visits."
            };
            def.AddCategory(writer.Categories.Get(StockItem.Category("container")));
            def.AddCategory(writer.Categories.Get(StockItem.Category("protected_property")));
            writer.Register(def);
            writer.SetWindowBuilder(ItemId, static item =>
            {
                if (!item.TryGet<HiddenStashContainer>(out var stash) || !stash.IsRepaired) return null;
                stash.EnsureLooted();
                return new ItemInventoryWindow(item.Get<IItemInventoryPanel>(), null, null);
            });
        });

        plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
            writer.OnShopCreated(shop =>
            {
                var texts = sharedTexts ?? new HiddenStashTexts(shop.Texts.ForSource(ItemId.Source), ItemId);
                shop.Set(new DumpingGroundStashHost(shop, texts));
            }));
    }
}
