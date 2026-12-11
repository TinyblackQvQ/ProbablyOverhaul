using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;

internal static class SlotlessPurifierChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(error => throw error);
        foreach (int count in new[] { 0, PurifierDefinition.ContainerIndex + 1 })
        {
            var content = new ContentRegistration(new ItemRegistry(), bus);
            content.Load(new ContentMod[] { new BaseGameContent(), new SlotlessMod(count) });
            using var machine = content.ItemFactory.Create(PurifierRules.PurifierId);
            var art = machine.Get<IItemSpriteVariant>();
            var standard = new ShopSpriteReference("Items/items_tool2", "purifier").Id;
            check(art.Art.Id.Equals(standard), "An independent machine without a container slot uses the empty purifier artwork.");
            machine.Components.NotifyInformationChanged();
            check(art.Art.Id.Equals(standard), "Refreshing a machine without a container slot preserves its default artwork.");
        }
    }

    private sealed class SlotlessMod : ContentMod
    {
        private readonly int count;
        internal SlotlessMod(int count) : base("slotless") => this.count = count;
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnPostRegister(BuiltInFlows.Items, writer =>
                writer.Items.Get(PurifierRules.PurifierId).Extend(builder => builder.Set<IPurifierMachine>(new SlotlessMachine(count))));
    }

    private sealed class SlotlessMachine : ItemComponent, IPurifierMachine
    {
        public int SlotCount { get; }
        internal SlotlessMachine(int count) => SlotCount = count;
        public ISlotBase GetSlot(int index) => index >= 0 && index < SlotCount ? null : throw new ArgumentOutOfRangeException(nameof(index));
        public int LastRemovedMicroliters => 0;
        public int UnplacedItemCount => 0;
        public int RunNightlyCycle() => 0;
        public bool TryTakeUnplacedItem(int index, out IGameItem item) { item = null; return false; }
        public bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) => false;
        public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) => false;
        public bool TryExportItem(int index, out IGameItem item, string side = null) { item = null; return false; }
    }
}
