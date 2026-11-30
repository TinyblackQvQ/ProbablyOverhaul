using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Events;

/// <summary>A publisher can expose subscription without granting its callers a publish operation.</summary>
public interface IEventSource<T>
{
    IDisposable Subscribe(Action<T> handler);
}

public interface IEventChannel<T>
{
    IDisposable Subscribe(Action<T> handler);
    void Unsubscribe(Action<T> handler);
    void Publish(T message);
}

public interface IEventBus : IDisposable
{
    IEventChannel<T> GetEvent<T>();
    IDisposable Subscribe<T>(Action<T> handler);
    void Unsubscribe<T>(Action<T> handler);
    void Publish<T>(T message);
}

/// <summary>Synchronous delivery on the calling thread. Single-threaded use is required; no automatic runtime/Unity thread dispatch.</summary>
public sealed class EventBus : IEventBus
{
    private readonly Dictionary<Type, IDisposable> channels = new Dictionary<Type, IDisposable>();
    private Action<Exception> reportError;
    private bool disposed;
    public EventBus(Action<Exception> reportHandlerException)
    { reportError = reportHandlerException ?? throw new ArgumentNullException(nameof(reportHandlerException)); }
    public IEventChannel<T> GetEvent<T>()
    {
        EnsureOpen();
        if (!channels.TryGetValue(typeof(T), out var channel))
        { channel = new EventChannel<T>(reportError); channels.Add(typeof(T), channel); }
        return (IEventChannel<T>)channel;
    }
    public IEventSource<T> GetSource<T>() => (IEventSource<T>)GetEvent<T>();
    public IDisposable Subscribe<T>(Action<T> handler) => GetEvent<T>().Subscribe(handler);
    public void Unsubscribe<T>(Action<T> handler)
    {
        EnsureOpen();
        if (channels.TryGetValue(typeof(T), out var channel)) ((IEventChannel<T>)channel).Unsubscribe(handler);
    }
    public void Publish<T>(T message)
    {
        EnsureOpen();
        if (channels.TryGetValue(typeof(T), out var channel)) ((IEventChannel<T>)channel).Publish(message);
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var channel in channels.Values) channel.Dispose();
        channels.Clear();
        reportError = null;
    }
    private void EnsureOpen() { if (disposed) throw new ObjectDisposedException(nameof(EventBus)); }

    internal sealed class EventChannel<T> : IEventChannel<T>, IEventSource<T>, IDisposable
    {
        private sealed class Listener
        {
            internal readonly Action<T> Handler;
            internal Listener(Action<T> handler) { Handler = handler; }
        }
        private sealed class Subscription : IDisposable
        {
            private EventChannel<T> channel;
            private Listener listener;
            internal Subscription(EventChannel<T> channel, Listener listener) { this.channel = channel; this.listener = listener; }
            public void Dispose()
            {
                var owner = channel;
                if (owner == null) return;
                var entry = listener;
                channel = null; listener = null;
                owner.Remove(entry);
            }
        }
        private Listener[] listeners = Array.Empty<Listener>();
        private Action<Exception> reportError;
        private bool disposed;
        internal EventChannel(Action<Exception> reportError) { this.reportError = reportError; }
        public IDisposable Subscribe(Action<T> handler)
        {
            EnsureOpen();
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            var entry = new Listener(handler);
            var next = new Listener[listeners.Length + 1];
            Array.Copy(listeners, next, listeners.Length);
            next[next.Length - 1] = entry;
            listeners = next;
            return new Subscription(this, entry);
        }
        public void Unsubscribe(Action<T> handler)
        {
            EnsureOpen();
            for (int i = listeners.Length - 1; i >= 0; i--)
                if (listeners[i].Handler == handler) { RemoveAt(i); return; }
        }
        private void Remove(Listener entry)
        {
            if (disposed) return;
            for (int i = 0; i < listeners.Length; i++)
                if (ReferenceEquals(listeners[i], entry)) { RemoveAt(i); return; }
        }
        private void RemoveAt(int index)
        {
            if (listeners.Length == 1) { listeners = Array.Empty<Listener>(); return; }
            var next = new Listener[listeners.Length - 1];
            Array.Copy(listeners, 0, next, 0, index);
            Array.Copy(listeners, index + 1, next, index, next.Length - index);
            listeners = next;
        }
        public void Publish(T message)
        {
            EnsureOpen();
            var snapshot = listeners;
            var reporter = reportError;
            foreach (var entry in snapshot)
            {
                try { entry.Handler(message); }
                catch (Exception error) { reporter(error); }
            }
        }
        public void Dispose() { disposed = true; listeners = Array.Empty<Listener>(); reportError = null; }
        private void EnsureOpen() { if (disposed) throw new ObjectDisposedException("EventChannel"); }
    }
}
