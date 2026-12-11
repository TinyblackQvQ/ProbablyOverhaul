using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;

using var bus = new EventBus(error => throw error);
RetailPowerChecks.Run(bus);
var content = new ContentRegistration(new ItemRegistry(), bus);
var mod = new EffectContributor();
content.Load(new ContentMod[] { new BaseGameContent(), mod });
var factory = content.ItemFactory;
IGameItem Item(string name) => factory.Create("ps::item/" + name);
ResourceId Affix(string name) => new("ps", "module_affix", name);
int checks = 0;
void Check(bool result, string reason) { if (!result) throw new Exception(reason); checks++; }

foreach (var (scenario, equipment, expected) in new[] {
    ("chemist","evaporator",1), ("gunsmith","printer",1), ("hydroponic_farmer","hydroponic",2) })
{
    var setup = new NewGameSetup(content.NewGame, content.Perks, false);
    Check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/" + scenario)), "select " + scenario);
    setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
    using var opening = GameRun.Create(setup.CreateRequest(), content);
    var machines = opening.Shop.Storage.ContainedItems.Concat(opening.Shop.Storage.WaitingForSpace)
        .Where(i => i.Definition.Id.Equals(StockItem.Item(equipment))).ToArray();
    Check(machines.Length == expected, "starting machines for " + scenario);
    foreach (var equipped in machines)
    {
        using var restored = factory.Restore(factory.Save(equipped));
        var slots = restored.Get<IWorkstationAccess>();
        var index = Enumerable.Range(0, slots.SlotCount).Single(i => slots.GetSlot(i)?.Item?.Definition.Id.Equals(StockItem.Item("postit")) == true);
        var layout = (IMachineInventoryPanel)restored.Get<IItemInventoryPanel>();
        Check(Enumerable.Range(0,layout.SectionCount).Any(section => layout.Region(section).Start == index &&
            layout.SocketBackdrop(section)?.Id.Id.EndsWith("/postit",StringComparison.Ordinal) == true),
            equipment + " opens with its printed sheet in the manual socket");
        var sheet = slots.GetSlot(index).Item;
        var template = new ResourceId("ps","machine_manual",equipment);
        Check(sheet.DisplayName == content.Texts.Bind(template,"title").Value &&
            sheet.Get<IItemFlavorText>().Text == content.Texts.Bind(template,"flavor").Value &&
            sheet.Get<MachineInstructions>().HasStoredState, "printed sheet retains its specific title and instructions");
        if (equipment == "evaporator")
            Check(Enumerable.Range(0, slots.SlotCount).Select(i => slots.GetSlot(i)?.Item)
                .Any(i => i != null && i.TryGet<IItemPower>(out var power) && power.CanSupply(40) && !power.CanSupply(41)), "starting evaporator has 40 charge");
        Check(slots.TryExportItem(index, out var removed), "remove the printed sheet");
        removed.Destroy();
        using var emptied = factory.Restore(factory.Save(restored));
        Check(emptied.Get<IWorkstationAccess>().GetSlot(index).Item == null, "removed instructions stay removed on load");
    }
}

using var machine = Item("furnace");
var bay = ProcessingWorkstation.Modules;
var expander = machine.Get<IExpandableModuleBay>();
Check(expander.TryExpand() && expander.TryExpand(), "open the full machine bay");
var tray = machine.Storage;
using var module = Item("system_module_performance");
var effects = module.Get<IModuleAffixes>();
var stats = module.Get<IMachineModule>();
var config = module.Get<IConfigurableModuleStats>();
config.SetBaseStats(new(50,0,0));
Check(effects.TryAddAffix(Affix("top_mount")) && effects.TryAddAffix(Affix("side_mount")), "register both edge effects");
Check(tray.TryPutItem(module, bay.Index(0,0)) && stats.Contribution.Performance == 70, "two edges use the same basis");
config.SetBaseStats(new(100,0,0));
Check(stats.Contribution.Performance == 140, "basis updates both active contributions in place");
var source = new object();
config.Bonuses.SetModifier(source, new ModuleStatModifier(new ModuleStats(7,0,0)));
var moves = (ISectionGridArrangement)tray;
Check(moves.TryRearrange(bay,new[] { new GridMove(module,bay.Index(2,0),1,true) }) &&
    stats.Contribution.Performance == 127, "rotation, mirror and move leave only the top edge");
Check(!moves.TryRearrange(bay,new[] { new GridMove(module,bay.Index(6,4),0,false) }) &&
    stats.Contribution.Performance == 127, "rejected move retains all contributions");
int holderChanges = 0;
void Exported()
{
    holderChanges++;
    Check(module.ImmediateHolder() == null, "holder observer reads the committed export");
}
module.Components.HolderChanged += Exported;
using (ItemPossession.BeginTransfer())
{
    Check(tray.TryExportItem(bay.Index(2,0),out _) && holderChanges == 0, "hold notifications until commit");
}
Check(holderChanges == 1 && stats.Contribution.Performance == 107, "detach removes only positional sources");
module.Components.HolderChanged -= Exported;
config.Bonuses.RemoveModifier(source);

using var node = Item("node_medium");
Check(node.Get<IModuleAffixes>().TryAddAffix(Affix("support_node")), "attach support effect");
var nodeStats = node.Get<IMachineModule>();
Check(tray.TryPutItem(node,bay.Index(0,0)) && tray.TryPutItem(module,bay.Index(1,0)) &&
    nodeStats.Contribution.Performance == 20 && stats.Contribution.Performance == 120, "node reads adjacent permanent stats");
config.SetBaseStats(new(150,0,0));
Check(nodeStats.Contribution.Performance == 30, "neighbour base change wakes a stationary node");
using (var restored = factory.Restore(factory.Save(machine)))
{
    var savedNode = restored.Storage.GetSlot(bay.Index(0,0)).Item.Get<IMachineModule>();
    var savedModule = restored.Storage.GetSlot(bay.Index(1,0)).Item;
    Check(savedNode.Contribution.Performance == 30 && savedModule.Get<IMachineModule>().Contribution.Performance == 180,
        "nested restore binds both instances to the published inventory");
    savedModule.Get<IConfigurableModuleStats>().SetBaseStats(new(200,0,0));
    Check(savedNode.Contribution.Performance == 40 && nodeStats.Contribution.Performance == 30, "restored observers are isolated");
}
Check(tray.TryExportItem(bay.Index(1,0),out _) && nodeStats.Contribution.Performance == 0, "removing the neighbour clears its contribution");

using (var receiver = Item("system_module_performance"))
using (var negative = Item("system_module_performance"))
{
    var receiverStats = receiver.Get<IMachineModule>();
    receiver.Get<IConfigurableModuleStats>().SetBaseStats(new(80, 0, 0));
    Check(receiver.Get<IModuleAffixes>().TryAddAffix(Affix("receiver")) &&
        tray.TryPutItem(receiver, bay.Index(1, 0)) && receiverStats.Contribution.Performance == 88,
        "receiver counts an adjacent node once");
    Check(negative.Get<IModuleAffixes>().TryAddAffix(Affix("negative_feedback")) &&
        tray.TryPutItem(negative, bay.Index(3, 0)), "install feedback next to the receiver");
    receiver.Get<IConfigurableModuleStats>().SetBaseStats(new(-40, 0, 0));
    Check(receiverStats.Contribution.Performance == -44 && negative.Get<IMachineModule>().Contribution.Performance == 10,
        "feedback reads the negative permanent stat and excludes the receiver's own positional modifier");
    Check(moves.TryRearrange(bay, new[] { new GridMove(receiver, bay.Index(2, 2), 0, false),
            new GridMove(negative, bay.Index(4, 2), 0, false) }) &&
        receiverStats.Contribution.Performance == -40 && negative.Get<IMachineModule>().Contribution.Performance == 10 &&
        nodeStats.Contribution.Performance == 0, "one group move updates node membership and both final neighbourhoods");
}

using var learner = Item("system_module_overclock");
Check(learner.Get<IModuleAffixes>().TryAddAffix(Affix("learning_algorithm")), "attach learning");
learner.Get<IModuleOnUse>().AfterMachineRun(default);
using (var restoredLearner = factory.Restore(factory.Save(learner)))
    Check(restoredLearner.Get<IMachineModule>().BaseStats.Equals(learner.Get<IMachineModule>().BaseStats) &&
        restoredLearner.Get<IMachineModule>().BaseStats.Performance == 1, "restore does not initialize learning again");

using var probe = Item("system_module_performance");
Check(probe.Get<IModuleAffixes>().TryAddAffix(EffectContributor.Id), "external effect mounts through its registered slot");
var probeStats = probe.Get<IMachineModule>();
Check(tray.TryPutItem(probe,bay.Index(2,0)), "probe placement");
int calls = mod.Refreshes;
var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
int sum = 0;
for (int i = 0; i < 10000; i++) sum += probeStats.Contribution.Performance;
long readBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
Check(sum == 160000 && mod.Refreshes == calls && readBytes == 0, "cached reads skip effect callbacks and allocations");
using (ItemPossession.BeginTransfer())
{
    mod.Change(3); mod.Change(5);
}
Check(mod.Refreshes == calls + 1 && probeStats.Contribution.Performance == 21, "one refresh sees committed external input");
using (ItemPossession.BeginTransfer())
{
    mod.Change(9);
    probe.Destroy();
}
Check(mod.Unmounted == 1 && mod.Refreshes == calls + 1, "destroy cancels queued work");
mod.Change(10);
Check(mod.Refreshes == calls + 1, "released effect no longer subscribes");
using (var target = Item("system_module_performance"))
using (var plain = Item("system_module_performance"))
{
    Check(target.Get<IModuleAffixes>().TryAddAffix(EffectContributor.Id), "mount effect before replacing live state");
    int refreshed = mod.Refreshes;
    factory.ApplyData(target, plain);
    mod.Change(13);
    Check(mod.Unmounted == 2 && mod.Refreshes == refreshed && target.Get<IModuleAffixes>().Count == 0 &&
        target.Get<IMachineModule>().Contribution.Equals(plain.Get<IMachineModule>().Contribution),
        "applying an affix-free snapshot removes the old observer and modifier exactly once");
}
using (var custom = factory.Create("example::item/special_module"))
{
    var quality = custom.Get<EffectContributor.ISpecialQuality>();
    Check(tray.TryPutItem(custom, bay.Index(1, 0)) && nodeStats.Contribution.Quality == 7,
        "a node reads the registered dedicated contract of an independently defined item");
    quality.Set(65);
    Check(nodeStats.Contribution.Quality == 13, "an in-place dedicated stat change wakes the adjacent node");
    content.Texts.ForSource("ps").Register("en", new Dictionary<string, string> { ["tooltip/module:bullet"] = "{0}" });
    var rows = new TooltipRows();
    ItemInformation.Write(custom, ItemInfoView.Details, rows);
    Check(rows.Any(r => r.Text.Contains("+65%")), "tooltip displays the same projection: " + string.Join(" | ", rows.Select(r => r.Text)));
    Check(tray.TryExportItem(bay.Index(1,0), out _) && nodeStats.Contribution.Quality == 0,
        "removing a dedicated module withdraws its contribution");
}
using (var shared = factory.Create("example::item/multifunction_module"))
{
    foreach (var (id, expectedDraw) in new[] { ("furnace", 4), ("evaporator", 3), ("security_alarm", 2) })
    {
        using var consumer = Item(id);
        int at = consumer.Storage.FindInput(shared);
        Check(at >= 0 && consumer.Storage.TryPutItem(shared, at), "install shared module in " + id);
        Check(consumer.Get<IMachinePowerDraw>().PowerDraw == expectedDraw, "apply generic efficiency once in " + id);
        Check(consumer.Storage.TryExportItem(at, out _), "export shared module from " + id);
    }
}
Rev16Tier3Checks.Run(content, Check);
Rev2M2MachineChecks.Run(content, EffectContributor.Id, tray, bay, Check);
Rev2M3MachineChecks.Run(content, Check);
Rev2M4RecyclingChecks.Run(Check);
MachineUpgradeAndKeyChecks.Run(Check);
DisposableChargeGaugeChecks.Run(Check);
Console.WriteLine($"Machine effect checks passed ({checks} assertions, {readBytes} B for 10,000 cached reads).");

sealed class TooltipRows : List<ItemInfoEntry>, IItemInfoWriter { }

sealed class EffectContributor : ContentMod
{
    internal static readonly ResourceId Id = new("example","module_affix","probe");
    internal int Refreshes, Unmounted;
    private event Action Changed;
    private int flat;
    internal EffectContributor() : base("example") { }
    internal void Change(int value) { flat = value; Changed?.Invoke(); }
    internal interface ISpecialQuality : IItemComponent
    {
        int Quality { get; }
        void Set(int value);
    }
    private sealed class SpecialModule : ItemComponent, ISpecialQuality, IFurnaceModule
    {
        public int Quality { get; private set; } = 37;
        public void Set(int value) { Quality = value; MarkDataChanged(); }
        public int EfficiencyPercent => 0;
        public bool Blast => false;
        public bool RecyclesJunk => false;
    }
    private sealed class MultiModule : IMachineModule, IFurnaceModule, ISolventRecovery, IAlarmTransmitter
    {
        public ModuleStats BaseStats => new(0,50,0);
        public ModuleStats Contribution => BaseStats;
        public int EfficiencyPercent => 50;
        public bool Blast => false;
        public bool RecyclesJunk => true;
        public bool Recovers(Chemical chemical) => true;
        public ResourceId Faction => new("ps","faction","security");
        public string SignalDescription => "";
    }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        ModuleStatReader.Register<ISpecialQuality>(plan, new("example", "module_stat_reader", "quality"),
            static s => new(0, 0, s.Quality), priority: 100);
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            w.Register(new ItemDefinition(new("example", "item", "special_module"), ShapeGrid.SingleCell, b => {
                var special = new SpecialModule();
                b.Add<ISpecialQuality>(special);
                b.Add<IFurnaceModule>(special);
            }));
            w.Register(new ItemDefinition(new("example","item","multifunction_module"), ShapeGrid.SingleCell, b => {
                var shared = new MultiModule();
                b.Add<IMachineModule>(shared); b.Add<IFurnaceModule>(shared);
                b.Add<ISolventRecovery>(shared); b.Add<IAlarmTransmitter>(shared);
            }));
        });
        plan.OnRegister(OutOfStockSign.Merchants, w => w.Register(new OutOfStockMerchantDefinition(
            new("example", "out_of_stock_merchant", "example_merchant"), "example_merchant", 1,
            _ => "Example Merchant", _ => true)));
        plan.OnRegister(ModuleAffixes.Definitions, writer =>
        {
            var definition = new ModuleAffixDefinition(Id);
            writer.Register(definition);
            writer.ReplaceMain(definition.OnMount, binding =>
            {
                var effect = new DynamicEffect(() => {
                    Refreshes++;
                    binding.SetModifier(new ModuleStatModifier(new ModuleStats(flat,0,0)));
                }, ItemPossession.AfterTransfer);
                Changed += effect.Invalidate;
                binding.OnRelease(() => { Changed -= effect.Invalidate; effect.Dispose(); });
                effect.Invalidate();
            });
            writer.ReplaceMain(definition.OnUnmount, _ => Unmounted++);
        });
    }
}
