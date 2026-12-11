using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

static class Rev2M3HiddenStashChecks
{
    private sealed class TooltipCapture : System.Collections.Generic.List<ItemInfoEntry>, IItemInfoWriter { }

    private sealed class AlwaysZeroRandom : Random
    {
        public override double NextDouble() => 0.0;
    }

    private sealed class PolicyOverrideMod : ContentMod
    {
        public bool CustomLootRan { get; private set; }
        public Action<Action<IGameItem>> AfterCreation;
        public PolicyOverrideMod() : base("rev2m3stash") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.HiddenStashPolicies, w =>
            {
                if (w.TryGet(HiddenStashPolicyDefinition.DefaultId, out var policy))
                {
                    w.ReplaceMain(policy.ComputeDiscoveryChance, static _ => 100.0);
                    w.Edit(policy.PopulateFirstOpenLoot).RegAfter((ref FunctionCall<(ShopSession Shop, IItemFactory Factory, Action<IGameItem> Add), ValueTuple> call) =>
                    {
                        CustomLootRan = true;
                        call.Arguments.Add(call.Arguments.Factory.Create("ps::item/scrap_metal"));
                        AfterCreation?.Invoke(call.Arguments.Add);
                    });
                }
            });
        }
    }

    public static void Run(Action<bool> check)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(_ => { }) });
        var runtime = new ItemRuntimeContext(bus);

        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/chemist")));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        try
        {
            shop.Player.Properties.GetProperty(ShopPlayerProperties.CanScavenge).SetBase(true);
            shop.Player.Get<ProbablyOverhaul.Story.StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
            var policy = HiddenStashPolicyDefinition.Resolve(shop);
            check(policy != null);
            double originalChance = policy.ComputeDiscoveryChance.Value(shop);
            shop.SetConsoleDay(shop.Day + 5);
            double laterChance = policy.ComputeDiscoveryChance.Value(shop);
            check(laterChance >= originalChance);
            var luck = shop.Player.Properties.GetProperty(ShopPlayerProperties.Luck);
            luck.SetBase(100);
            check(policy.ComputeDiscoveryChance.Value(shop) >= laterChance);
            luck.SetBase(-200);
            check(policy.ComputeDiscoveryChance.Value(shop) >= 0);
            luck.SetBase(0);

            // Travel to dumping ground.
            shop.SetShutterOpen(true);
            while (shop.CurrentCustomer != null && shop.TryDismissCustomer()) { }
            shop.SetShutterOpen(false);
            check(shop.TryTravelTo(OutingEvents.Dump));
            var host = shop.Get<DumpingGroundStashHost>();
            check(!host.Found);

            // Fill entire outing ground so force:false corner fit fails and Found stays false.
            var ground = shop.OutingGround;
            for (int y = 0; y < ground.Height; y++)
                for (int x = 0; x < ground.Width; x++)
                {
                    var filler = shop.ItemFactory.Create("ps::item/energy_credit");
                    if (!ground.Place(filler, x, y)) filler.Destroy();
                }
            check(!host.TryRollDiscovery(new AlwaysZeroRandom()) && !host.Found);

            // Clear ground cleanly without stopping its SlotStorage, leave one blocker in bottom-right corner to verify displacement.
            while (ground.NextExport() is int nextIdx && nextIdx >= 0 && ((IItemSlotTransfer)ground).TryExportItem(nextIdx, out var oldFiller))
                oldFiller.Destroy();
            var blocker = shop.ItemFactory.Create("ps::item/energy_credit");
            int bx = ground.Width - blocker.Shape.Grid.GetWidth(blocker.Shape.Rotation);
            int by = ground.Height - blocker.Shape.Grid.GetHeight(blocker.Shape.Rotation);
            check(ground.Place(blocker, bx, by));
            check(host.TryRollDiscovery(new AlwaysZeroRandom()) && host.Found);
            var stashItem = host.FindActiveStash();
            check(stashItem != null && ground.Contains(blocker));
            var blockerPos = ground.Position(blocker);
            check(blockerPos.OriginIndex != by * ground.Width + bx);

            // Remove loose blocker; stash alone does NOT trigger abandon warning.
            check(ground.Export(blocker));
            blocker.Destroy();
            check(!shop.HasLooseOutingGroundItems);

            // Repair 0..4 with scrap_metal while on OutingGround (Possession == null).
            var stash = stashItem.Get<HiddenStashContainer>();
            check(!stash.IsRepaired && stash.IsLocked && ItemWindows.Build(stashItem) == null);
            var tipWriter = new TooltipCapture();
            var tipCtx = new ItemInfoContext(stashItem, ItemInfoView.Details);
            stash.WriteInfo(in tipCtx, tipWriter);
            check(tipWriter.Count == 1 && tipWriter[0].Text.Contains($"{stash.Repairs}/{stash.RequiredRepairs.Value}", StringComparison.Ordinal));
            using var earlyMeat = shop.ItemFactory.Create("ps::item/processed_meat");
            check(!stash.AcceptsInput(earlyMeat));
            for (int i = 0; i < stash.RequiredRepairs.Value; i++)
            {
                var scrap = shop.ItemFactory.Create("ps::item/scrap_metal");
                if (!ground.Place(scrap, 0, 0))
                    throw new Exception($"place scrap failed at i={i}, cell00={ground.GetItem(0, 0)?.Definition.Id.FullId}, repairs={stash.Repairs}");
                check(stashItem.Get<IMaterialUpgradeTarget>().UseMaterial(scrap, ItemDropPhase.Use) == ItemDropResult.Accept);
            }
            check(stash.IsRepaired && !stash.IsLocked);

            // Opening repaired stash populates initial loot exactly once.
            check(ItemWindows.Build(stashItem) != null && stash.Looted);
            var lootItems = stash.ContainedItems.ToArray();
            check(lootItems.Length > 0 && !stash.EnsureLooted(shop) && stash.ContainedItems.SequenceEqual(lootItems));

            // Food inside stash is excluded from Serpico FoodOnGround scan.
            check(DumpingGroundActivity.FoodOnGround(ground) == 0);

            // Clear initial loot and check power suppression + Night Eating supplemental scan.
            foreach (var child in lootItems)
            {
                check(stash.TryExportItem(stash.NextExport(), out var taken));
                taken.Destroy();
            }
            var converter = shop.ItemFactory.Create("ps::item/current_converter");
            var meat = shop.ItemFactory.Create("ps::item/processed_meat");
            check(stash.TryPutItem(converter, 0) && stash.TryPutItem(meat, 4));
            check(OutingStashScope.IsPowerSuppressed(converter) && converter.Get<IItemPower>().Available == 0);

            // Return from dumping ground parks stash without abandon flag.
            check(shop.TryReturnFromOutside(abandonGroundItems: false) && host.HasParkedStash);

            // Save/restore while parked keeps exactly one stash with its nested contents, and malformed restore leaves live state intact.
            var savedParked = run.SaveData();
            bool rejectedMalformed = false;
            try
            {
                ((ProbablyOverhaul.Components.IHostStateComponent)host).RestoreState(
                    new Newtonsoft.Json.Linq.JObject { ["found"] = false, ["parked"] = "corrupt" }, shop.ItemFactory);
            }
            catch (ArgumentException) { rejectedMalformed = true; }
            check(rejectedMalformed && host.Found && host.HasParkedStash && host.FindActiveStash().Get<HiddenStashContainer>().ItemCount == 2);
            using (var restoredRun = GameRun.Restore(savedParked, content))
            {
                var rHost = restoredRun.Shop.Get<DumpingGroundStashHost>();
                check(rHost.Found && rHost.HasParkedStash && rHost.FindActiveStash().Get<HiddenStashContainer>().ItemCount == 2);
            }

            // NightEatingState discovers edible food stored inside parked repaired stash.
            foreach (var owned in shop.OwnedItems().Where(i => i.TryGet<ProbablyOverhaul.Nutrition.IItemCalories>(out _)).ToArray())
                owned.Destroy();
            shop.Player.Properties.GetProperty(NightEatingState.ActiveProperty).SetBase(true);
            var nightEating = shop.Player.Get<INightEatingState>();
            nightEating.BurnPerNight.SetModifier(new object(), 2000);
            var eaten = nightEating.SettleNight(shop, new AlwaysZeroRandom());
            check(eaten != null && eaten.Definition.Id.Id == "processed_meat");

            // Re-entering dumping ground restores stash in bottom-right corner and displaces blockers.
            shop.ClearOutingCooldown();
            check(shop.TryTravelTo(OutingEvents.Dump) && !host.HasParkedStash && shop.OutingGround.Contains(host.FindActiveStash()));
            // Save while on OutingGround must not duplicate stash in parkedGrid.
            var savedOutside = run.SaveData();
            using (var restoredOutside = GameRun.Restore(savedOutside, content))
            {
                var rHost = restoredOutside.Shop.Get<DumpingGroundStashHost>();
                check(rHost.Found && !rHost.HasParkedStash && rHost.FindActiveStash() != null);
            }
        }
        finally
        {
            run.Unmount();
        }

        // Verify synthetic HiddenStashPolicyDefinition override.
        var customMod = new PolicyOverrideMod();
        using var bus2 = new EventBus(e => throw e);
        var content2 = new ContentRegistration(new ItemRegistry(), bus2);
        content2.Load(new ContentMod[] { new BaseGameContent(_ => { }), customMod });
        using var p2 = Player.CreateNew(content2.Perks);
        using var s2 = new ShopSession(p2, content2.ItemFactory);
        p2.Properties.GetProperty(ShopPlayerProperties.CanScavenge).SetBase(true);
        p2.Get<ProbablyOverhaul.Story.StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
        check(s2.TryTravelTo(OutingEvents.Dump));
        var h2 = s2.Get<DumpingGroundStashHost>();
        check(h2.TryRollDiscovery(new Random(7)));
        var c2 = h2.FindActiveStash().Get<HiddenStashContainer>();
        c2.Unlock();
        var foreignItem = content2.ItemFactory.Create("ps::item/scrap_metal");
        s2.RestoreItem(foreignItem, ShopArea.Storage);
        IGameItem staged = null;
        customMod.AfterCreation = add =>
        {
            check(!c2.EnsureLooted(s2));
            staged = content2.ItemFactory.Create("ps::item/scrap_metal");
            add(staged);
            add(foreignItem);
        };
        try { c2.EnsureLooted(s2); throw new Exception("Expected owned loot rejection"); }
        catch (ArgumentException) { }
        check(!c2.Looted && c2.ItemCount == 0 && staged.Lifecycle == ItemLifecycle.Destroyed && s2.Player.HeldItems.Contains(foreignItem));
        customMod.AfterCreation = null;
        check(c2.EnsureLooted(s2) && customMod.CustomLootRan && c2.ItemCount > 0 && !c2.EnsureLooted(s2));
    }
}
