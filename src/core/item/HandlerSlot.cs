using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Items;

/// <summary>A typed entry point owned by a content definition or its shared component assembly.</summary>
public abstract class HandlerSlot
{
    public string Key { get; }
    internal IContentDefinition Owner { get; }
    internal SharedItemComponents Assembly { get; }
    internal Func<bool> IsBound { get; }
    internal ContentFlow Flow { get; }
    internal object Batch { get; }
    internal ResourceId DiagnosticOwner => Owner?.Id ?? Flow.Id;
    internal object ConflictReceiver => Assembly == null && Batch == null ? null : this;
    private protected HandlerSlot(IContentDefinition owner, string key, SharedItemComponents assembly, Func<bool> isBound,
        ContentFlow flow = null, object batch = null)
    { Owner = owner; Key = key; Assembly = assembly; IsBound = isBound; Flow = flow; Batch = batch; }
}

public sealed class HandlerSlot<T> : HandlerSlot where T : Delegate
{
    public T Value { get; internal set; }
    internal HandlerSlot(IContentDefinition owner, string key, T value, SharedItemComponents assembly = null, Func<bool> isBound = null)
        : base(owner, key, assembly, isBound) { Value = value; }
    internal HandlerSlot(ContentFlow flow, object batch, string key, T value)
        : base(null, key, null, null, flow, batch) { Value = value; }
}
