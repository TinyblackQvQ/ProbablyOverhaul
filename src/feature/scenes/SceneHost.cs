using System;
using System.Collections.Generic;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Scenes;

/// <summary>One active presentation, owned by its creating main thread. No Unity objects or implicit session ownership.</summary>
public sealed class SceneHost : IRuntimeUpdates, IDisposable
{
    private readonly SceneRegistry registry;
    private readonly Action<IScene> prepare;
    private readonly List<ISceneExtension> mountedExtensions = new List<ISceneExtension>();
    private IUpdatable[] updates = Array.Empty<IUpdatable>();
    private IFixedUpdatable[] fixedUpdates = Array.Empty<IFixedUpdatable>();
    private ILateUpdatable[] lateUpdates = Array.Empty<ILateUpdatable>();
    private bool changing, disposed;
    public ItemRuntimeContext Runtime { get; }
    public IScene Active { get; private set; }
    public SceneDefinition ActiveDefinition { get; private set; }
    public SceneHost(SceneRegistry registry, ItemRuntimeContext runtime, Action<IScene> prepare = null)
    {
        this.prepare = prepare;
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
        Runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        Runtime.RequireMainThread();
    }
    /// <summary>Called by the loader at the start of asynchronous entry, before the destination is mounted.</summary>
    public void BeginLoading(ResourceId destination)
    {
        RequireAvailable();
        registry.Get(destination);
        Runtime.Events.Publish(new SceneLoadStarting(destination, Runtime));
    }

    public void Open(SceneDefinition definition)
    {
        RequireAvailable();
        if (!registry.IsReady) throw new InvalidOperationException("Publish scene definitions first.");
        if (definition == null || !ReferenceEquals(registry.Get(definition.Id), definition))
            throw new ArgumentException("Use this host's published scene definition.", nameof(definition));
        changing = true;
        try
        {
            CloseCore();
            Active = definition.Create();
            ActiveDefinition = definition;
            try
            {
                prepare?.Invoke(Active);
                Active.Mount(Runtime);
                definition.MountExtensions(Active, mountedExtensions);
                updates = BindUpdates<IUpdatable>();
                fixedUpdates = BindUpdates<IFixedUpdatable>();
                lateUpdates = BindUpdates<ILateUpdatable>();
            }
            catch (Exception enterError)
            {
                try { CloseCore(); }
                catch (Exception cleanupError) { throw new AggregateException(enterError, cleanupError); }
                throw;
            }
        }
        finally { changing = false; }
    }
    public void Close()
    {
        RequireAvailable(); changing = true;
        try { CloseCore(); } finally { changing = false; }
    }
    private void CloseCore()
    {
        Runtime.Loop.ResetPending(this);
        updates = Array.Empty<IUpdatable>();
        fixedUpdates = Array.Empty<IFixedUpdatable>();
        lateUpdates = Array.Empty<ILateUpdatable>();
        if (Active == null) return;
        while (mountedExtensions.Count > 0)
        {
            int index = mountedExtensions.Count - 1;
            mountedExtensions[index].Unmount();
            mountedExtensions.RemoveAt(index);
        }
        Active.Unmount(); // Failure retains the instance for explicit cleanup retry on the main thread.
        Active = null; ActiveDefinition = null;
    }
    private T[] BindUpdates<T>() where T : class
    {
        List<T> callbacks = null;
        if (Active is T scene) (callbacks ??= new List<T>()).Add(scene);
        foreach (var extension in mountedExtensions)
            if (extension is T callback) (callbacks ??= new List<T>()).Add(callback);
        return callbacks?.ToArray() ?? Array.Empty<T>();
    }
    public void OnUpdate(double elapsedSeconds)
    {
        RequireAvailable();
        var previous = updates;
        Runtime.AdvanceFrame();
        UpdateMounted(ReferenceEquals(previous, updates) ? elapsedSeconds : 0);
    }
    internal void UpdateMounted(double elapsedSeconds)
    {
        var callbacks = updates;
        for (int i = 0; i < callbacks.Length && ReferenceEquals(callbacks, updates); i++)
            callbacks[i].OnUpdate(elapsedSeconds);
    }
    public void OnFixedUpdate(double elapsedSeconds)
    {
        RequireAvailable();
        var callbacks = fixedUpdates;
        for (int i = 0; i < callbacks.Length && ReferenceEquals(callbacks, fixedUpdates); i++)
            callbacks[i].OnFixedUpdate(elapsedSeconds);
    }
    public void OnLateUpdate(double elapsedSeconds)
    {
        RequireAvailable();
        var callbacks = lateUpdates;
        for (int i = 0; i < callbacks.Length && ReferenceEquals(callbacks, lateUpdates); i++)
            callbacks[i].OnLateUpdate(elapsedSeconds);
    }
    public void Dispose()
    {
        Runtime.RequireMainThread();
        if (disposed) return;
        Close(); disposed = true;
    }
    private void RequireAvailable()
    {
        Runtime.RequireMainThread();
        if (disposed) throw new ObjectDisposedException(nameof(SceneHost));
        if (changing) throw new InvalidOperationException("Scene entry/exit cannot reenter the host.");
    }
}
