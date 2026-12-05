using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.NewGame;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Story;

/// <summary>One live event instance per activation. Install triggers in Mount; the scope owns their lifetime.</summary>
public interface IStoryEvent
{
    void Mount(StoryEventScope scope);
}

/// <summary>A declared completion dependency. The condition stays executable Mod code.</summary>
public sealed class StoryLink
{
    public ResourceId Source { get; }
    public ResourceId Target { get; }
    internal Type Contract { get; }
    internal StoryLink(ResourceId source, ResourceId target, Type contract)
    { Source = source; Target = target; Contract = contract; }
}

public readonly struct StoryMountContext
{
    public StoryEventDefinition Definition { get; }
    public IStoryEvent Instance { get; }
    public StoryEventScope Scope { get; }

    public StoryMountContext(StoryEventDefinition definition, IStoryEvent instance, StoryEventScope scope)
    {
        Definition = definition;
        Instance = instance;
        Scope = scope;
    }
}

public sealed class StoryEventDefinition : FunctionDefinition
{
    public ResourceId Scene { get; }
    public bool InitiallyActive { get; }
    public bool Repeatable { get; }
    public StoryLink Link { get; }
    internal Type Contract { get; }
    public HandlerSlot<Func<StoryEventDefinition, IStoryEvent>> CreateHandler { get; }
    public HandlerSlot<Action<StoryMountContext>> MountHandler { get; }

    private StoryEventDefinition(ResourceId id, ResourceId scene, Type contract, Func<IStoryEvent> create,
        bool initiallyActive, bool repeatable, StoryLink link = null) : base(id)
    {
        if (id.Kind != "story" || scene.Kind != "scene") throw new ArgumentException("Expected a story ID and a scene ID.");
        if (create == null) throw new ArgumentNullException(nameof(create));
        Scene = scene; Contract = contract;
        InitiallyActive = initiallyActive; Repeatable = repeatable; Link = link;
        CreateHandler = DefineFunction<Func<StoryEventDefinition, IStoryEvent>>(_ => create(), "story/create");
        MountHandler = DefineFunction<Action<StoryMountContext>>(static ctx => ctx.Instance.Mount(ctx.Scope), "story/mount");
    }

    public static StoryEventDefinition Create<T>(ResourceId id, ResourceId scene, Func<T> create,
        bool initiallyActive = false, bool repeatable = false) where T : class, IStoryEvent =>
        new(id, scene, typeof(T), create ?? throw new ArgumentNullException(nameof(create)), initiallyActive, repeatable);

    public static StoryEventDefinition Listen(ResourceId id, ResourceId scene, Action<StoryEventScope> mount,
        bool initiallyActive = false, bool repeatable = false)
    {
        if (mount == null) throw new ArgumentNullException(nameof(mount));
        return Create(id, scene, () => new Listener(mount), initiallyActive, repeatable);
    }

    /// <summary>Register a one-shot listener alongside the source. A target in another scene waits for entry there.</summary>
    public static StoryEventDefinition After<T>(ResourceId rule, ResourceId scene, ResourceId source, ResourceId target,
        Func<T, bool> when = null) where T : class, IStoryEvent =>
        new(rule, scene, typeof(Listener), () => new Listener(scope => scope.OnFinished<T>(source, completed =>
        {
            if (when != null && !when(completed)) return;
            scope.Activate(target);
            scope.Finish();
        })), true, false, new StoryLink(source, target, typeof(T)));

    private sealed class Listener : IStoryEvent
    {
        private readonly Action<StoryEventScope> mount;
        internal Listener(Action<StoryEventScope> mount) => this.mount = mount;
        public void Mount(StoryEventScope scope) => mount(scope);
    }

    internal IStoryEvent Instantiate() => CreateHandler.Value(this) ?? throw new InvalidOperationException("No event instance for " + Id);
}

public sealed class StoryCatalog
{
    private readonly Dictionary<ResourceId, StoryEventDefinition> definitions = new();
    private readonly Dictionary<ResourceId, List<StoryEventDefinition>> byScene = new();
    public IEnumerable<StoryEventDefinition> Definitions => definitions.Values;
    public bool IsReady { get; private set; }
    internal void Register(StoryEventDefinition definition) => definitions[definition.Id] = definition;
    public StoryEventDefinition Get(ResourceId id) => definitions.TryGetValue(id, out var value) ? value :
        throw new KeyNotFoundException("Unknown story event " + id);
    public IReadOnlyList<StoryEventDefinition> InScene(ResourceId scene) =>
        byScene.TryGetValue(scene, out var entries) ? entries : Array.Empty<StoryEventDefinition>();

    internal void Publish()
    {
        foreach (var definition in definitions.Values)
        {
            if (!byScene.TryGetValue(definition.Scene, out var entries))
                byScene.Add(definition.Scene, entries = new List<StoryEventDefinition>());
            entries.Add(definition);
            var link = definition.Link;
            if (link == null) continue;
            var source = Get(link.Source);
            if (!source.Scene.Equals(definition.Scene) || !link.Contract.IsAssignableFrom(source.Contract))
                throw new ArgumentException("Incompatible completion source for " + definition.Id);
            Get(link.Target);
        }
        IsReady = true;
    }
}
