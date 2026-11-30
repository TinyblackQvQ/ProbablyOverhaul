using System;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>Register or replace definitions in a single named catalogue.</summary>
public sealed class DefinitionWriter<T> : ContentContext where T : class, IContentDefinition
{
    private readonly Action<T> store;
    private readonly Action<ContentContext, T> onRegistered;
    internal DefinitionWriter(ContentContext context, Action<T> store, Action<ContentContext, T> onRegistered)
        : base(context) { this.store = store; this.onRegistered = onRegistered; }

    public void Register(T definition)
    {
        RequireActive();
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        store(definition);
        Record(definition.Id, definition.Id, "Definition");
        onRegistered?.Invoke(this, definition);
    }
}
