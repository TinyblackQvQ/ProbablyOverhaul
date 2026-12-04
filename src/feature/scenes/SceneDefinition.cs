using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Scenes;

/// <summary>A running presentation. Persistent gameplay data is supplied explicitly by its factory.</summary>
public interface IScene
{
    void Mount(ItemRuntimeContext runtime);
    void Unmount();
}

/// <summary>An extension instance owned by one scene entry.</summary>
public interface ISceneExtension
{
    void Mount();

    /// <summary>Release bindings while the scene is still mounted. Supports partial Mount and cleanup retry.</summary>
    void Unmount();
}

public abstract class SceneDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    private bool published;
    private protected SceneDefinition(ResourceId id)
    {
        if (id.Kind != "scene" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A scene resource ID is required.", nameof(id));
        Id = id;
    }
    internal abstract HandlerSlot FactorySlot { get; }
    internal abstract IScene Create();
    internal abstract void MountExtensions(IScene instance, List<ISceneExtension> mounted);
    internal void Publish() => published = true;
    protected internal void RequireEditing()
    { if (published) throw new InvalidOperationException("Scene setup has ended."); }
}

/// <summary>Factories and extensions execute on the host thread, once per scene entry, never per frame.</summary>
public sealed class SceneDefinition<TScene> : SceneDefinition where TScene : class, IScene
{
    private readonly List<Func<TScene, ISceneExtension>> extensions = new List<Func<TScene, ISceneExtension>>();
    public HandlerSlot<Func<TScene>> Factory { get; }
    internal override HandlerSlot FactorySlot => Factory;
    public SceneDefinition(ResourceId id, Func<TScene> factory) : base(id)
    { Factory = new HandlerSlot<Func<TScene>>(this, "factory", factory ?? throw new ArgumentNullException(nameof(factory))); }
    /// <summary>Register an action whose resources are owned and released by the scene itself.</summary>
    public void Extend(Action<TScene> extension)
    {
        if (extension == null) throw new ArgumentNullException(nameof(extension));
        Extend(scene => new CallbackExtension(scene, extension));
    }

    /// <summary>Create a fresh extension on each entry. Acquire scene bindings in Mount, after creation.</summary>
    public void Extend(Func<TScene, ISceneExtension> create)
    {
        RequireEditing();
        extensions.Add(create ?? throw new ArgumentNullException(nameof(create)));
    }
    internal override IScene Create() => Factory.Value() ?? throw new InvalidOperationException("A scene factory returned null.");
    internal override void MountExtensions(IScene instance, List<ISceneExtension> mounted)
    {
        foreach (var create in extensions)
        {
            var extension = create((TScene)instance) ?? throw new InvalidOperationException("A scene extension factory returned null.");
            mounted.Add(extension);
            extension.Mount();
        }
    }

    private sealed class CallbackExtension : ISceneExtension
    {
        private readonly TScene scene;
        private readonly Action<TScene> callback;

        internal CallbackExtension(TScene scene, Action<TScene> callback)
        {
            this.scene = scene;
            this.callback = callback;
        }

        public void Mount() => callback(scene);
        public void Unmount() { }
    }
}
