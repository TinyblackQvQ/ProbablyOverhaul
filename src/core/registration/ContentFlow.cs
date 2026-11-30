using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>A named flow contract. Keys can be shared across batches; they carry no registration data.</summary>
public abstract class ContentFlow
{
    public ResourceId Id { get; }
    internal ContentFlow(ResourceId id)
    {
        if (id.Kind != "flow") throw new ArgumentException("Expected a flow resource ID.", nameof(id));
        Id = id;
    }
}

public sealed class ContentFlow<TWriter, TResult> : ContentFlow
{
    public ContentFlow(ResourceId id) : base(id) { }
}

/// <summary>Optional final binding after all mods finish their cross-content setup.</summary>
public interface IContentFlowPublisher
{
    void Publish(FlowResults results);
}

/// <summary>Only completed flows are readable. Results belong to this load, not to the static flow keys.</summary>
public sealed class FlowResults
{
    private readonly Dictionary<ResourceId, (ContentFlow Flow, object Value)> values = new();
    public TResult Get<TWriter, TResult>(ContentFlow<TWriter, TResult> flow)
    {
        if (flow == null) throw new ArgumentNullException(nameof(flow));
        if (!values.TryGetValue(flow.Id, out var entry))
            throw new InvalidOperationException("Flow has not completed: " + flow.Id);
        if (!(entry.Flow is ContentFlow<TWriter, TResult>))
            throw new ArgumentException("Different flow contract: " + flow.Id, nameof(flow));
        return (TResult)entry.Value;
    }
    internal void Add(ContentFlow key, object value) => values.Add(key.Id, (key, value));
    internal bool Contains(ContentFlow key) => values.ContainsKey(key.Id);
    internal void Clear() => values.Clear();
}
