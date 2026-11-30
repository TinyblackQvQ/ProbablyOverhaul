using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>Contribute a class or static factory to this mod's generated registration manifest.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class ContentEntryAttribute : Attribute
{
    public Type Adapter { get; }
    public string LocalId { get; }
    public ContentEntryAttribute(Type adapter, string localId) { Adapter = adapter; LocalId = localId; }
}

public readonly struct ContentDeclaration<T>
{
    public string LocalId { get; }
    private readonly Func<ResourceId, T> factory;
    public ContentDeclaration(string localId, Func<ResourceId, T> factory)
    {
        ResourceId.ValidatePart(localId, nameof(localId), true);
        LocalId = localId;
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }
    public T Create(ResourceId id) => factory(id);
}

/// <summary>Bind this assembly's declarations to the provider's flow during ConfigureRegistration.</summary>
public interface IContentEntryAdapter<T>
{
    void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<T>> entries);
}

