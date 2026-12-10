using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Registers the 7 built-in keycard lock mappings and the Hacked Blank Keycard item (ps::item/hacked_blank_keycard).</summary>
public static class HackedKeycardContent
{
    public static readonly ResourceId ItemId = StockItem.Item("hacked_blank_keycard");
    public static int BaseUnitValue { get; } = 400;

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        plan.OnRegister(BuiltInFlows.KeycardLockMappings, static writer =>
        {
            void Map(int order, string cardId, CrateLockType lockType) =>
                writer.Register(new KeycardLockMappingDefinition(
                    new ResourceId(ResourceId.VanillaSource, "keycard_lock_mapping", cardId),
                    StockItem.Item(cardId), lockType, order));
            Map(0, "ser_keycard", CrateLockType.Service);
            Map(1, "sup_keycard", CrateLockType.Supply);
            Map(2, "med_keycard", CrateLockType.Medical);
            Map(3, "eng_keycard", CrateLockType.Engineering);
            Map(4, "sci_keycard", CrateLockType.Science);
            Map(5, "sec_keycard", CrateLockType.Security);
            Map(6, "cmd_keycard", CrateLockType.Command);
        });

        KeycardLockCatalog publishedCatalog = null;

        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            var texts = new HackedKeycardTexts(writer.Texts.ForSource(ItemId.Source), ItemId);
            var art = new ShopSpriteReference("Items/items_misc", "blank_card_hacked");
            var def = new ItemDefinition(ItemId, ShapeGrid.Rectangle(2, 2), b =>
            {
                b.Add<ShopSpriteReference>(art);
                var card = new HackedKeycard(() => publishedCatalog, texts);
                b.Add<IMultiLockKeycard>(card);
                b.Add<IItemDropTarget>(card);
                b.Add<IItemDropSource>(card);
                b.Add<IItemTargetTool>(card);
                b.Add<IPlayerItemUse>(card);
            })
            {
                DefaultName = "Hacked Blank Keycard",
                DefaultUnitValue = BaseUnitValue,
                DefaultDescription = "A discreet modified keycard that can scan and cache the unique one-time authentication codes of other disposable keycards."
            };
            def.AddCategory(writer.Categories.Get(StockItem.Category("tool")));
            def.AddCategory(writer.Categories.Get(StockItem.Category("protected_property")));
            writer.Register(def);
        });

        plan.OnPostRegister(BuiltInFlows.Items, writer =>
        {
            var mappings = writer.Results.Get(BuiltInFlows.KeycardLockMappings).OrderBy(static m => m.DisplayOrder).ToList();
            var byCardId = new Dictionary<ResourceId, CrateLockType>();
            var byLockId = new Dictionary<string, CrateLockType>(StringComparer.Ordinal);
            var labelByLockId = new Dictionary<string, TextRef>(StringComparer.Ordinal);
            var order = new List<string>();
            void Record(ResourceId cardId, CrateLockType lockType)
            {
                if (lockType == null || string.IsNullOrEmpty(lockType.Id)) return;
                byCardId[cardId] = lockType;
                if (!byLockId.ContainsKey(lockType.Id))
                {
                    byLockId[lockType.Id] = lockType;
                    order.Add(lockType.Id);
                    string fallback = writer.Items.TryGet(cardId, out var def) && !string.IsNullOrEmpty(def.DefaultName) ? def.DefaultName : cardId.Id;
                    labelByLockId[lockType.Id] = writer.Texts.ForSource(cardId.Source).Bind(cardId, "name", fallback);
                }
            }
            for (int i = 0; i < mappings.Count; i++) Record(mappings[i].CardItemId, mappings[i].LockType);
            foreach (var program in writer.Results.Get(BuiltInFlows.KeycardPrograms))
                if (program.Access != null && !byCardId.ContainsKey(program.TargetKeycardId))
                    Record(program.TargetKeycardId, program.Access);
            publishedCatalog = new KeycardLockCatalog(byCardId, byLockId, labelByLockId, order.AsReadOnly());
        });
    }
}
