using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Items;

/// <summary>Root inventories resolve title when accepting an item. Nested SlotStorage inherits the container's title.</summary>
public interface IItemPossessionSource : ISlotStorageOwner
{
    ItemPossession GetPossession(IGameItem item);
}

/// <summary>Additional physical items retained by an inventory while awaiting placement. These also transfer with the container.</summary>
public interface IUnplacedItemContents : IItemComponent
{
    IEnumerable<IGameItem> UnplacedItems { get; }
}

/// <summary>A reusable effect identity. Share its definition across items; each instance has its own activation state.</summary>
public sealed class HeldItemEffect
{
    public bool IsActive(IGameItem item) => item?.Components.ActiveHeldEffects?.Contains(this) == true;
    public void SetActive(IGameItem item, bool active)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        item.Runtime?.RequireMainThread();
        if (item.Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(item));
        var components = item.Components;
        if (active == IsActive(item)) return;
        using var transfer = ItemPossession.BeginTransfer();
        if (active) (components.ActiveHeldEffects ??= new()).Add(this);
        else components.ActiveHeldEffects.Remove(this);
        components.Possession?.Adjust(this, active ? 1 : -1);
        components.NotifyInformationChanged();
    }
}

/// <summary>One owner's possession index. Bind definitions and effect objects once, then query them directly.</summary>
public sealed class ItemPossession
{
    private readonly Dictionary<object, int> counts = new();
    private readonly Dictionary<object, List<Watch>> watches = new();
    private bool closed;
    /// <summary>The actor holding title, including through nested inventories. Released with this index.</summary>
    public IComponentHost Owner { get; private set; }
    public ItemPossession(IComponentHost owner = null) => Owner = owner;
    internal Action<Exception> ReportListenerError;
    public bool Contains(IGameItem item) => !closed && item != null && ReferenceEquals(item.Components.Possession, this);
    public int Count(ItemDefinition definition) => GetCount(definition);
    public int Count(HeldItemEffect effect) => GetCount(effect);
    private int GetCount(object key) => counts.TryGetValue(key, out int count) ? count : 0;

    /// <summary>Reports the current value immediately, then only changes of presence after a transfer commits.
    /// Dispose the subscription when the consumer unloads. Use the player's thread for subscriptions and transfers.</summary>
    public IDisposable Observe(IGameItem item, Action<bool> changed) => Subscribe(item?.Components, changed);
    public IDisposable Observe(ItemDefinition definition, Action<bool> changed) => Subscribe(definition, changed);
    public IDisposable Observe(HeldItemEffect effect, Action<bool> changed) => Subscribe(effect, changed);

    private IDisposable Subscribe(object key, Action<bool> changed)
    {
        if (closed) throw new ObjectDisposedException(nameof(ItemPossession));
        if (key == null || changed == null) throw new ArgumentNullException(key == null ? nameof(key) : nameof(changed));
        if (!watches.TryGetValue(key, out var group)) watches.Add(key, group = new());
        var watch = new Watch(this, key, changed);
        group.Add(watch);
        try { watch.Deliver(true); return watch; }
        catch { watch.Dispose(); throw; }
    }

    internal void Adjust(object key, int delta)
    {
        if (closed) return;
        int count = GetCount(key) + delta;
        if (count == 0) counts.Remove(key);
        else counts[key] = count;
        if (count == 0 || count == 1 && delta > 0) Schedule(key);
    }

    private void Schedule(object key)
    {
        if (watches.Count == 0 || !watches.TryGetValue(key, out var group)) return;
        foreach (var watch in group)
            if (!watch.Queued) { watch.Queued = true; (pending ??= new()).Add(watch.Flush); }
    }

    /// <summary>Custom inventories call this at admission/export. A container transfers its current direct children recursively.
    /// SlotStorage calls it automatically. Never call it during a read or from an inventory enumerator.</summary>
    public static void Transfer(IGameItem item, ItemPossession destination)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        item.Runtime?.RequireMainThread();
        using var transfer = BeginTransfer();
        Assign(item, destination?.closed == true || item.Lifecycle == ItemLifecycle.Destroyed ? null : destination);
    }

    private static void Assign(IGameItem item, ItemPossession next)
    {
        if (item.Lifecycle == ItemLifecycle.Destroyed) next = null;
        var components = item.Components;
        var previous = components.Possession;
        if (ReferenceEquals(previous, next)) return;
        components.Possession = next;
        previous?.Adjust(item.Definition, -1);
        next?.Adjust(item.Definition, 1);
        previous?.Schedule(components);
        next?.Schedule(components);
        if (components.ActiveHeldEffects is { } effects)
            foreach (var effect in effects) { previous?.Adjust(effect, -1); next?.Adjust(effect, 1); }
        if (item.Components.Contents?.PhysicalChildren is { } contents)
            foreach (var child in contents) Assign(child, next);
        if (item.TryGet<IUnplacedItemContents>(out var reserve))
            foreach (var child in reserve.UnplacedItems) Assign(child, next);
    }

    [ThreadStatic] private static int depth;
    [ThreadStatic] private static List<Action> pending;
    [ThreadStatic] private static bool delivering;
    internal static bool TransferInProgress => depth != 0 || delivering;

    /// <summary>Run on the calling thread once the outer inventory operation (including rollback) finishes.
    /// Effects coalesce repeated invalidations before scheduling.</summary>
    public static void AfterTransfer(Action action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        if (TransferInProgress) (pending ??= new()).Add(action);
        else action();
    }

    /// <summary>Group both sides of a synchronous handoff and its rollback. Dispose on the same thread before returning.</summary>
    public static TransferScope BeginTransfer() { depth++; return new TransferScope(true); }
    public ref struct TransferScope
    {
        private bool entered;
        internal TransferScope(bool entered) => this.entered = entered;
        public void Dispose()
        {
            if (!entered) return;
            entered = false;
            if (--depth != 0 || delivering || pending == null) return;
            delivering = true;
            List<Exception> errors = null;
            try
            {
                for (int i = 0; i < pending.Count; i++)
                {
                    try { pending[i](); }
                    catch (Exception error) { (errors ??= new()).Add(error); }
                }
            }
            finally { pending = null; delivering = false; }
            if (errors != null) throw new AggregateException("An inventory transfer listener failed.", errors);
        }
    }

    private sealed class Watch : IDisposable
    {
        private ItemPossession owner;
        private object key;
        private Action<bool> changed;
        private bool last;
        internal bool Queued;
        internal readonly Action Flush;
        internal Watch(ItemPossession owner, object key, Action<bool> changed)
        {
            this.owner = owner; this.key = key; this.changed = changed;
            Flush = () => { Queued = false; Deliver(false); };
        }
        internal void Deliver(bool initial)
        {
            if (owner == null) return;
            bool value = !owner.closed && (key is ItemComponents item ? ReferenceEquals(item.Possession, owner) : owner.GetCount(key) > 0);
            if (!initial && last == value) return;
            last = value;
            var report = owner.ReportListenerError;
            try { changed(value); }
            catch (Exception error) when (!initial && report != null) { report(error); }
        }
        public void Dispose()
        {
            if (owner == null) return;
            var group = owner.watches[key];
            group.Remove(this);
            if (group.Count == 0) owner.watches.Remove(key);
            Release();
        }
        internal void Release() { owner = null; key = null; changed = null; }
    }

    internal void Close()
    {
        if (closed) return;
        closed = true;
        Owner = null;
        counts.Clear();
        var remaining = new List<Watch>();
        foreach (var group in watches.Values) remaining.AddRange(group);
        List<Exception> errors = null;
        foreach (var watch in remaining)
        {
            try { watch.Deliver(false); }
            catch (Exception error) { (errors ??= new()).Add(error); }
            finally { watch.Release(); }
        }
        watches.Clear();
        ReportListenerError = null;
        if (errors != null) throw new AggregateException("Possession listener failed during player cleanup.", errors);
    }
}
