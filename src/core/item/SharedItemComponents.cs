using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Items;

/// <summary>An item's optional declarations, evaluated once for each registration of this definition.</summary>
public interface IDeclaresSharedComponents
{
    void DeclareComponents(SharedItemComponents components);
}

public sealed class SharedItemComponents
{
    public ResourceId TargetId { get; }
    public CategoryRegistry Categories { get; }
    private readonly ItemBuilder bindings = new();
    private Action<ItemBuilder> assemble;
    private bool closed;
    private List<(Type Contract, IItemComponent Value, Action<ItemBuilder> Apply)> overrides;
    internal static SharedItemComponents Declare(ItemDefinition definition, CategoryRegistry categories) =>
        definition is IDeclaresSharedComponents owner ? new SharedItemComponents(definition.Id, owner, categories) : null;

    private SharedItemComponents(ResourceId targetId, IDeclaresSharedComponents declarations, CategoryRegistry categories)
    {
        TargetId = targetId;
        Categories = categories;
        try { declarations.DeclareComponents(this); }
        finally { closed = true; }
    }
    internal SharedItemComponents(ResourceId id, CategoryRegistry categories)
    {
        TargetId = id;
        Categories = categories;
        closed = true;
    }

    internal void SetOverride<T>(T component) where T : class, IItemComponent
    {
        if (component is not ISharableComponent) throw new ArgumentException("Expected a shareable component.", nameof(component));
        void Apply(ItemBuilder builder)
        {
            builder.Remove<T>();
            builder.Add<T>(component);
        }
        overrides ??= new();
        for (int i = 0; i < overrides.Count; i++)
            if (overrides[i].Contract == typeof(T)) { overrides[i] = (typeof(T), component, Apply); return; }
        overrides.Add((typeof(T), component, Apply));
    }

    internal void ApplyOverrides(ItemBuilder builder)
    {
        if (overrides != null)
            foreach (var entry in overrides) entry.Apply(builder);
    }

    public void Add<T>(T component) where T : class, IItemComponent
    {
        if (closed) throw new InvalidOperationException("The item's component declaration has closed.");
        if (!(component is ISharableComponent)) throw new ArgumentException("Expected a shareable component.", nameof(component));
        bindings.Add<T>(component);
        assemble += builder => builder.Add<T>(component);
    }
    internal bool TryGet<T>(out T component) where T : class, IItemComponent
    {
        if (overrides != null)
            foreach (var entry in overrides)
                if (entry.Contract == typeof(T)) { component = (T)entry.Value; return true; }
        return bindings.TryGet(out component);
    }
    internal void Assemble(ItemBuilder builder) => assemble?.Invoke(builder);
}
