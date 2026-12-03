using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

public enum ItemProcessTrigger { Overnight, TurboBoost }

/// <summary>Performs one step and returns true when it advances the item. For a turbo activation the processor
/// owns the whole step, including any required early work. Check inputs before spending resources,
/// and leave the item unchanged when declining a turbo activation.</summary>
public interface IItemProcessor : IItemComponent
{
    bool ProcessOnce(ItemProcessTrigger trigger);
}

public readonly struct ProcessCheck
{
    public bool CanRun { get; }
    public string Message { get; }
    public string MessageKey { get; }
    public string Argument { get; }
    private ProcessCheck(bool canRun, string message, string key = null, string argument = null)
    { CanRun = canRun; Message = message; MessageKey = key; Argument = argument; }
    public string ResolveMessage(Func<string, string> translate) =>
        MessageKey == null ? Message : Format(translate?.Invoke(MessageKey) ?? Message ?? MessageKey, Argument);
    internal static string Format(string template, string argument) => argument == null ? template : string.Format(template, argument);
    public static ProcessCheck ReadyKey(string key, string argument = null) => new(true, null, key, argument);
    public static ProcessCheck BlockedKey(string key, string argument = null) => new(false, null, key, argument);
    public static ProcessCheck Ready(string message = "") => new(true, message);
    public static ProcessCheck Blocked(string reason, string messageKey = null) => new(false, reason, messageKey);
}

/// <summary>Optional on the registered processor. Checking reads the current inputs without advancing
/// the item. Execution checks those inputs again and can report a failure at the point of consumption.</summary>
public interface ICheckedItemProcessor : IItemProcessor
{
    ProcessCheck CheckProcess(ItemProcessTrigger trigger);
    ProcessCheck TryProcess(ItemProcessTrigger trigger);
}

/// <summary>Settle overnight power generation before equipment reads the power available that night.</summary>
public interface INightPowerGenerator : IItemComponent { void SettleNightPower(); }

public interface IEarlyItemProcessor : IItemComponent
{
    void ProcessEarly(ItemProcessTrigger trigger);
}

public interface ILateNightProcessor : IItemComponent
{
    void ProcessLateNight();
}

/// <summary>The session supplies a fresh, distinct snapshot of owned items for each pass, including nested items.
/// World services and transfers can change the next pass's participants. The dispatcher retains no items.</summary>
public static class NightItemProcessing
{
    public static void RunBeforePower(IReadOnlyList<IGameItem> ownedItems) =>
        Run<INightPowerGenerator>(ownedItems, generator => generator.SettleNightPower());

    public static void RunEarly(IReadOnlyList<IGameItem> ownedItems) =>
        Run<IEarlyItemProcessor>(ownedItems, processor => processor.ProcessEarly(ItemProcessTrigger.Overnight));

    public static void RunNormal(IReadOnlyList<IGameItem> ownedItems) =>
        Run<IItemProcessor>(ownedItems, processor => processor.ProcessOnce(ItemProcessTrigger.Overnight));

    internal static void ProcessNormalItem(IGameItem item) =>
        Process<IItemProcessor>(item, processor => processor.ProcessOnce(ItemProcessTrigger.Overnight));

    public static void RunLate(IReadOnlyList<IGameItem> ownedItems) =>
        Run<ILateNightProcessor>(ownedItems, processor => processor.ProcessLateNight());

    private static void Run<T>(IReadOnlyList<IGameItem> items, Action<T> process) where T : class, IItemComponent
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        for (int i = 0; i < items.Count; i++)
            Process(items[i], process);
    }

    private static void Process<T>(IGameItem item, Action<T> process) where T : class, IItemComponent
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || !item.TryGet<T>(out var processor)) return;
        item.Runtime?.RequireMainThread();
        process(processor);
    }
}
