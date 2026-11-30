using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Scenes;

/// <summary>Small setup/transition catalog. Bind definitions before running; no ID queries in frame dispatch.</summary>
public sealed class SceneRegistry
{
    private readonly List<SceneDefinition> definitions = new List<SceneDefinition>();
    private readonly Dictionary<ResourceId, int> indices = new();
    public IReadOnlyList<SceneDefinition> Definitions { get; }
    public bool IsReady { get; private set; }
    internal SceneRegistry() { Definitions = definitions.AsReadOnly(); }
    internal void Register(SceneDefinition definition)
    {
        if (IsReady) throw new InvalidOperationException("Scene registration has ended.");
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        if (indices.TryGetValue(definition.Id, out int index)) definitions[index] = definition;
        else
        {
            indices.Add(definition.Id, definitions.Count);
            definitions.Add(definition);
        }
    }
    public bool TryGet(ResourceId id, out SceneDefinition definition)
    {
        if (indices.TryGetValue(id, out int index)) { definition = definitions[index]; return true; }
        definition = null;
        return false;
    }
    public SceneDefinition Get(ResourceId id) => TryGet(id, out var definition) ? definition : throw new KeyNotFoundException("Scene not registered: " + id);
    public SceneDefinition<TScene> Get<TScene>(ResourceId id) where TScene : class, IScene => (SceneDefinition<TScene>)Get(id);
    internal void Publish()
    { foreach (var definition in definitions) definition.Publish(); IsReady = true; }
}
