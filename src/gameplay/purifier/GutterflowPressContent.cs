using System;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Purifier;

/// <summary>Consumable installation tool that mounts a <see cref="GutterflowPressAttachment"/> onto an owned Water Purifier.</summary>
public class GutterflowPressTool : ItemComponent, IItemDropSource
{
    public bool CanUseOn(IGameItem target)
    {
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive || target == null || target.Lifecycle != ItemLifecycle.Alive)
            return false;
        if (Owner.Components.Possession?.Owner is not Player player || !ReferenceEquals(target.Components.Possession?.Owner, player))
            return false;
        return target.Definition.Id.Equals(PurifierRules.PurifierId) &&
            target.TryGet<GutterflowPressAttachment>(out var attachment) && !attachment.IsInstalled;
    }

    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        Owner.Runtime?.RequireMainThread();
        var attachment = target.Get<GutterflowPressAttachment>();
        int pressValue = (int)Math.Clamp(Trading.TradeValue.Of(Owner), 0L, int.MaxValue);
        if (!attachment.TryInstall(pressValue)) return false;
        ItemSound.Play(target, GameAudio.Ratchet);
        Owner.Destroy();
        return true;
    }

    public bool UseOnDrop(IGameItem target, ItemDropPhase phase) =>
        phase == ItemDropPhase.Preview ? CanUseOn(target) : TryUseOn(target);
}

/// <summary>Registers the Gutterflow Press upgrade item (ps::item/gutterflow_press) and installs the reactive byproduct panel onto water_purifier.</summary>
public static class GutterflowPressContent
{
    public static readonly ResourceId ItemId = StockItem.Item("gutterflow_press");
    public static int BaseUnitValue { get; } = 300;

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        plan.OnRegister(BuiltInFlows.Items, static writer =>
        {
            var art = new ShopSpriteReference("Items/items_tool", "gutterflow_press");
            var def = new ItemDefinition(ItemId, b =>
            {
                b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(2, 3)));
                b.Add<ShopSpriteReference>(art);
                var tool = new GutterflowPressTool();
                b.Add<IItemTargetTool>(tool);
                b.Add<IItemDropSource>(tool);
            })
            {
                DefaultName = "Gutterflow Press",
                DefaultUnitValue = BaseUnitValue,
                DefaultDescription = "Use it on a Water Purifier to install it. The purifier then presses the Organic Waste it removes from water into Gutterflow Pellets."
            };
            def.AddCategory(writer.Categories.Get(StockItem.Category("tool")));
            writer.Register(def);
        });

        plan.OnPostRegister(BuiltInFlows.Items, static writer =>
        {
            if (!writer.Items.TryGet(PurifierRules.PurifierId, out var purifier)) return;
            var texts = writer.Texts.ForSource(ItemId.Source);
            var rateText = texts.Bind(ItemId, "rate", "Gutterflow Press: {0} kcal of pellets per mL of Organic Waste removed");
            var lastNightText = texts.Bind(ItemId, "last_night", "Pellets Pressed (Last Night): {0} kcal");
            long baseValue = purifier.DefaultUnitValue;
            purifier.Extend(b =>
            {
                var attachment = new GutterflowPressAttachment(b.Factory, baseValue, rateText, lastNightText);
                b.Add<GutterflowPressAttachment>(attachment);
                b.Add<IPurifierByproductAttachment>(attachment);
                b.Add<IItemUnitValue>(attachment);
                if (b.TryGet<IPurifierMachine>(out var machine) && machine is PurifierMachine concrete)
                    concrete.AttachByproduct(attachment);
            });
            writer.SetWindowBuilder(PurifierRules.PurifierId, PurifierWindowBuilder.Instance);
        });
    }
}
