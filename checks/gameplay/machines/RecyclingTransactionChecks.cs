using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Recycling;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class RecyclingTransactionChecks
{
    private sealed class Source : ItemComponent, IMaterialUnitSource
    {
        public ResourceId MaterialId { get; }
        public int UnitCount { get; private set; } = 8;
        public int MaxUnits => 8;
        public long SingleUnitValue => 5;
        internal bool Refuse = true;
        internal Source(ResourceId id) => MaterialId = id;
        public bool TryConsumeUnits(int count)
        {
            if (Refuse || count <= 0 || count > UnitCount) return false;
            UnitCount -= count;
            if (UnitCount == 0) Owner.Destroy();
            return true;
        }
    }

    private sealed class Stack : ItemComponent, IWritableMaterialStack
    {
        public ResourceId MaterialId => StockItem.Item("scrap_metal");
        public int UnitCount { get; private set; }
        public int MaxUnits => 20;
        internal long TotalValue { get; private set; }
        public long SingleUnitValue => UnitCount == 0 ? 0 : TotalValue / UnitCount;
        private bool held;

        public void Initialize(int count, long value) { UnitCount = count; TotalValue = value; }
        public ItemResourceReservation ReserveSpace(int count, long value) =>
            count > 0 && count <= MaxUnits - UnitCount ? Hold(count, value) : null;

        public ItemResourceReservation ReserveUnits(int count, out long value)
        {
            value = count == UnitCount ? TotalValue : SingleUnitValue * count;
            return count > 0 && count <= UnitCount ? Hold(-count, -value) : null;
        }

        private ItemResourceReservation Hold(int delta, long value)
        {
            if (held) return null;
            held = true;
            return new ItemResourceReservation(Math.Abs(delta), commit =>
            {
                held = false;
                if (commit) { UnitCount += delta; TotalValue += value; }
            }, () => { if (UnitCount == 0) Owner.Destroy(); else MarkDataChanged(); });
        }

        public bool TryConsumeUnits(int count)
        {
            using var hold = ReserveUnits(count, out _);
            if (hold == null) return false;
            hold.Commit();
            return true;
        }
    }

    private sealed class Extension : ContentMod
    {
        internal bool FailOutput;
        internal static readonly ResourceId Input = SourceId("factory_input");
        internal static readonly ResourceId Output = SourceId("factory_output");
        internal Extension() : base("external_material") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Items, w =>
            {
                w.Register(new ItemDefinition(Input, ShapeGrid.SingleCell, _ => { }));
                w.Register(new ItemDefinition(Output, ShapeGrid.SingleCell, _ =>
                {
                    if (FailOutput) throw new InvalidOperationException("test payout failure");
                }));
                foreach (string material in new[] { "scrap_metal", "printer_plastic", "junk" })
                    w.Register(new ItemDefinition(SourceId(material), ShapeGrid.SingleCell,
                        b => b.Add<IMaterialUnitSource>(new Source(StockItem.Item(material)))));
                w.Register(new ItemDefinition(RecyclingContent.CompactedScrapMetalId, ShapeGrid.Rectangle(3, 3), b =>
                {
                    var stack = new Stack();
                    b.Add<IMaterialUnitSource>(stack);
                    b.Add<IWritableMaterialStack>(stack);
                }));
            });
            plan.OnRegister(BuiltInFlows.RecycleRecipes, w => w.Register(new RecycleRecipeDefinition(
                new ResourceId("external_material", "recycle_recipe", "pay"), item => item.Definition.Id.Equals(Input),
                new[] { new RecycleYieldSpec(Output, 100, 100) })));
        }
    }

    private static ResourceId SourceId(string material) => new("external_material", "item", material);

    internal static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var extension = new Extension();
        content.Load(new ContentMod[] { new BaseGameContent(), extension });
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(new ResourceId("ps", "scenario", "apprentice"));
        setup.SelectDifficulty(new ResourceId("ps", "difficulty", "normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        IGameItem Owned(ResourceId id)
        {
            var item = content.ItemFactory.Create(id);
            ItemPossession.Transfer(item, run.Player.HeldItems);
            return item;
        }
        foreach (var (id, material, slot, input) in new[]
        {
            ("furnace", "scrap_metal", 0, Furnace.Input),
            ("printer", "printer_plastic", PrinterSlots.Battery, PrinterSlots.Input),
            ("recycler", "junk", RecyclerMachine.BatterySlot, RecyclerMachine.Input)
        })
        {
            using var machine = Owned(StockItem.Item(id));
            var slots = ((Workstation)machine.Get<IItemMachine>()).Slots;
            var battery = Owned(StockItem.Item("energy_credit_ext"));
            check(slots.TryPutSingle(battery, slot), id + " installs power source");
            if (id == "printer")
                check(slots.TryPutSingle(Owned(StockItem.Item("printer_chip_22_mag")), PrinterSlots.Chip), "install print program");
            var packed = Owned(SourceId(material));
            check(slots.TryPutGrid(packed, input, 0, 0, 0), id + " accepts independent packed material");
            var source = (Source)packed.Get<IMaterialUnitSource>();
            var power = battery.Get<IItemPower>();
            int charge = power.Available;
            var process = machine.Get<IItemProcessor>();
            check(!process.ProcessOnce(ItemProcessTrigger.Overnight) && source.UnitCount == 8 && power.Available == charge,
                id + " preserves units and power when the external source refuses");
            source.Refuse = false;
            check(process.ProcessOnce(ItemProcessTrigger.Overnight) && source.UnitCount < 8 && power.Available < charge,
                id + " retries the same source and charges once");
        }

        using var tool = Owned(RecyclingContent.ScrapCompactorId);
        var compactor = tool.Get<IMaterialCompactor>();
        var kinds = content.Results.Get(BuiltInFlows.MaterialCompactorKinds);
        check(kinds.TryGetByMaterial(StockItem.Item("scrap_metal"), out var kind), "resolve compacted material recipe");
        check(compactor.TryPackUnit(kind, 17) && compactor.TryPackUnit(kind, 23), "custom writable stack receives further material");
        var target = (Stack)compactor.InteriorStorage.Items.Single().Get<IWritableMaterialStack>();
        var extra = Owned(RecyclingContent.CompactedScrapMetalId);
        extra.Get<IWritableMaterialStack>().Initialize(3, 46);
        check(compactor.TryMergeStack(extra) && extra.Lifecycle != ItemLifecycle.Alive &&
              target.UnitCount == 5 && target.TotalValue == 86, "independent stack merges with value and count conserved");

        using (var furnace = Owned(StockItem.Item("furnace")))
        {
            var slots = ((Workstation)furnace.Get<IItemMachine>()).Slots;
            var cell = Owned(StockItem.Item("energy_credit_ext"));
            var oldSource = Owned(SourceId("scrap_metal"));
            var legacy = (Source)oldSource.Get<IMaterialUnitSource>();
            legacy.Refuse = false;
            legacy.TryConsumeUnits(7);
            legacy.Refuse = true;
            var newSource = Owned(RecyclingContent.CompactedScrapMetalId);
            newSource.Get<IWritableMaterialStack>().Initialize(1, 29);
            check(slots.TryPutSingle(cell, 0) && slots.TryPutGrid(oldSource, Furnace.Input, 0, 0, 0) &&
                  slots.TryPutGrid(newSource, Furnace.Input, 1, 0, 0), "load two different material sources for one smelt");
            var machine = furnace.Get<IItemProcessor>();
            int charge = cell.Get<IItemPower>().Available;
            check(!machine.ProcessOnce(ItemProcessTrigger.Overnight) && cell.Get<IItemPower>().Available == charge &&
                  newSource.Get<IMaterialUnitSource>().UnitCount == 1 && legacy.UnitCount == 1,
                "a refused batch releases the other stack and the battery reservation");
            legacy.Refuse = false;
            check(machine.ProcessOnce(ItemProcessTrigger.Overnight) && legacy.UnitCount == 0 &&
                  newSource.Lifecycle != ItemLifecycle.Alive, "both original stacks can settle together on retry");
        }

        using var recycler = Owned(RecyclingContent.RecyclerId);
        var storage = ((Workstation)recycler.Get<IItemMachine>()).Slots;
        var batteryItem = Owned(StockItem.Item("energy_credit_ext"));
        check(storage.TryPutSingle(batteryItem, RecyclerMachine.BatterySlot) &&
              storage.TryPutGrid(Owned(Extension.Input), RecyclerMachine.Input, 0, 0, 0), "install external recipe input");
        extension.FailOutput = true;
        bool failed = false;
        try { recycler.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight); }
        catch (Exception ex) when (ex.ToString().Contains("test payout failure", StringComparison.Ordinal)) { failed = true; }
        check(failed && recycler.Get<IRecyclerMachine>().GetProgressX100(Extension.Output) == RecyclerCatalog.PayoutThreshold,
            "failed output construction leaves the spent material's payout available");
        extension.FailOutput = false;
        using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(recycler));
        var dest = ((Workstation)restored.Get<IItemMachine>()).Slots;
        int powerBefore = dest.GetSlot(RecyclerMachine.BatterySlot).Item.Get<IItemPower>().Available;
        restored.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
        restored.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
        check(dest.Items.Count(it => it.Definition.Id.Equals(Extension.Output)) == 1 &&
              restored.Get<IRecyclerMachine>().GetProgressX100(Extension.Output) == 0 &&
              dest.GetSlot(RecyclerMachine.BatterySlot).Item.Get<IItemPower>().Available == powerBefore,
            "restoring and retrying an outstanding payout needs no second input or charge");
    }
}
