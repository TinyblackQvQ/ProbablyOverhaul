using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Story;

/// <summary>Subscriptions belong to this mount. State survives scene changes until Finish is called.</summary>
public sealed class StoryEventScope
{
    private readonly StoryEventHost host;
    private readonly List<IDisposable> subscriptions = new();
    private bool active = true;
    private bool mounting = true;
    private bool finishRequested;
    internal IStoryEvent Instance { get; }
    public ResourceId Id { get; }
    private readonly JObject local;
    public JObject State { get { RequireActive(); return local; } }
    public T Scene<T>() where T : class
    {
        RequireActive();
        return host.SceneContext as T ?? throw new InvalidOperationException("Unexpected scene context for " + Id);
    }

    internal StoryEventScope(StoryEventHost host, ResourceId id, IStoryEvent instance, JObject local)
    { this.host = host; Id = id; Instance = instance; this.local = local; }

    public StoryStatus Status(ResourceId id) { RequireActive(); return host.Status(id); }

    public void On<T>(IEventSource<T> channel, Action<T> callback)
    {
        RequireActive();
        if (callback == null) throw new ArgumentNullException(nameof(callback));
        if (channel == null) throw new ArgumentNullException(nameof(channel));
        Track(channel.Subscribe(value => { if (active) host.Dispatch(callback, value); }));
    }
    /// <summary>Observe future completions in this scene. For late installation, check the saved status or the owning game's data on mount.</summary>
    public void OnFinished<T>(ResourceId source, Action<T> callback) where T : class, IStoryEvent
    {
        RequireActive();
        if (callback == null) throw new ArgumentNullException(nameof(callback));
        Track(host.Completions(source, typeof(T)).Subscribe<IStoryEvent>(e => { if (active) callback((T)e); }));
    }
    /// <summary>Bind a subscription supplied by another object to this event's lifetime.</summary>
    public void Track(IDisposable subscription)
    {
        RequireActive();
        subscriptions.Add(subscription ?? throw new ArgumentNullException(nameof(subscription)));
    }
    public bool Activate(ResourceId id) { RequireActive(); return host.Activate(id); }
    public void Finish()
    {
        RequireActive();
        if (finishRequested) return;
        finishRequested = true;
        if (!mounting) host.Finish(this);
    }
    internal void Mounted()
    {
        mounting = false;
        if (finishRequested) host.Finish(this);
    }
    private void RequireActive()
    {
        host.RequireAccess();
        if (!active) throw new InvalidOperationException("The event is no longer mounted: " + Id);
    }
    internal void Close()
    {
        active = false;
        for (int i = subscriptions.Count - 1; i >= 0; i--) host.Release(subscriptions[i]);
        subscriptions.Clear();
    }
}

/// <summary>One scene's event instances. Dispatch visits only subscribers of the emitted signal or source ID.</summary>
public sealed class StoryEventHost : IDisposable
{
    private readonly StoryProgress progress;
    private readonly StoryCatalog catalog;
    private readonly ResourceId scene;
    private readonly ItemRuntimeContext runtime;
    internal object SceneContext { get; private set; }
    private readonly Dictionary<ResourceId, StoryEventScope> mounted = new();
    private readonly Dictionary<ResourceId, EventBus> completions = new();
    private readonly Queue<StoryEventScope> finished = new();
    private List<StoryEventScope> finishingOnEntry = new();
    private readonly List<Exception> errors = new();
    private int depth;
    private bool disposed;

    internal StoryEventHost(StoryProgress progress, StoryCatalog catalog, ResourceId scene, object sceneContext, ItemRuntimeContext runtime)
    {
        this.progress = progress;
        this.catalog = catalog;
        this.scene = scene;
        SceneContext = sceneContext;
        this.runtime = runtime;
    }

    internal void Initialize() => Dispatch(MountScene, catalog.InScene(scene));

    private void MountScene(IReadOnlyList<StoryEventDefinition> definitions)
    {
        foreach (var definition in definitions)
        {
            var status = progress.Status(definition.Id);
            if (status == StoryStatus.Inactive && definition.InitiallyActive)
            {
                progress.Activate(definition);
                status = StoryStatus.Active;
            }
            if (status == StoryStatus.Active) Mount(definition);
        }
        // A later subscriber may fail to mount. Keep the sources active until every initial listener is ready.
        var pending = finishingOnEntry;
        finishingOnEntry = null;
        foreach (var scope in pending) Complete(scope);
    }

    public StoryStatus Status(ResourceId id) { RequireAccess(); return progress.Status(id); }

    public bool Activate(ResourceId id)
    {
        RequireAccess();
        var definition = catalog.Get(id);
        bool added = progress.Activate(definition);
        if (definition.Scene.Equals(scene) && progress.Status(id) == StoryStatus.Active && !mounted.ContainsKey(id))
            Dispatch(Mount, definition);
        return added;
    }

    private void Mount(StoryEventDefinition definition)
    {
        if (mounted.ContainsKey(definition.Id)) return;
        var instance = definition.Instantiate();
        var scope = new StoryEventScope(this, definition.Id, instance, progress.State(definition.Id));
        mounted.Add(definition.Id, scope);
        try
        {
            definition.MountHandler.Value(new StoryMountContext(definition, instance, scope));
            scope.Mounted();
        }
        catch
        {
            if (mounted.TryGetValue(definition.Id, out var current) && current == scope)
            {
                mounted.Remove(definition.Id);
                progress.Detach(definition.Id);
                scope.Close();
            }
            throw;
        }
    }

    internal EventBus Completions(ResourceId id, Type contract)
    {
        var definition = catalog.Get(id);
        if (!scene.Equals(definition.Scene) || !contract.IsAssignableFrom(definition.Contract))
            throw new ArgumentException("Incompatible completion source: " + id);
        if (!completions.TryGetValue(id, out var bus)) completions.Add(id, bus = new EventBus(errors.Add));
        return bus;
    }
    internal void Finish(StoryEventScope scope)
    {
        if (finishingOnEntry != null) finishingOnEntry.Add(scope);
        else Dispatch(Complete, scope);
    }

    private void Complete(StoryEventScope scope)
    {
        mounted.Remove(scope.Id);
        progress.Finish(scope.Id);
        scope.Close();
        finished.Enqueue(scope);
    }

    // Deliver completions after the current callback returns, including callbacks which finish another event.
    internal void Dispatch<T>(Action<T> callback, T value)
    {
        RequireAccess();
        depth++;
        try { callback(value); }
        finally
        {
            if (--depth == 0)
            {
                depth++;
                try
                {
                    while (finished.Count != 0)
                    {
                        var source = finished.Dequeue();
                        if (completions.TryGetValue(source.Id, out var bus)) bus.Publish<IStoryEvent>(source.Instance);
                    }
                }
                finally { depth--; }
                ThrowErrors();
            }
        }
    }
    internal void RequireAccess()
    {
        runtime.RequireMainThread();
        if (disposed) throw new ObjectDisposedException(nameof(StoryEventHost));
    }
    internal void RequireIdle()
    {
        RequireAccess();
        RequireOutsideDispatch();
    }

    internal void RequireOutsideDispatch()
    {
        if (depth != 0) throw new InvalidOperationException("Finish dispatching the story signal first.");
    }
    internal void Release(IDisposable subscription)
    {
        try { subscription.Dispose(); }
        catch (Exception error) { errors.Add(error); }
    }
    private void ThrowErrors()
    {
        if (errors.Count == 0) return;
        var failure = new AggregateException("Story event callbacks failed.", errors);
        errors.Clear();
        throw failure;
    }
    public void Dispose()
    {
        if (disposed) return;
        RequireAccess();
        RequireOutsideDispatch();
        disposed = true;
        foreach (var pair in mounted)
        {
            progress.Detach(pair.Key);
            pair.Value.Close();
        }
        mounted.Clear();
        foreach (var bus in completions.Values) bus.Dispose();
        completions.Clear();
        finishingOnEntry = null;
        SceneContext = null;
        progress.Release();
        ThrowErrors();
    }
}
