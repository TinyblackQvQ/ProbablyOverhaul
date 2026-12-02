using System;
using System.Threading;
using System.Collections.Generic;
using ProbablyOverhaul.Events;

namespace ProbablyOverhaul.Runtime;

/// <summary>The runtime host creates this on its main thread. No queue or implicit thread switching.</summary>
public sealed class ItemRuntimeContext : Components.ComponentHost
{
    public int MainThreadId { get; }
    public IEventBus Events { get; }
    public RuntimeLoop Loop { get; }
    public ItemRuntimeContext(IEventBus events) : this(events, 50) { }
    public ItemRuntimeContext(IEventBus events, double initialTicksPerSecond)
    {
        Events = events ?? throw new ArgumentNullException(nameof(events));
        MainThreadId = Thread.CurrentThread.ManagedThreadId;
        Loop = new RuntimeLoop(this, initialTicksPerSecond);
    }
    private LinkedList<Action> pending = new();
    private LinkedList<Action> ready = new();
    private bool dispatching;

    /// <summary>Post one action to the next main-thread frame. Dispose the handle to cancel on unmount.</summary>
    public IDisposable NextFrame(Action action)
    {
        RequireMainThread();
        return new FrameAction(this, pending.AddLast(action ?? throw new ArgumentNullException(nameof(action))));
    }

    public void AdvanceFrame()
    {
        RequireMainThread();
        if (dispatching || (pending.Count == 0 && ready.Count == 0)) return;
        if (ready.Count == 0) (pending, ready) = (ready, pending);
        dispatching = true;
        try
        {
            while (ready.First is { } node)
            {
                ready.RemoveFirst();
                var action = node.Value;
                node.Value = null;
                action();
            }
        }
        finally { dispatching = false; }
    }

    private sealed class FrameAction : IDisposable
    {
        private readonly LinkedListNode<Action> node;
        private readonly ItemRuntimeContext runtime;
        internal FrameAction(ItemRuntimeContext runtime, LinkedListNode<Action> node)
        {
            this.runtime = runtime;
            this.node = node;
        }
        public void Dispose()
        {
            runtime.RequireMainThread();
            node.List?.Remove(node);
            node.Value = null;
        }
    }

    public void RequireMainThread()
    {
        if (Thread.CurrentThread.ManagedThreadId != MainThreadId)
            throw new InvalidOperationException("This operation requires the runtime host's main thread.");
    }
}
