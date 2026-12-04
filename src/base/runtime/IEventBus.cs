using System;

namespace ProbablyOverhaul.Events;

/// <summary>A publisher can expose subscription without granting its callers a publish operation.</summary>
public interface IEventSource<T>
{
    IDisposable Subscribe(Action<T> handler);
}

public interface IEventChannel<T> : IEventSource<T>
{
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
