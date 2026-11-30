using System;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Items;

/// <summary>A definition-owned exclusive callback. Mod provenance stays in the setup context.</summary>
public abstract class HandlerSlot
{
    public string Key { get; }
    internal IContentDefinition Owner { get; }
    private protected HandlerSlot(IContentDefinition owner, string key) { Owner = owner; Key = key; }
}

public sealed class HandlerSlot<T> : HandlerSlot where T : Delegate
{
    public T Value { get; internal set; }
    internal HandlerSlot(IContentDefinition owner, string key, T value) : base(owner, key) { Value = value; }
}
