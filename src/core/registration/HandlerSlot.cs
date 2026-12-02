using System;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>A typed function on a registered definition, capability or flow.</summary>
public abstract class HandlerSlot
{
    public string Key { get; }
    internal IContentDefinition Owner { get; }
    internal object BindingOwner { get; }
    internal Func<bool> IsBound { get; }
    internal ContentFlow Flow { get; }
    internal object Batch { get; }
    internal ResourceId DiagnosticOwner => Owner?.Id ?? Flow.Id;
    internal object ConflictReceiver => BindingOwner == null && Batch == null ? null : this;
    private protected HandlerSlot(IContentDefinition owner, string key, object bindingOwner, Func<bool> isBound,
        ContentFlow flow = null, object batch = null)
    { Owner = owner; Key = key; BindingOwner = bindingOwner; IsBound = isBound; Flow = flow; Batch = batch; }
}

public sealed class HandlerSlot<T> : HandlerSlot where T : Delegate
{
    public T Value { get; internal set; }
    internal HandlerSlot(IContentDefinition owner, string key, T value, object bindingOwner = null, Func<bool> isBound = null)
        : base(owner, key, bindingOwner, isBound) { Value = value; }
    internal HandlerSlot(ContentFlow flow, object batch, string key, T value)
        : base(null, key, null, null, flow, batch) { Value = value; }
}
