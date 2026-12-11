using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using UnityEngine;

internal static class MachineUpgradeAndKeyChecks
{
    private static readonly ResourceId Material = ResourceId.Parse("limits::item/material");

    private sealed class Price : IItemUnitValue
    {
        public long UnitValue { get; set; }
    }

    private sealed class Info : IItemInfoWriter
    {
        public int Lines { get; private set; }
        public void Add(ItemInfoEntry entry) => Lines++;
    }

    private sealed class Limits : ContentMod
    {
        internal Limits() : base("limits") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnPostRegister(BuiltInFlows.RepackagerDefinitions, writer =>
            {
                var definition = writer.Get(RepackagerDefinition.DefaultId);
                definition.BaseHeatPerSide = int.MaxValue - 1;
                definition.HeatUpgradePerSide = 1;
                definition.PowerUpgradeMaterial = Material;
            });
            plan.OnPostRegister(BuiltInFlows.ModuleProgrammerDefinitions, writer =>
            {
                var definition = writer.Get(ModuleProgrammerDefinition.HypertechId);
                definition.BaseNightlyRate = int.MaxValue - 1;
                definition.UpgradeRateIncrement = 2;
            });
            plan.OnRegister(BuiltInFlows.Items, writer =>
                writer.Register(new ItemDefinition(Material, ShapeGrid.SingleCell, b => b.Add<IItemUnitValue>(new Price()))));
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(), new Limits() });
        using var player = Player.CreateNew(content.Perks);
        IGameItem Owned(ResourceId id)
        {
            var item = content.ItemFactory.Create(id);
            ItemPossession.Transfer(item, player.HeldItems);
            return item;
        }
        using var machine = Owned(RepackagerContent.ItemId);
        var repack = (Repackager)machine.Get<IRepackager>();
        using var first = Owned(Material);
        using var costly = Owned(Material);
        ((Price)first.Get<IItemUnitValue>()).UnitValue = 31;
        ((Price)costly.Get<IItemUnitValue>()).UnitValue = long.MaxValue;
        check(repack.TryApplyMaterial(first) && repack.AddedUnitValue == 31 && repack.TryApplyMaterial(costly) && repack.AddedUnitValue == int.MaxValue,
            "two upgrades, including the largest legal material value, preserve a valid machine value");
        using var metal = Owned(RepackagerDefinition.DefaultHeatUpgradeMaterial);
        check(repack.TryApplyMaterial(metal) && repack.HeatPerSide.Value == int.MaxValue && repack.ComputeHeatReduction(machine, 2) == int.MaxValue,
            "largest representable heat upgrade succeeds on a multi-side target");
        var info = new Info();
        ItemInformation.Write(machine, ItemInfoView.Details, info);
        check(info.Lines > 0, "extreme upgrade remains readable in the details panel");
        using var extra = Owned(RepackagerDefinition.DefaultHeatUpgradeMaterial);
        check(!repack.AcceptsMaterial(extra) && !repack.TryApplyMaterial(extra) && extra.Lifecycle == ItemLifecycle.Alive &&
            repack.HeatUpgrades == 1 && repack.HeatPerSide.Value == int.MaxValue, "unrepresentable upgrade leaves material and machine untouched");
        using var saved = content.ItemFactory.Restore(content.ItemFactory.Save(machine));
        check(saved.Get<IRepackager>().AddedUnitValue == int.MaxValue && saved.Get<IRepackager>().HeatUpgrades == 1, "extreme upgrade state survives restore");

        using var ordinary = Owned(ModuleProgrammerContent.StandardItemId);
        using var hyper = Owned(ModuleProgrammerContent.HypertechItemId);
        var programmer = hyper.Get<IModuleProgrammer>();
        check(!programmer.CanAbsorbStandard(ordinary) && !programmer.TryAbsorbStandard(ordinary) && ordinary.Lifecycle == ItemLifecycle.Alive,
            "an upgrade above the nightly rate limit preserves the standard programmer");
        using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(hyper));
        check(restored.Get<IModuleProgrammer>().NightlyRate.Value == programmer.NightlyRate.Value, "rejected rate upgrade remains saveable");

        using var coordinatorItem = Owned(StockItem.Item("storage_coordinator"));
        var coordinator = coordinatorItem.Get<IStorageCoordinator>();
        var preset = coordinator.AddPreset("test");
        check(StoragePreset.CanAssign(KeyCode.F9) && !StoragePreset.CanAssign(KeyCode.F9, developerTools: true) &&
            StoragePreset.CanAssign(KeyCode.D) && !StoragePreset.CanAssign(KeyCode.D, production: false),
            "coordinator distinguishes retail, development and non-production shortcuts");
        check(coordinator.TrySetKey(preset, KeyCode.F9), "valid retail shortcut is assignable");
        using var reloaded = content.ItemFactory.Restore(content.ItemFactory.Save(coordinatorItem));
        check(reloaded.Get<IStorageCoordinator>().Presets[0].Key == KeyCode.F9, "a retail shortcut remains readable in a saved preset");
    }
}
