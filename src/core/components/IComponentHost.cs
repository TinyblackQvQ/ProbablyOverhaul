using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Components;

public interface IComponent { }

public interface IComponentHost
{
    T Get<T>() where T : class, IComponent;
    bool TryGet<T>(out T component) where T : class, IComponent;
}

/// <summary>Exact contract lookup for hosts whose capabilities are assembled per instance.</summary>
public class ComponentHost : IComponentHost
{
    private Dictionary<Type, IComponent> bindings;
    internal virtual IEnumerable<KeyValuePair<Type, IComponent>> Contracts => bindings is null ? Array.Empty<KeyValuePair<Type, IComponent>>() : bindings;
    /// <summary>One entry per permanent contract, including bindings hidden by a temporary override.</summary>
    protected IEnumerable<IComponent> PermanentComponents => bindings is null ? Array.Empty<IComponent>() : bindings.Values;
    public virtual void Set<T>(T component) where T : class, IComponent
    {
        if (component == null) throw new ArgumentNullException(nameof(component));
        (bindings ??= new Dictionary<Type, IComponent>())[typeof(T)] = component;
    }
    protected bool RemoveBinding<T>(T expected) where T : class, IComponent =>
        bindings != null && bindings.TryGetValue(typeof(T), out var value) && ReferenceEquals(value, expected)
        && bindings.Remove(typeof(T));
    protected void ClearBindings() => bindings?.Clear();
    public virtual bool TryGet<T>(out T component) where T : class, IComponent
    {
        if (bindings != null && bindings.TryGetValue(typeof(T), out var value))
        {
            component = (T)value;
            return true;
        }
        component = null;
        return false;
    }
    public virtual T Get<T>() where T : class, IComponent =>
        TryGet<T>(out var component) ? component : throw new KeyNotFoundException("Missing component " + typeof(T));
}
