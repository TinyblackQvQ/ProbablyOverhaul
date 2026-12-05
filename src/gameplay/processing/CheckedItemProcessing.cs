using System;
using System.Diagnostics;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

public enum ItemProcessMode { Preview, Execute }

public static class CheckedItemProcessing
{
    /// <summary>Bind one rule for both calls. Preview stops before resource draws, random rolls and mutations.</summary>
    public static void AddCheckedProcessor(this ItemBuilder builder, Func<ItemProcessTrigger, ItemProcessMode, ProcessCheck> process)
        => builder.AddCheckedProcessor(new DelegateProcessor(process ?? throw new ArgumentNullException(nameof(process))));

    public static void AddCheckedProcessor(this ItemBuilder builder, ICheckedItemProcessor processor)
    {
        builder.Add<IItemProcessor>(processor);
        builder.Add<ICheckedItemProcessor>(processor);
        if (!(processor is IItemInfoProvider)) builder.AddDefaultInfo(processor, new ProcessInfo(processor));
    }

    private sealed class ProcessInfo : IItemInfoProvider
    {
        private readonly ICheckedItemProcessor processor;
        private MachineStatusText info;
        internal ProcessInfo(ICheckedItemProcessor processor) => this.processor = processor;
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) =>
            info.Build(context.Item, processor).Write(context.View, output);
    }

    private sealed class DelegateProcessor : ICheckedItemProcessor, IItemInfoProvider
    {
        private MachineStatusText info;
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) => info.Build(context.Item, this).Write(context.View, output);
        private readonly Func<ItemProcessTrigger, ItemProcessMode, ProcessCheck> process;
        internal DelegateProcessor(Func<ItemProcessTrigger, ItemProcessMode, ProcessCheck> process) => this.process = process;
        public ProcessCheck CheckProcess(ItemProcessTrigger trigger) => process(trigger, ItemProcessMode.Preview);
        public ProcessCheck TryProcess(ItemProcessTrigger trigger) => process(trigger, ItemProcessMode.Execute);
        public bool ProcessOnce(ItemProcessTrigger trigger) => TryProcess(trigger).CanRun;
    }
}

internal struct MachineStatusText
{
    private long recheckAt;
    private int version;
    private ItemInfo row;

    internal ItemInfo Build(IGameItem item, ICheckedItemProcessor machine)
    {
        if (!item.TryGet<IItemProcessor>(out var active) || !ReferenceEquals(active, machine)) return default;
        int current = item.Components.InformationVersion;
        long now = Stopwatch.GetTimestamp();
        if (recheckAt == 0 || current != version || now >= recheckAt)
        {
            row = new ItemInfo(MachineStatusRow.From(machine.CheckProcess(ItemProcessTrigger.Overnight)));
            version = current;
            // Nested stock, power sources or external rules may change without a write to the host.
            recheckAt = now + Stopwatch.Frequency;
        }
        return row;
    }
}
