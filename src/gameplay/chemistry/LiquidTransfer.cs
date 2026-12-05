using System;
using System.Runtime.ExceptionServices;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Chemistry;

/// <summary>A container with an internal process can discard its batch together with its visible liquid.</summary>
public interface ILiquidDiscardSource : IItemComponent
{
    bool CanDiscard { get; }
    bool TryDiscard();
}

/// <summary>Optional constraints on player pours. Treatment of an existing sample is independent.</summary>
public interface ILiquidPourPolicy : IItemComponent
{
    bool AcceptsPour { get; }
    bool RequiresWholePour { get; }
}

/// <summary>Context for inlet filtration or pour interception on a <see cref="LiquidBottleDefinition"/>.</summary>
public sealed class LiquidFilterTransferContext
{
    public IGameItem Source { get; }
    public IGameItem Target { get; }
    public GameLiquid Portion { get; }

    public LiquidFilterTransferContext(IGameItem source, IGameItem target, GameLiquid portion)
    {
        Source = source;
        Target = target;
        Portion = portion;
    }
}

public sealed class LiquidPourCommitContext
{
    public IGameItem Source { get; }
    public IGameItem Target { get; }
    public int TransferredMicroliters { get; }
    public int FilteredVolumeMicroliters { get; }
    public bool TargetWasEmpty { get; }

    public LiquidPourCommitContext(IGameItem source, IGameItem target, int transferredMicroliters,
        int filteredVolumeMicroliters, bool targetWasEmpty)
    {
        Source = source;
        Target = target;
        TransferredMicroliters = transferredMicroliters;
        FilteredVolumeMicroliters = filteredVolumeMicroliters;
        TargetWasEmpty = targetWasEmpty;
    }
}

/// <summary>A player-initiated pour between two items. Amounts are in microlitres before inlet filtration.</summary>
public static class LiquidTransfer
{
    public static Action FilterIncoming(IGameItem target, GameLiquid portion) =>
        FilterIncoming(null, target, portion);

    internal static Action FilterIncoming(IGameItem source, IGameItem target, GameLiquid portion) =>
        target?.Definition is LiquidBottleDefinition bottle
            ? bottle.FilterIncomingHandler.Value(new LiquidFilterTransferContext(source, target, portion))
            : DefaultFilterIncoming(target, portion);

    public static Action DefaultFilterIncoming(IGameItem target, GameLiquid portion)
    {
        if (target != null && target.TryGet<IWaterFilterSocket>(out var inlet) && inlet.Filter != null)
            return inlet.Filter.Prepare(portion, (chemical, requested) =>
            {
                int available = portion.GetAmount(chemical);
                int removed = Math.Clamp(requested, 0, available);
                portion.SetAmount(chemical, available - removed);
                return removed;
            });
        return null;
    }

    public static bool AcceptsPour(IGameItem item) =>
        !item.TryGet<ILiquidPourPolicy>(out var policy) || policy.AcceptsPour;

    public static int TransferAmount(IGameItem source, IGameItem target, int maximum = int.MaxValue) =>
        target?.Definition is LiquidBottleDefinition bottle
            ? bottle.TransferAmountHandler.Value(source, target, maximum)
            : DefaultTransferAmount(source, target, maximum);

    public static int DefaultTransferAmount(IGameItem source, IGameItem target, int maximum = int.MaxValue)
    {
        if (maximum <= 0 || source?.Lifecycle != ItemLifecycle.Alive || target?.Lifecycle != ItemLifecycle.Alive ||
            ReferenceEquals(source, target) || !source.TryGet<ILiquidContainer>(out var from) ||
            !target.TryGet<ILiquidContainer>(out var to) || ReferenceEquals(from, to) || !AcceptsPour(target)) return 0;
        var contents = from.Contents;
        if (contents.Catalog != to.Contents.Catalog) return 0;
        long free = target.TryGet<ILiquidCapacity>(out var cap) ? cap.Microlitres - to.Contents.Volume : long.MaxValue;
        long amount = Math.Min(maximum, Math.Min(contents.Volume, free));
        if (amount <= 0 || amount < contents.Volume && source.TryGet<ILiquidPourPolicy>(out var policy) && policy.RequiresWholePour) return 0;
        return (int)amount;
    }

    public static int Pour(IGameItem source, IGameItem target, int maximumMicrolitres = int.MaxValue)
    {
        if (maximumMicrolitres < 0) throw new ArgumentOutOfRangeException(nameof(maximumMicrolitres));
        int amount = TransferAmount(source, target, maximumMicrolitres);
        if (amount == 0) return 0;
        source.Runtime?.RequireMainThread();
        target.Runtime?.RequireMainThread();
        var from = source.Get<ILiquidContainer>();
        var to = target.Get<ILiquidContainer>();
        var first = from.Contents;
        var second = to.Contents;
        var remaining = new GameLiquid(first.Catalog);
        remaining.CopyFrom(first);
        var portion = new GameLiquid(first.Catalog, first.Temperature);
        LiquidPortion.Withdraw(remaining, amount, portion);

        Action consumeWear = FilterIncoming(source, target, portion);

        ExceptionDispatchInfo observerError = null;
        bool withdrawn = false;
        bool Withdraw()
        {
            try
            {
                return from.SetContents(remaining, () =>
                {
                    consumeWear?.Invoke();
                    return withdrawn = true;
                });
            }
            catch (Exception error) when (withdrawn)
            {
                // The source committed and its notification threw. Finish the accepted receipt first.
                observerError = ExceptionDispatchInfo.Capture(error);
                return true;
            }
        }
        bool emptyTarget = second.Volume == 0;
        bool hasLabel = source.TryGet<IWaterQualityLabel>(out var label);
        int declared = hasLabel ? label.DisplayPurity : 9850;
        bool exposed = hasLabel && label.Exposed;
        bool tested = hasLabel && label.StripTested;
        int receivingClaim = target.TryGet<IWaterQualityLabel>(out var receiving) ? receiving.DisplayPurity : 9850;
        bool transferred;
        if (portion.Volume == 0) transferred = Withdraw();
        else
        {
            var mixed = LiquidThermodynamics.Mix(second, portion);
            try { transferred = to.SetContents(mixed, Withdraw); }
            catch (Exception error) when (withdrawn)
            {
                // Both samples committed. Publish their inspection state before propagating an observer failure.
                observerError = ExceptionDispatchInfo.Capture(observerError == null ? error :
                    new AggregateException(observerError.SourceException, error));
                transferred = true;
            }
        }
        if (transferred)
        {
            if (portion.Volume > 0)
            {
                receiving?.SetLabel(emptyTarget ? declared : receivingClaim, emptyTarget && exposed);
                if (receiving != null) receiving.StripTested = emptyTarget && tested &&
                    (exposed || WaterQualityLabel.MatchesPurity(to.Contents, declared));
            }
            if (hasLabel)
            {
                int emptyPurity = label is WaterQualityLabel customLabel ? customLabel.DefaultDeclaredPurity : 9850;
                if (remaining.Volume == 0) label.SetLabel(emptyPurity, false);
                else label.StripTested = tested && (exposed || WaterQualityLabel.MatchesPurity(from.Contents, declared));
            }
            if (source.Definition is LiquidBottleDefinition sourceDef || target.Definition is LiquidBottleDefinition)
            {
                int filteredVolume = portion.Volume > int.MaxValue ? int.MaxValue : (int)portion.Volume;
                var commit = new LiquidPourCommitContext(source, target, amount, filteredVolume, emptyTarget);
                if (source.Definition is LiquidBottleDefinition srcBottle) srcBottle.AfterPourHandler.Value(commit);
                if (target.Definition is LiquidBottleDefinition dstBottle) dstBottle.AfterPourHandler.Value(commit);
            }
        }
        observerError?.Throw();
        return transferred ? amount : 0;
    }
}

/// <summary>Mounted on targets that accept a player pouring another item into them.</summary>
public interface ILiquidPourTarget : IItemDropTarget { }

public sealed class LiquidPourTarget : ItemComponent, ILiquidPourTarget
{
    public ItemDropHandlers OnDropItem { get; }
    public LiquidPourTarget() => OnDropItem = new ItemDropHandlers(this, TryDrop, AcceptsDrop);
    public static void Register(ItemBuilder builder)
    {
        var target = new LiquidPourTarget();
        builder.Add<ILiquidPourTarget>(target);
        builder.Add<IItemDropTarget>(target);
    }
    private static bool Draws(IGameItem tool) => tool?.TryGet<LiquidDropper>(out _) == true &&
        tool.TryGet<ILiquidContainer>(out var dropper) && dropper.Contents.Volume == 0;
    public bool AcceptsDrop(IGameItem item) => Draws(item) ? LiquidTransfer.TransferAmount(Owner, item) > 0 :
        LiquidTransfer.TransferAmount(item, Owner) > 0;

    public bool TryDrop(IGameItem tool)
    {
        if (tool == null) return false;
        bool drawing = Draws(tool);
        var amount = drawing ? LiquidTransfer.Pour(Owner, tool) : LiquidTransfer.Pour(tool, Owner);
        if (amount <= 0) return false;
        ResourceId clip = tool.TryGet<LiquidDropper>(out _) ? (drawing ? PourSound.Draw : PourSound.Pour) :
            tool.TryGet<PourSound>(out var sound) ? sound.Clip : PourSound.Pour;
        ItemSound.Play(tool, clip);
        return true;
    }
}

public sealed class PlasticBottleSound : ItemComponent, IItemHandlingSound
{
    private bool Full => Owner.Get<ILiquidContainer>().Contents.Volume * 100 / Owner.Get<ILiquidCapacity>().Microlitres > 10;
    public static readonly ResourceId FullPickup = new("ps", "sound", "full_plastic_bottle_drag");
    public static readonly ResourceId EmptyPickup = new("ps", "sound", "empty_plastic_bottle_drag");
    public static readonly ResourceId FullDrop = new("ps", "sound", "full_plastic_bottle_drop");
    public static readonly ResourceId EmptyDrop = new("ps", "sound", "empty_plastic_bottle_drop");
    public ResourceId PickUp => Full ? FullPickup : EmptyPickup;
    public ResourceId PutDown => Full ? FullDrop : EmptyDrop;
}

/// <summary>An empty dropper draws from the item it is used on.</summary>
public sealed class LiquidDropper : ISharableComponent { }

public sealed class PourSound : ISharableComponent
{
    public static readonly ResourceId Pour = new("ps", "sound", "pour_water2");
    public static readonly ResourceId Draw = new("ps", "sound", "injector_use");
    public ResourceId Clip { get; }
    public PourSound(ResourceId clip) => Clip = clip;
}
