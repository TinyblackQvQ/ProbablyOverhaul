using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Items;

/// <summary>An item's optional declarations, evaluated once for each registration of this definition.</summary>
public interface IDeclaresSharedComponents
{
    void DeclareComponents(SharedItemComponents components);
}

public sealed class SharedItemComponents
{
    private readonly ItemDefinition definition;
    public ResourceId TargetId => definition.Id;
    public CategoryRegistry Categories { get; }
    private readonly ItemBuilder bindings = new();
    private Action<ItemBuilder> assemble;
    private bool closed;
    private List<(int Step, Action<ItemBuilder> Apply)> overrides;
    internal static SharedItemComponents Declare(ItemDefinition definition, CategoryRegistry categories) =>
        definition is IDeclaresSharedComponents owner ? new SharedItemComponents(definition, owner, categories) : null;

    private SharedItemComponents(ItemDefinition definition, IDeclaresSharedComponents declarations, CategoryRegistry categories)
    {
        this.definition = definition;
        Categories = categories;
        try { declarations.DeclareComponents(this); }
        finally { closed = true; }
    }
    internal SharedItemComponents(ItemDefinition definition, CategoryRegistry categories)
    {
        this.definition = definition;
        Categories = categories;
        closed = true;
    }

    /// <summary>Expose a typed function on a shared capability of this registration batch.</summary>
    public HandlerSlot<T> CreateHandler<TContract, T>(TContract capability, string name, T main)
        where TContract : class, IItemComponent where T : Delegate
    {
        if (closed) throw new InvalidOperationException("Declare functions while assembling the shared capability.");
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A function name is required.", nameof(name));
        if (capability == null) throw new ArgumentNullException(nameof(capability));
        return new HandlerSlot<T>(definition, name, main ?? throw new ArgumentNullException(nameof(main)), this,
            () => TryGet<TContract>(out var current) && ReferenceEquals(current, capability));
    }

    internal void SetOverride<T>(T component) where T : class, IItemComponent
    {
        if (component is not ISharableComponent) throw new ArgumentException("Expected a shareable component.", nameof(component));
        bindings.Set<T>(component);
        overrides ??= new();
        overrides.Add((definition.AssemblyStepCount, b => b.Set<T>(component)));
    }
    internal bool RemoveOverride<T>() where T : class, IItemComponent
    {
        if (!bindings.Remove<T>()) return false;
        overrides ??= new();
        overrides.Add((definition.AssemblyStepCount, static b => b.Remove<T>()));
        return true;
    }

    internal bool HasAssemblyEdits => overrides != null;
    internal void AssembleSteps(ItemBuilder builder, List<Action<ItemBuilder>> steps)
    {
        int cursor = 0, count = steps.Count;
        for (int step = 0; step <= count; step++)
        {
            while (cursor < overrides.Count && overrides[cursor].Step == step) overrides[cursor++].Apply(builder);
            if (step < count) steps[step](builder);
        }
    }

    public void Add<T>(T component) where T : class, IItemComponent
    {
        if (closed) throw new InvalidOperationException("The item's component declaration has closed.");
        if (!(component is ISharableComponent)) throw new ArgumentException("Expected a shareable component.", nameof(component));
        bindings.Add<T>(component);
        assemble += builder => builder.Add<T>(component);
    }
    internal bool TryGet<T>(out T component) where T : class, IItemComponent => bindings.TryGet(out component);
    internal void Assemble(ItemBuilder builder) => assemble?.Invoke(builder);
}
