using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Scenes;

public interface IWindow
{
    void Mount(WindowHost host);
    void Unmount();
}

public interface IWindowFocus
{
    void BringToFront();
}

public interface IWindowScene : IScene
{
    WindowHost Windows { get; }
}

/// <summary>Window factories and open instances belong to one scene entry.</summary>
public class WindowHost : IDisposable
{
    private readonly List<IWindow> stack = new();
    private readonly Dictionary<ResourceId, Func<IWindow>> factories = new();
    private readonly Dictionary<ResourceId, IWindow> named = new();
    private sealed class Tick { internal IUpdatable Target; }
    private Tick[] updates = Array.Empty<Tick>();
    private bool disposing, disposed;

    public void Update(double elapsedSeconds)
    {
        foreach (var entry in updates) entry.Target?.OnUpdate(elapsedSeconds);
    }
    public IWindowScene Scene { get; }
    private readonly Action raiseLayer;
    private readonly Func<Action, Action> coalesceUi;
    public WindowHost(IWindowScene scene, Action raiseLayer = null)
        : this(scene, raiseLayer, null) { }
    public WindowHost(IWindowScene scene, Action raiseLayer, Func<Action, Action> coalesceUi)
    {
        Scene = scene ?? throw new ArgumentNullException(nameof(scene));
        this.raiseLayer = raiseLayer;
        this.coalesceUi = coalesceUi;
    }

    /// <summary>Wrap a UI invalidation callback so bursts raised during fixed-step simulation flush once per frame.</summary>
    public Action Coalesce(Action refresh)
    {
        if (refresh == null) throw new ArgumentNullException(nameof(refresh));
        return coalesceUi != null ? coalesceUi(refresh) : refresh;
    }

    public bool IsMounted(IWindow window) => Index(window) >= 0;
    public IWindow Top => stack.Count == 0 ? null : stack[stack.Count - 1];
    public int Count => stack.Count;
    public IWindow this[int index] => stack[index];
    public event Action<IWindow> Opened;
    public event Action<IWindow> Closed;

    /// <summary>Later scene extensions can replace a factory. Open instances keep their lifetime.</summary>
    public void Register(ResourceId id, Func<IWindow> factory)
    {
        RequireActive();
        if (id.Kind != "window") throw new ArgumentException("A window ID is required.", nameof(id));
        factories[id] = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    public bool IsRegistered(ResourceId id) => factories.ContainsKey(id);
    public bool TryGetOpen(ResourceId id, out IWindow window) => named.TryGetValue(id, out window);
    public bool IsOpen(ResourceId id) => named.ContainsKey(id);

    public IWindow Open(ResourceId id)
    {
        RequireActive();
        if (named.TryGetValue(id, out var active)) { Focus(active); return active; }
        if (!factories.TryGetValue(id, out var create)) throw new KeyNotFoundException(id.FullId);
        var window = create() ?? throw new InvalidOperationException("Empty window factory: " + id);
        if (Index(window) >= 0) throw new InvalidOperationException("This window instance is already mounted.");
        named.Add(id, window);
        try { Mount(window); }
        catch
        {
            if (named.TryGetValue(id, out var pending) && ReferenceEquals(pending, window)) named.Remove(id);
            throw;
        }
        return window;
    }

    /// <summary>Mount a distinct instance, for example one inventory window per item.</summary>
    public void Mount(IWindow window)
    {
        RequireActive();
        if (window == null) throw new ArgumentNullException(nameof(window));
        if (Focus(window)) return;
        raiseLayer?.Invoke();
        stack.Add(window);
        if (window is IUpdatable target)
        {
            Array.Resize(ref updates, updates.Length + 1);
            updates[updates.Length - 1] = new Tick { Target = target };
        }
        try
        {
            window.Mount(this);
            Opened?.Invoke(window);
        }
        catch (Exception error)
        {
            try { Close(window); } catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
    }

    public bool Focus(IWindow window)
    {
        int index = Index(window);
        if (index < 0) return false;
        if (index != stack.Count - 1) { stack.RemoveAt(index); stack.Add(window); }
        raiseLayer?.Invoke();
        if (window is IWindowFocus view) view.BringToFront();
        return true;
    }

    public bool Close(ResourceId id) => named.TryGetValue(id, out var window) && Close(window);
    public bool CloseTop() => Close(Top);
    public bool Close(IWindow window)
    {
        int index = Index(window);
        if (index < 0) return false;
        stack.RemoveAt(index);
        if (window is IUpdatable)
        {
            var tick = Array.Find(updates, e => ReferenceEquals(e.Target, window));
            tick.Target = null;
            updates = Array.FindAll(updates, e => e.Target != null);
        }
        ResourceId? key = null;
        foreach (var entry in named)
            if (ReferenceEquals(entry.Value, window)) { key = entry.Key; break; }
        if (key.HasValue) named.Remove(key.Value);
        try { window.Unmount(); }
        finally { Closed?.Invoke(window); }
        return true;
    }

    private int Index(IWindow window)
    {
        for (int i = stack.Count - 1; i >= 0; i--) if (ReferenceEquals(window, stack[i])) return i;
        return -1;
    }
    private void RequireActive()
    {
        if (disposed || disposing) throw new ObjectDisposedException(nameof(WindowHost));
    }
    public void Dispose()
    {
        if (disposed || disposing) return;
        disposing = true;
        List<Exception> errors = null;
        while (stack.Count > 0)
        {
            try { CloseTop(); } catch (Exception error) { (errors ??= new()).Add(error); }
        }
        factories.Clear();
        Opened = null;
        Closed = null;
        disposed = true;
        disposing = false;
        if (errors != null) throw new AggregateException(errors);
    }
}
