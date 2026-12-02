using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using NativeItem = global::GameItem;

internal static class Program
{
    private const string Water = "CURRENT_PART_WATER", Salt = "CURRENT_PART_MINERAL", Temperature = "CONTAINER_TEMP_TAG";
    private static int calls;
    private static (bool, int, int, int, double) reading;
    private sealed class OtherLiquids : ContentMod
    {
        internal OtherLiquids() : base("addon") { }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnRegister(BuiltInFlows.Chemicals, writer => writer.RegisterChemical("water"));
    }

    // Old subscriber. Only native types and methods appear on this side of the call.
    private static void Inspect(RichTextBuilder _, NativeItem target)
    {
        calls++;
        reading = (target.IsTag("LIQUID_CONTAINER_TAG") && target.IsTag(Salt), WaterHelper.GetTotalCapacityML(target),
            target.GetTagReadonly(Water).GetInt(), target.state.GetTag(Salt).valueInt, target.GetTagReadonly(Temperature).GetDouble());
    }

    private static NativeItem Native(int water, int mineral, double temperature, int capacity)
    {
        var item = (GameItemElement)FormatterServices.GetUninitializedObject(typeof(GameItemElement));
        item.state = new TagSystem();
        item.state.GetTag("IS_OWNED_TAG");
        item.state.EnableTag("LIQUID_CONTAINER_TAG");
        item.state.GetTag("LIQUID_CONTAINER_CAPACITY").Enable().SetInt(capacity);
        item.state.GetTag(Water).Enable().SetInt(water);
        item.state.GetTag(Salt).Enable().SetInt(mineral);
        item.state.GetTag(Temperature).Enable().SetDouble(temperature);
        item.modifiedState = item.state.Clone();
        return item;
    }

    // An old tool predicate and its helper only know the REV13 ABI.
    private static bool CanSample(NativeItem target) =>
        WaterHelper.CanUseWaterContainer(target) && target.state.GetTag(Water).GetInt() >= 1000;

    private static void Require(bool value, string label)
    {
        if (!value) throw new InvalidOperationException(label);
    }

    private static void Main()
    {
        ModHook.OnCreateTooltipLate += Inspect;
        try
        {
            // Both baselines run before installing the adapter.
            var empty = Native(0, 0, 20, 750000);
            var mixed = Native(19400, 600, 37, 750000);
            ModInternal.CreateTooltipLate(new RichTextBuilder(), empty);
            var emptyExpected = reading;
            ModInternal.CreateTooltipLate(new RichTextBuilder(), mixed);
            var mixedExpected = reading;
            Require(calls == 2 && mixedExpected.Item1 && mixedExpected.Item2 == 750, "native hook and water helper executed");
            var nativeTool = Native(0, 0, 20, 1000);
            nativeTool.state.EnableTag("IS_OWNED_TAG");
            int predicates = 0;
            nativeTool.canThisTargetItemFunc = (_, target) => { predicates++; return CanSample(target); };
            bool unownedExpected = nativeTool.CanTarget(mixed);
            empty.state.EnableTag("IS_OWNED_TAG");
            mixed.state.EnableTag("IS_OWNED_TAG");
            bool dryExpected = nativeTool.CanTarget(empty);
            bool wetExpected = nativeTool.CanTarget(mixed);
            Require(!unownedExpected && !dryExpected && wetExpected && predicates == 2, "native ownership gate and tool predicate");

            var nativeUse = ToolUse.Baseline();
            using var events = new EventBus(error => throw error);
            var content = new ContentRegistration(new ItemRegistry(), events);
            using var targets = new VanillaItemTargets(content.Categories);
            VanillaItemRegistration.BatchBehaviors = new VanillaItemBehaviorImport(targets, content.Chemistry);
            try { content.Load(new ContentMod[] { new BaseGameContent(liquidSprites: content.Assets), new OtherLiquids(), new ToolUse.Import() }); }
            finally { VanillaItemRegistration.BatchBehaviors = null; }
            var tool = new VanillaItemTooltip(targets);
            using var first = content.ItemFactory.Create(ResourceId.Parse("ps::item/bottled_water"));
            using var second = content.ItemFactory.Create(first.Definition.Id);
            using var bag = content.ItemFactory.Create(ResourceId.Parse("ps::item/backpack_small"));
            var firstLiquid = first.Get<ILiquidContainer>();
            var catalog = firstLiquid.Contents.Catalog;
            var water = catalog.Get(ResourceId.Parse("ps::chemical/water"));
            var mineral = catalog.Get(ResourceId.Parse("ps::chemical/mineral"));
            var otherWater = catalog.Get(ResourceId.Parse("addon::chemical/water"));
            firstLiquid.SetContents(new GameLiquid(catalog, 20));
            var sink = new Rows();
            tool.Append(first, sink);
            Require(calls == 3 && reading == emptyExpected, "same native subscriber reads empty PO bottle");
            Require(targets.TryGet(first, out var bound) && targets.TryGet(first, out var again) && ReferenceEquals(bound, again), "stable identity");
            using var player = Player.CreateNew(content);
            targets.SetPlayerItems(player.HeldItems);
            ToolUse.Check(content, targets, player, nativeUse);
            ItemPossession.Transfer(first, player.HeldItems);
            Require(nativeTool.CanTarget(bound) == dryExpected && predicates == 3, "held empty PO target reaches the original predicate");
            var retained = bound.state.GetTag(Water);
            var detached = bound.GetTagReadonly(Water);
            firstLiquid.SetContents(new GameLiquid(catalog, 37, new[] { new ChemicalAmount(water, 19400), new ChemicalAmount(mineral, 600) }));
            Require(retained.valueInt == 19400 && detached.valueInt == 0, "live state and readonly copy");
            Require(nativeTool.CanTarget(bound) == wetExpected && predicates == 4, "unchanged nested tool helper reads the new composition");
            var heldTag = bound.state.GetTag("IS_OWNED_TAG");
            ItemPossession.Transfer(first, null);
            Require(!heldTag.IsEnabled() && nativeTool.CanTarget(bound) == unownedExpected && predicates == 4,
                "transfer immediately restores the native ownership gate on the retained target");
            tool.Append(first, sink);
            Require(calls == 4 && reading == mixedExpected, "same native callback on mixed PO bottle");
            // Simulate a provider that changes its sample without issuing the container's notification.
            var silent = (GameLiquid)firstLiquid.Contents;
            silent.SetAmount(water, 19401);
            Require(retained.valueInt == 19400 && bound.GetTagReadonly(Water).GetInt() == 19401, "lookup reads through missed notification");
            silent.SetAmount(water, 19400);
            firstLiquid.SetAmount(otherWater, 1500);
            Require(bound.state.GetTag(Water).valueInt == 19400, "same local ID in another namespace is independent");
            Require(mixed.state.GetTag(Water).SetInt(18).GetInt() == 18, "ordinary native items retain their own state");
            Require(targets.TryGet(second, out var other) && !ReferenceEquals(bound, other), "separate instances");
            second.Get<ILiquidContainer>().SetContents(new GameLiquid(catalog, 20));
            tool.Append(second, sink);
            Require(calls == 5 && reading == emptyExpected, "switching targets");
            tool.Append(bag, sink);
            Require(calls == 6 && !reading.Item1 && targets.TryGet(bag, out var pack) && pack.IsTag("BACKPACK_TAG") &&
                !pack.IsTag("LIQUID_CONTAINER_TAG"), "ordinary backpack reaches the same old hook with category flags");
            using var loaded = content.ItemFactory.Restore(content.ItemFactory.Save(first));
            tool.Append(loaded, sink);
            Require(calls == 7 && reading == mixedExpected, "fresh binding on restored PO bottle");
            using var dropper = content.ItemFactory.Create(ResourceId.Parse("ps::item/1ml_dropper"));
            Require(targets.TryGet(dropper, out var tip) && tip.IsTag("LIQUID_CONTAINER_DROPPER_TAG") && WaterHelper.GetTotalCapacityML(tip) == 1,
                "dropper capability and native capacity query");
            using var wine = content.ItemFactory.Create(ResourceId.Parse("ps::item/wine_bottle"));
            var bottle = wine.Get<IWineBottle>();
            Require(targets.TryGet(wine, out var wineTarget) && wineTarget.IsTag("LIQUID_CONTAINER_TAG"), "preparing wine");
            wine.Get<ILiquidContainer>().SetContents(new GameLiquid(catalog, 20, new[] { new ChemicalAmount(water, 750000) }));
            using var yeast = content.ItemFactory.Create(ResourceId.Parse("ps::item/wine_yeast_red"));
            Require(bottle.TryPutIngredient(yeast, 0, 0) && bottle.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started,
                "start wine fermentation");
            Require(!wineTarget.IsTag("LIQUID_CONTAINER_TAG") && wineTarget.GetTagReadonly("WINE_CONTAINER_STATE").GetInt() == 1,
                "fermenting bottle no longer counts as an open liquid container");
            for (int i = 0; i < 3; i++) bottle.AdvanceNight();
            Require(bottle.Stage == WineStage.Finished && wine.Get<ILiquidContainer>().Contents.Volume > 0 &&
                wineTarget.GetTagReadonly(Water).GetInt() == 0 && wineTarget.GetTagReadonly("WINE_CONTAINER_STATE").GetInt() == 2,
                "sealed product keeps REV13 drained tag values");
            first.Destroy();
            Require(!bound.IsTag("LIQUID_CONTAINER_TAG") && !retained.IsEnabled() && !targets.TryGet(first, out _), "release destroyed target and retained fields");
            targets.Clear();
            Require(!other.IsTag("LIQUID_CONTAINER_TAG"), "release scene bindings");
            ModHook.OnCreateTooltipLate -= Inspect;
            tool.Append(loaded, sink);
            Require(calls == 7, "native unsubscribe honored");
            Console.WriteLine("PASS REV13 category and liquid tags, shop tool dispatch, SaveItemNode private tag round-trip, rejected and aborted edits, saved pins, ownership, tooltip and cleanup.");
        }
        finally { ModHook.OnCreateTooltipLate -= Inspect; }
    }

    private sealed class Rows : IItemInfoWriter
    {
        public void Add(ItemInfoEntry entry) => throw new Exception("This reader did not append tooltip text.");
    }
}
