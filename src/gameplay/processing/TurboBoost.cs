using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Opts an item's processor into standalone turbo activations.</summary>
public interface ITurboBoostTarget : IItemComponent { }

/// <summary>Marks tools that activate a machine's turbo cycle and are excluded from printer stock.</summary>
public interface ITurboBooster : IItemTargetTool { }

/// <summary>Exposes read-only charge state for accumulating turbo boosters.</summary>
public interface ITurboBoosterCharge : IItemComponent
{
    long Charge { get; }
    int ChargeThreshold { get; }
    int ChargeRate { get; }
    bool AccumulatesCharges { get; }
}

public static class TurboBoost
{
    public static bool IsEligible(IGameItem target) =>
        TryGetProcessor(target, out _);

    private static bool TryGetProcessor(IGameItem target, out IItemProcessor processor)
    {
        processor = null;
        return target?.Lifecycle == ItemLifecycle.Alive && target.TryGet<ITurboBoostTarget>(out _) &&
            target.TryGet(out processor);
    }

    private static ProcessCheck CheckAccess(IGameItem tool, IGameItem target, Func<IGameItem, bool> isOwned,
        Func<IGameItem, bool> canHostDraw, out IItemProcessor processor)
    {
        if (isOwned == null) throw new ArgumentNullException(nameof(isOwned));
        if (canHostDraw == null) throw new ArgumentNullException(nameof(canHostDraw));
        processor = null;
        if (tool?.Lifecycle != ItemLifecycle.Alive) return ProcessCheck.BlockedKey("turbo_unavailable");
        if (!TryGetProcessor(target, out processor)) return ProcessCheck.BlockedKey("turbo_ineligible");
        target.Runtime?.RequireMainThread();
        if (!isOwned(tool)) return ProcessCheck.BlockedKey("turbo_tool_owner");
        if (!isOwned(target)) return ProcessCheck.BlockedKey("turbo_target_owner");
        if (!canHostDraw(target)) return ProcessCheck.BlockedKey("turbo_power");
        return ProcessCheck.Ready();
    }

    public static ProcessCheck CheckTarget(IGameItem tool, IGameItem target, Func<IGameItem, bool> isOwned,
        Func<IGameItem, bool> canHostDraw)
    {
        var access = CheckAccess(tool, target, isOwned, canHostDraw, out var processor);
        if (!access.CanRun) return access;
        return processor is ICheckedItemProcessor checkedProcessor
            ? checkedProcessor.CheckProcess(ItemProcessTrigger.TurboBoost)
            : ProcessCheck.ReadyKey("turbo_on_use");
    }

    /// <summary>Called by a ready booster. Consume the tool or its charge only after a successful result.</summary>
    public static ProcessCheck ProcessTarget(IGameItem tool, IGameItem target, Func<IGameItem, bool> isOwned,
        Func<IGameItem, bool> canHostDraw)
    {
        var access = CheckAccess(tool, target, isOwned, canHostDraw, out var processor);
        if (!access.CanRun) return access;
        if (processor is ICheckedItemProcessor checkedProcessor) return checkedProcessor.TryProcess(ItemProcessTrigger.TurboBoost);
        return processor.ProcessOnce(ItemProcessTrigger.TurboBoost) ? ProcessCheck.Ready() : ProcessCheck.BlockedKey("turbo_declined");
    }

    public static bool TryProcessTarget(IGameItem tool, IGameItem target, Func<IGameItem, bool> isOwned,
        Func<IGameItem, bool> canHostDraw) => ProcessTarget(tool, target, isOwned, canHostDraw).CanRun;
}
