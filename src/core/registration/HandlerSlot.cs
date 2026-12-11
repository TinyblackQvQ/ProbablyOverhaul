using System;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>A catalogue definition with editable handlers. Each load owns its definition instances.</summary>
public abstract class FunctionDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    internal ContentFlow OwningFlow { get; private set; }
    internal object RegistrationBatch { get; private set; }
    protected bool IsFrozen { get; private set; }
    protected FunctionDefinition(ResourceId id) => Id = id;
    protected void RequireEditable()
    {
        if (IsFrozen) throw new InvalidOperationException("The published definition cannot be edited: " + Id);
    }
    internal void Freeze()
    {
        if (IsFrozen) return;
        OnFreezing();
        IsFrozen = true;
    }

    /// <summary>Detach mutable registration data before publishing this definition.</summary>
    protected virtual void OnFreezing() { }

    internal void RequireRegistration(ContentFlow flow, object batch)
    {
        if (RegistrationBatch != null && (!ReferenceEquals(RegistrationBatch, batch) || !ReferenceEquals(OwningFlow, flow)))
            throw new InvalidOperationException("A definition with editable handlers belongs to one catalogue: " + Id);
    }

    internal void BindRegistration(ContentFlow flow, object batch)
    {
        OwningFlow = flow;
        RegistrationBatch = batch;
    }

    protected HandlerSlot<T> DefineFunction<T>(T main, string name) where T : Delegate =>
        new(this, name, main ?? throw new ArgumentNullException(nameof(main)));
}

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

public class HandlerSlot<T> : HandlerSlot where T : Delegate
{
    public T Value { get; internal set; }
    internal virtual HandlerSlot<T> ForWriter(FunctionWriter writer) => this;
    internal HandlerSlot(IContentDefinition owner, string key, T value, object bindingOwner = null, Func<bool> isBound = null)
        : base(owner, key, bindingOwner, isBound) { Value = value; }
    internal HandlerSlot(ContentFlow flow, object batch, string key, T value)
        : base(null, key, null, null, flow, batch) { Value = value; }
}
